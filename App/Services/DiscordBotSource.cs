using System.Collections.Concurrent;
using System.Globalization;
using System.Net;
using System.Net.Http;
using System.Net.Http.Headers;
using System.Text.Json;
using Discord;
using Discord.WebSocket;
namespace DiscordViewer;

internal sealed record BotPresence(string Id,string Status,DateTimeOffset Time);
internal sealed class DiscordBotSource:IProfileSource,IDisposable
{
    private readonly HttpClient _http;
    private readonly SemaphoreSlim _queue=new(1,1);
    private readonly SemaphoreSlim _configuration=new(1,1);
    private readonly CancellationTokenSource _stop=new();
    private readonly ConcurrentDictionary<string,BotPresence> _presence=[];
    private readonly ConcurrentDictionary<string,byte> _watched=[];
    private DiscordSocketClient? _gateway;
    private string? _token;
    private bool _verified,_disposed;
    private DateTimeOffset _cooldown;
    private long _generation;
    public Source Site=>Source.DiscordApi;
    public SourceState State {get;private set;}=new(SourceAccess.Unknown,DateTimeOffset.MinValue);
    internal string ConnectionLabel {get;private set;}="Бот не подключён";
    internal string PresenceLabel {get;private set;}="Получение статусов выключено";
    internal string? BotId {get;private set;}
    internal event Action<BotPresence>? PresenceObserved;
    internal bool Connected=>_verified && !_disposed;
    internal IReadOnlyList<BotPresence> KnownPresences=>_presence.Values.ToList();
    internal DiscordBotSource(HttpMessageHandler? handler=null)
    {
        _http=handler==null?new(new HttpClientHandler{AllowAutoRedirect=false}):new(handler);
        _http.Timeout=TimeSpan.FromSeconds(15);
        _http.DefaultRequestHeaders.UserAgent.ParseAdd("DiscordBot (https://discord.com/developers/docs, 2.2)");
    }
    internal void Watch(IEnumerable<string> ids)
    {
        var set=ids.Where(Query.IsId).ToHashSet();
        foreach(var old in _watched.Keys.Where(id=>!set.Contains(id))){_watched.TryRemove(old,out _);_presence.TryRemove(old,out _);}
        foreach(var id in set)_watched.TryAdd(id,0);
    }
    internal void WatchPerson(string id,bool enabled)
    {
        if(enabled && Query.IsId(id))_watched.TryAdd(id,0);
        else{_watched.TryRemove(id,out _);_presence.TryRemove(id,out _);}
    }
    private void StateAs(SourceAccess access,string detail)
    {State=new(access,DateTimeOffset.Now,detail);ConnectionLabel=detail;}
    private static bool ValidToken(string token)=>token.Length is >=20 and <=256 &&
        !token.Any(c=>char.IsWhiteSpace(c)||char.IsControl(c)) && token.All(c=>char.IsAsciiLetterOrDigit(c)||c is '.' or '_' or '-');
    internal async Task<bool> ConnectAsync(string token,bool presence,CancellationToken cancel=default,bool startGateway=true)
    {
        using var limit=CancellationTokenSource.CreateLinkedTokenSource(cancel,_stop.Token);
        await _configuration.WaitAsync(limit.Token);
        try
        {
            await DisconnectCore();
            token=token.Trim();
            if(token.StartsWith("Bot ",StringComparison.OrdinalIgnoreCase))token=token[4..].Trim();
            if(!ValidToken(token)){StateAs(SourceAccess.LoginRequired,"Введите токен бота из Developer Portal.");return false;}
            StateAs(SourceAccess.SigningIn,"Проверяем бота…");
            using var result=await Get("users/@me",token,limit.Token);
            if(result.StatusCode==HttpStatusCode.TooManyRequests){StateAs(SourceAccess.Unavailable,"Discord ограничил частоту запросов. Повторите позже.");return false;}
            if(result.StatusCode is HttpStatusCode.Unauthorized or HttpStatusCode.Forbidden)
            {StateAs(SourceAccess.LoginRequired,"Токен бота отклонён Discord.");return false;}
            if(!result.IsSuccessStatusCode){StateAs(SourceAccess.Unavailable,"Discord API временно недоступен.");return false;}
            using var json=await ReadJson(result,limit.Token);
            var me=json.RootElement;
            if(!me.TryGetProperty("bot",out var bot)||bot.ValueKind!=JsonValueKind.True || !TryId(me,out var id))
            {StateAs(SourceAccess.LoginRequired,"Нужна учётная запись бота. Токен обычного пользователя не поддерживается.");return false;}
            _token=token;_verified=true;BotId=id;
            StateAs(SourceAccess.SessionConfirmed,"Бот подключён");
            if(presence && startGateway)await StartGateway(token,limit.Token);
            else PresenceLabel=presence?"Подключение статусов не запущено":"Получение статусов выключено";
            return true;
        }
        catch(OperationCanceledException) when(!cancel.IsCancellationRequested && !_stop.IsCancellationRequested)
        {StateAs(SourceAccess.Unavailable,"Истекло время подключения к Discord.");return false;}
        catch(Exception e) when(e is HttpRequestException or JsonException or InvalidOperationException or System.IO.IOException)
        {StateAs(SourceAccess.Unavailable,"Не удалось проверить бота. Проверьте сеть и повторите подключение.");return false;}
        finally{_configuration.Release();}
    }
    private async Task<HttpResponseMessage> Get(string path,string token,CancellationToken cancel)
    {
        if(_cooldown>DateTimeOffset.UtcNow)
            return new(HttpStatusCode.TooManyRequests);
        using var request=new HttpRequestMessage(HttpMethod.Get,"https://discord.com/api/v10/"+path);
        request.Headers.Authorization=new AuthenticationHeaderValue("Bot",token);
        var response=await _http.SendAsync(request,HttpCompletionOption.ResponseHeadersRead,cancel);
        if(response.StatusCode==HttpStatusCode.TooManyRequests)
        {
            double seconds=1;
            try
            {
                using var body=await ReadJson(response,cancel);
                if(body.RootElement.TryGetProperty("retry_after",out var retry)&&retry.TryGetDouble(out var value))seconds=value;
            }catch(JsonException){}
            _cooldown=DateTimeOffset.UtcNow.AddSeconds(Math.Clamp(seconds,1,86400));
        }
        else if(response.Headers.TryGetValues("X-RateLimit-Remaining",out var remaining)&&remaining.FirstOrDefault()=="0" &&
            response.Headers.TryGetValues("X-RateLimit-Reset-After",out var reset) &&
            double.TryParse(reset.FirstOrDefault(),NumberStyles.Float,CultureInfo.InvariantCulture,out double delay))
            _cooldown=DateTimeOffset.UtcNow.AddSeconds(Math.Clamp(delay,0,86400));
        return response;
    }
    private static async Task<JsonDocument> ReadJson(HttpResponseMessage response,CancellationToken cancel)
    {
        if(response.Content.Headers.ContentLength>256*1024)throw new JsonException();
        using var stream=await response.Content.ReadAsStreamAsync(cancel);
        using var data=new System.IO.MemoryStream();
        byte[] bytes=new byte[8192];int read;
        while((read=await stream.ReadAsync(bytes,cancel))>0)
        {if(data.Length+read>256*1024)throw new JsonException();data.Write(bytes,0,read);}
        return JsonDocument.Parse(data.ToArray(),new JsonDocumentOptions{MaxDepth=20});
    }
    private static bool TryId(JsonElement user,out string id)
    {id=user.TryGetProperty("id",out var value)&&value.ValueKind==JsonValueKind.String?value.GetString()??"":"";return Query.IsId(id);}

    public async Task<Report> LookupAsync(Query query,CancellationToken cancel,Action? began=null)
    {
        using var linked=CancellationTokenSource.CreateLinkedTokenSource(cancel,_stop.Token);
        await _queue.WaitAsync(linked.Token);
        try
        {
            began?.Invoke();
            if(!query.IsNumber)return new(Site,ResultKind.IdRequired);
            if(!_verified || _token==null)return new(Site,ResultKind.NotConfigured,query.Id);
            long generation=_generation;
            if(_cooldown>DateTimeOffset.UtcNow)return new(Site,ResultKind.Throttled,query.Id);
            using var response=await Get("users/"+query.Id,_token,linked.Token);
            if(generation!=_generation)return new(Site,ResultKind.Cancelled,query.Id);
            if(response.StatusCode==HttpStatusCode.TooManyRequests)return new(Site,ResultKind.Throttled,query.Id);
            if(response.StatusCode==HttpStatusCode.Unauthorized)
            {
                _verified=false;_presence.Clear();StateAs(SourceAccess.LoginRequired,"Токен бота отклонён Discord.");
                return new(Site,ResultKind.Login,query.Id);
            }
            if(response.StatusCode==HttpStatusCode.Forbidden)return new(Site,ResultKind.Restricted,query.Id);
            if(response.StatusCode==HttpStatusCode.NotFound)return new(Site,ResultKind.Missing,query.Id);
            if(!response.IsSuccessStatusCode)return new(Site,ResultKind.Unavailable,query.Id);
            using var document=await ReadJson(response,linked.Token);
            if(generation!=_generation)return new(Site,ResultKind.Cancelled,query.Id);
            var report=Parse(document.RootElement,query.Id!);
            if(report.Kind==ResultKind.Ready)
            {
                if(_presence.TryGetValue(query.Id!,out var evidence))
                    report=report with{Data=report.Data!.Concat(new[]{StatusField(evidence)}).ToList()};
                report=report with{Sections=[new("Статус",_presence.ContainsKey(query.Id!)?"Событие Discord Gateway":"Нет подтверждённого события. Отсутствие статуса не означает офлайн."),
                    new("История","Накопление с момента наблюдения. Данные до подключения бот не получает.")]};
                StateAs(SourceAccess.ProfileConfirmed,"Доступ к профилю подтверждён");
            }
            return report;
        }
        catch(OperationCanceledException) when(!cancel.IsCancellationRequested && !_stop.IsCancellationRequested)
        {return new(Site,ResultKind.Unavailable,query.Id);}
        catch(Exception e) when(e is HttpRequestException or JsonException or System.IO.IOException or InvalidOperationException)
        {return new(Site,ResultKind.Unavailable,query.Id);}
        finally{_queue.Release();}
    }
    internal static Field StatusField(BotPresence presence)=>new("Статус",presence.Status){ObservedAt=presence.Time};
    internal static Report Parse(JsonElement user,string expected)
    {
        if(!TryId(user,out var id)||id!=expected)return new(Source.DiscordApi,ResultKind.Mismatch);
        var now=DateTimeOffset.Now;var data=new List<Field>{new("Discord ID",id){ObservedAt=now}};
        void Text(string key,string name)
        {
            if(!user.TryGetProperty(key,out var value))return;
            if(value.ValueKind==JsonValueKind.Null){data.Add(new(name,""){Availability=FieldAvailability.Removed,ObservedAt=now});return;}
            if(value.ValueKind==JsonValueKind.String && value.GetString() is {} text && text.Length<=4096)
                data.Add(new(name,text){ObservedAt=now});
        }
        Text("username","Имя пользователя");Text("global_name","Отображаемое имя");
        foreach(var (key,name,kind) in new[]{("avatar","Аватар","avatars"),("banner","Баннер","banners")})
        {
            if(!user.TryGetProperty(key,out var value))continue;
            if(value.ValueKind==JsonValueKind.Null){data.Add(new(name,""){Availability=FieldAvailability.Removed,ObservedAt=now});continue;}
            if(value.ValueKind!=JsonValueKind.String)continue;
            string hash=value.GetString()??"";
            if(hash.Length is <1 or >80 || hash.Any(c=>!char.IsAsciiLetterOrDigit(c)&&c!='_'))continue;
            string url="https://cdn.discordapp.com/"+kind+"/"+id+"/"+hash+".png?size=2048";
            data.Add(new(name,url){Fingerprint=MediaIdentity.Of(url),ObservedAt=now});
        }
        if(user.TryGetProperty("public_flags",out var flags)&&flags.TryGetUInt64(out var bits))
            data.Add(new("Публичные флаги",bits.ToString(CultureInfo.InvariantCulture)){ObservedAt=now});
        if(user.TryGetProperty("bot",out var bot)&&bot.ValueKind is JsonValueKind.True or JsonValueKind.False)
            data.Add(new("Тип аккаунта",bot.GetBoolean()?"Бот":"Пользователь"){ObservedAt=now});
        return new(Source.DiscordApi,ResultKind.Ready,id,data){Checked=now};
    }
    private async Task StartGateway(string token,CancellationToken cancel)
    {
        PresenceLabel="Подключаем статусы…";
        var socket=new DiscordSocketClient(new DiscordSocketConfig{
            GatewayIntents=GatewayIntents.Guilds|GatewayIntents.GuildPresences,
            AlwaysDownloadUsers=false,MessageCacheSize=0,LogLevel=LogSeverity.Critical});
        _gateway=socket;
        socket.Ready+=()=>{
            if(ReferenceEquals(_gateway,socket))
            {
                PresenceLabel="Статусы подключены · только общие серверы";
                foreach(var id in _watched.Keys)
                {
                    var user=socket.GetUser(ulong.Parse(id,CultureInfo.InvariantCulture));
                    if(user!=null && user.Status is not (UserStatus.Offline or UserStatus.Invisible))
                        ReceivePresence(id,user.Status.ToString());
                }
            }
            return Task.CompletedTask;
        };
        socket.GuildAvailable+=_=>{
            if(ReferenceEquals(_gateway,socket))PresenceLabel="Статусы подключены · только общие серверы";
            return Task.CompletedTask;
        };
        socket.Disconnected+=_=>{
            if(ReferenceEquals(_gateway,socket)){_presence.Clear();PresenceLabel="Связь статусов потеряна. При отказе проверьте Presence Intent в Developer Portal.";}
            return Task.CompletedTask;
        };
        socket.PresenceUpdated+=(user,_,after)=>{
            if(ReferenceEquals(_gateway,socket))
                ReceivePresence(user.Id.ToString(CultureInfo.InvariantCulture),after.Status.ToString());
            return Task.CompletedTask;
        };
        try
        {
            await socket.LoginAsync(TokenType.Bot,token).WaitAsync(cancel);
            await socket.StartAsync().WaitAsync(cancel);
        }
        catch(Exception)
        {
            if(ReferenceEquals(_gateway,socket)){_gateway=null;socket.Dispose();_presence.Clear();
                PresenceLabel="Статусы недоступны. Проверьте Presence Intent; поиск профиля через API остаётся доступен.";}
        }
    }
    internal void ReceivePresence(string id,string raw)
    {
        if(!_verified || !_watched.ContainsKey(id))return;
        string? status=raw.ToLowerInvariant() switch{
            "online"=>"Онлайн","idle"=>"Нет на месте","donotdisturb" or "dnd"=>"Не беспокоить",
            "offline" or "invisible"=>"Не в сети",_=>null};
        if(status==null)return;
        var evidence=new BotPresence(id,status,DateTimeOffset.Now);
        _presence[id]=evidence;PresenceObserved?.Invoke(evidence);
    }
    internal async Task DisconnectAsync()
    {
        await _configuration.WaitAsync();
        try{await DisconnectCore();StateAs(SourceAccess.Unknown,"Бот отключён");}finally{_configuration.Release();}
    }
    private Task DisconnectCore()
    {
        Interlocked.Increment(ref _generation);
        _verified=false;_token=null;BotId=null;_presence.Clear();
        var socket=_gateway;_gateway=null;socket?.Dispose();
        PresenceLabel="Получение статусов выключено";
        return Task.CompletedTask;
    }
    public void Dispose()
    {
        if(_disposed)return;_disposed=true;Interlocked.Increment(ref _generation);_stop.Cancel();_verified=false;_token=null;_presence.Clear();
        _gateway?.Dispose();_gateway=null;_http.Dispose();
    }
}
