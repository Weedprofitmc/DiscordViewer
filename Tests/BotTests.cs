using System.IO;
using System.Net;
using System.Net.Http;
using System.Text;
using System.Text.Json;
using System.Windows;
using System.Windows.Controls;
using DiscordViewer;
using Microsoft.Data.Sqlite;
internal static partial class Program
{
    sealed class BotHttp:HttpMessageHandler
    {
        internal readonly Queue<Func<HttpRequestMessage,CancellationToken,Task<HttpResponseMessage>>> Answers=[];
        internal int Calls;
        internal void Reply(string json,HttpStatusCode status=HttpStatusCode.OK,Action<HttpResponseMessage>? configure=null)=>
            Answers.Enqueue((_,_)=>{var response=new HttpResponseMessage(status){Content=new StringContent(json,Encoding.UTF8,"application/json")};configure?.Invoke(response);return Task.FromResult(response);});
        protected override Task<HttpResponseMessage> SendAsync(HttpRequestMessage request,CancellationToken token)
        {
            Calls++;
            Check(request.RequestUri!.Host=="discord.com" && request.RequestUri.AbsolutePath.StartsWith("/api/v10/") &&
                request.Headers.Authorization?.Scheme=="Bot","Запрос использует официальный API и авторизацию Bot");
            if(Answers.Count==0)throw new Exception("Незапланированный запрос API.");
            return Answers.Dequeue()(request,token);
        }
    }
    static async Task BotTests()
    {
        const string id="159985870458322944",other="234567890123456789",credential="fixture_bot_credential_only_for_tests";
        const string me="""{"id":"234567890123456789","username":"fixture.bot","bot":true}""";
        string profile=$$"""{"id":"{{id}}","username":"viewer.test","global_name":"Профиль API","avatar":"abc","banner":"xyz","public_flags":64,"email":"private@example.invalid","bio":"not exposed"}""";
        var http=new BotHttp();
        using var source=new DiscordBotSource(http);
        Check((await source.LookupAsync(new(id,true),default)).Kind==ResultKind.NotConfigured,"API без токена показывает настройку бота");
        http.Reply(me);
        Check(await source.ConnectAsync(credential,false,startGateway:false) && source.BotId==other,"Бот проверяется до получения профилей");
        http.Reply(profile);
        var report=await source.LookupAsync(new(id,true),default);
        Check(report.Kind==ResultKind.Ready && report.Site==Source.DiscordApi && report.Id==id,"Профиль API является независимым третьим источником");
        Check(report.Data!.Any(f=>f.Name=="Аватар" && f.Value.Contains("/avatars/"+id+"/abc.png?size=2048")) &&
            report.Data!.Any(f=>f.Name=="Баннер") && report.Data!.All(f=>f.ObservedAt!=null),"Медиа и время каждого доступного поля сохранены");
        Check(!report.Data!.Any(f=>f.Name is "О себе" or "email" or "Статус" or "Последний заход"),"Недоступные сведения и неподтверждённый офлайн не выдумываются");
        int calls=http.Calls;
        Check((await source.LookupAsync(new("viewer.test",false),default)).Kind==ResultKind.IdRequired && http.Calls==calls,"Имя не вызывает неподдерживаемый поиск API");
        http.Reply(profile.Replace(id,other));
        Check((await source.LookupAsync(new(id,true),default)).Kind==ResultKind.Mismatch,"API не объединяет несовпадающий ID");
        http.Reply("{}",HttpStatusCode.Forbidden);
        Check((await source.LookupAsync(new(id,true),default)).Kind==ResultKind.Restricted,"Отказ доступа отличается от отсутствия пользователя");
        http.Reply("{}",HttpStatusCode.NotFound);
        Check((await source.LookupAsync(new(id,true),default)).Kind==ResultKind.Missing,"API различает отсутствие пользователя");
        http.Reply("""{"retry_after":60.0,"global":true}""",HttpStatusCode.TooManyRequests);
        Check((await source.LookupAsync(new(id,true),default)).Kind==ResultKind.Throttled,"Лимит Discord распознаётся");
        calls=http.Calls;
        Check((await source.LookupAsync(new(id,true),default)).Kind==ResultKind.Throttled && http.Calls==calls,"Retry-after предотвращает повторный запрос во время паузы");
        var exhaustedHttp=new BotHttp();exhaustedHttp.Reply(me);
        using(var exhausted=new DiscordBotSource(exhaustedHttp))
        {
            await exhausted.ConnectAsync(credential,false,startGateway:false);
            exhaustedHttp.Reply(profile,configure:response=>{
                response.Headers.Add("X-RateLimit-Remaining","0");response.Headers.Add("X-RateLimit-Reset-After","30");
            });
            Check((await exhausted.LookupAsync(new(id,true),default)).Kind==ResultKind.Ready,"Последний разрешённый запрос возвращает профиль");
            calls=exhaustedHttp.Calls;
            Check((await exhausted.LookupAsync(new(id,true),default)).Kind==ResultKind.Throttled && exhaustedHttp.Calls==calls,
                "Заголовки лимита соблюдаются до получения HTTP 429");
        }
        var deniedHttp=new BotHttp();deniedHttp.Reply(me);deniedHttp.Reply("{}",HttpStatusCode.Unauthorized);
        using(var denied=new DiscordBotSource(deniedHttp))
        {
            await denied.ConnectAsync(credential,false,startGateway:false);
            Check((await denied.LookupAsync(new(id,true),default)).Kind==ResultKind.Login && !denied.Connected,"Отозванный токен переводит бота в состояние входа");
        }

        using(var account=new DiscordBotSource(new BotHttp()))
        {
            var handler=new BotHttp();handler.Reply("""{"id":"234567890123456789","bot":false}""");
            using var invalid=new DiscordBotSource(handler);
            Check(!await invalid.ConnectAsync(credential,false,startGateway:false) && !invalid.Connected,"Учётная запись обычного пользователя отклоняется");
        }
        var gatewayHttp=new BotHttp();gatewayHttp.Reply(me);
        using var gateway=new DiscordBotSource(gatewayHttp);
        await gateway.ConnectAsync(credential,true,startGateway:false);gateway.Watch([id]);
        var events=new List<BotPresence>();gateway.PresenceObserved+=events.Add;
        gateway.ReceivePresence(other,"online");gateway.ReceivePresence(id,"unsupported");
        Check(events.Count==0,"Статусы посторонних людей и неизвестные значения не записываются");
        gateway.ReceivePresence(id,"online");
        gatewayHttp.Reply(profile);
        Check((await gateway.LookupAsync(new(id,true),default)).Data!.Single(f=>f.Name=="Статус").Value=="Онлайн","API включает только полученный статус Gateway");
        await gateway.DisconnectAsync();
        Check(events.Count==1,"Разрыв соединения не порождает офлайн");
        gateway.WatchPerson(id,false);gateway.ReceivePresence(id,"offline");
        Check(events.Count==1,"Отключённый человек не получает новые статусы");

        string root=Path.GetFullPath("../TestData/bot-"+Guid.NewGuid().ToString("N"));
        var credentials=new BotCredentials(root);credentials.Save(credential);
        Check(credentials.Read()==credential && !Encoding.UTF8.GetString(File.ReadAllBytes(Path.Combine(root,"bot-token.dat"))).Contains(credential),"Токен хранится отдельно и зашифрован Windows");
        int noticeCount=0;
        using(var db=new History(root))
        {
            var person=new Person{Id=id,Watching=true,Notifications=false,Note="Старая заметка"};
            person.Record([new(Source.Sensor,ResultKind.Ready,id,[new("Статус","Онлайн")])]);db.Save(person);
            db.SaveApiReport(report);
            db.SaveApiReport(report with{Checked=report.Checked.AddMinutes(1)});
            Check(db.ApiSnapshots(id).Count==1 && db.UnreadCount()==0,"Собственная история накапливается без уведомлений и пропускает одинаковые ответы");
            var newer=report with{Checked=report.Checked.AddMinutes(2),Data=report.Data!.Select(f=>f.Name=="Имя пользователя"?f with{Value="changed.name"}:f).ToList()};
            db.SaveApiReport(newer);
            Check(db.ApiSnapshots(id).Count==2 && db.GetPerson(id).Note=="Старая заметка" &&
                db.GetPerson(id).Results.Any(r=>r.Site==Source.Sensor),"Частичный ответ API сохраняет сведения сайтов и личные данные");
            person=db.GetPerson(id);person.Notifications=true;db.Save(person);
            var third=newer with{Checked=report.Checked.AddMinutes(3),Data=newer.Data!.Select(f=>f.Name=="Аватар"?
                f with{Value=f.Value.Replace("abc","changed"),Fingerprint=null}:f).ToList()};
            db.SaveApiReport(third);
            Check(db.UnreadCount()==1 && db.Events().Single().Changes.Single().Field=="Аватар","Изменение API использует независимые настройки уведомлений");
            db.SaveApiPresence(new(id,"Онлайн",DateTimeOffset.Now));
            db.SaveApiPresence(new(id,"Не в сети",DateTimeOffset.Now.AddSeconds(1)));
            Check(db.ApiSnapshots(id).Count==5 && db.GetPerson(id).LastGood.Any(r=>r.Site==Source.Sensor),"Наблюдаемые статусы сохраняются в собственной истории");
            string backupJson=JsonSerializer.Serialize(db.Snapshot());
            Check(!backupJson.Contains(credential),"Токен не попадает в резервную копию истории");
            var backup=Path.Combine(root,"history.dvb");Backup.Write(backup,db.Snapshot(),"fixture-password");
            using var target=new History(root+"-restore");
            target.Restore(Backup.Read(backup,"fixture-password"));
            Check(target.ApiSnapshots(id).Count==5 && target.ProfileReports(id).Count>=5,"Резервная копия переносит собственную историю в карточку");
            noticeCount=db.Events().Count;
            // The previous schema must upgrade without re-importing its already persisted notices.
            using var sql=new SqliteConnection("Data Source="+Path.Combine(root,"history.sqlite3")+";Pooling=False");
            sql.Open();using var command=sql.CreateCommand();command.CommandText="PRAGMA user_version=2;";command.ExecuteNonQuery();
        }
        using(var db=new History(root))
            Check(db.ApiSnapshots(id).Count==5 && db.Events().Count==noticeCount,"Миграция 2→3 сохраняет снимки и не дублирует старые события");
        credentials.Remove();Check(credentials.Read()==null,"Удаление токена не удаляет историю");
        using(var db=new History(root))Check(db.ApiSnapshots(id).Count==5,"История остаётся после удаления токена");

        var win=TestWindow(out var store);
        try
        {
            var prefs=FieldValue<Preferences>(win,"_prefs");prefs.Tracker=false;prefs.Sensor=false;prefs.DiscordApi=true;
            var input=FieldValue<TextBox>(win,"_input");input.Text=id;Invoke(win,"Submit");
            var chat=FieldValue<Chat>(win,"_current");
            await WaitFor(()=>!store.Entries(chat.Key).Single().Busy);
            Check(store.Entries(chat.Key).Single().Results.Single().Site==Source.DiscordApi &&
                store.Entries(chat.Key).Single().Results.Single().Kind==ResultKind.NotConfigured,"Третий источник работает в чате без открытия окна сайта");
            var liveHttp=new BotHttp();liveHttp.Reply(me);liveHttp.Reply(profile);
            var fixtureBot=new DiscordBotSource(liveHttp);
            await fixtureBot.ConnectAsync(credential,false,startGateway:false);
            FieldValue<DiscordBotSource?>(win,"_bot")?.Dispose();
            win.GetType().GetField("_bot",System.Reflection.BindingFlags.NonPublic|System.Reflection.BindingFlags.Instance)!.SetValue(win,fixtureBot);
            input.Text=id;Invoke(win,"Submit");
            await WaitFor(()=>store.Entries(chat.Key).Count==2 && store.Entries(chat.Key).All(e=>!e.Busy));
            Check(store.ApiSnapshots(id).Count==1 && store.Entries(chat.Key).Last().Results.Single().Kind==ResultKind.Ready,
                "Запрос чата через бота сохраняет собственную историю без сайтов");
            var watched=store.GetPerson(id);watched.Watching=true;store.Save(watched);liveHttp.Reply(profile);
            Invoke(win,"CheckPeople",id);await WaitFor(()=>!FieldValue<bool>(win,"_watchBusy"));
            Check(store.GetPerson(id).Results.Single().Site==Source.DiscordApi && store.GetPerson(id).Results.Single().Kind==ResultKind.Ready,
                "Наблюдение с одним API-источником обходится без Tracker и Sensor");
            Invoke(win,"BotSettings");
            win.Width=690;win.Height=500;await Task.Delay(280);win.UpdateLayout();
            var rootElement=(FrameworkElement)win.Content;
            var image=new System.Windows.Media.Imaging.RenderTargetBitmap((int)rootElement.ActualWidth,(int)rootElement.ActualHeight,96,96,System.Windows.Media.PixelFormats.Pbgra32);
            image.Render(rootElement);var encoder=new System.Windows.Media.Imaging.PngBitmapEncoder();encoder.Frames.Add(System.Windows.Media.Imaging.BitmapFrame.Create(image));
            Directory.CreateDirectory("../Previews");using var png=File.Create("../Previews/botSettingsCompact.png");encoder.Save(png);
            Check(FieldValue<Border>(win,"_overlay").IsVisible,"Настройки бота доступны в узком окне");
        }
        finally{win.Close();}
    }
}
