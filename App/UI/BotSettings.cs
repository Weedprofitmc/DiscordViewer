using System.IO;
using System.Security.Cryptography;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Threading;
using static DiscordViewer.Ui;
namespace DiscordViewer;
internal sealed partial class ViewerWindow
{
    private DiscordBotSource? _bot;
    private BotCredentials BotSecret=>new(_folder);
    private DiscordBotSource Bot=>_bot??=PrepareBot();
    private DiscordBotSource PrepareBot()
    {
        var source=new DiscordBotSource();
        source.Watch(_store.People().Where(p=>p.Watching && !p.Paused).Select(p=>p.Id));
        source.PresenceObserved+=presence=>Dispatcher.BeginInvoke(()=>{
            if(_closed || !ReferenceEquals(_bot,source) || !source.Connected || !_prefs.DiscordApi)return;
            CommitApiPresence(presence);
        });
        return source;
    }
    private void CommitApiPresence(BotPresence presence)
    {
        var saved=_store.SaveApiPresence(presence);
        if(saved is not {} result)return;
        RefreshEventCount();
        if(result.Changes.Count>0)ShowChangeNotification(result.Person,result.Changes);
        if(_watchView)RenderWatch();
    }
    private IProfileSource ProfileSourceFor(Source source)=>source==Source.DiscordApi?Bot:SourceFor(source).Session;
    private void CommitApiReport(Report report)
    {
        var saved=_store.SaveApiReport(report);
        RefreshEventCount();
        if(saved.Changes.Count>0)ShowChangeNotification(saved.Person,saved.Changes);
        if(_watchView)RenderWatch();
    }
    private async Task AutoConnectBot()
    {
        if(!_prefs.BotAutoConnect || _closed)return;
        try
        {
            string? token=BotSecret.Read();
            if(token==null)return;
            var source=Bot;
            await source.ConnectAsync(token,_prefs.BotPresence);
        }
        catch(Exception e) when(e is IOException or UnauthorizedAccessException or CryptographicException)
        {if(!_closed)Notify("Не удалось прочитать токен бота. Откройте настройки Discord API.",true);}
        catch(OperationCanceledException){}
    }
    private void BotSettings()
    {
        CloseDialog();
        var cancel=new CancellationTokenSource();
        bool presence=_prefs.BotPresence,auto=_prefs.BotAutoConnect;
        var body=V();
        var status=Para(_bot?.ConnectionLabel??"Бот не подключён",14,Text).M(b:6);body.Children.Add(status);
        var connection=Para(_bot?.PresenceLabel??"Получение статусов выключено",12.5,Muted);
        body.Children.Add(connection.M(b:14));
        bool follow=true;
        var refresh=new DispatcherTimer{Interval=TimeSpan.FromMilliseconds(500)};
        refresh.Tick+=(_,_)=>{if(follow && _bot!=null){status.Text=_bot.ConnectionLabel;connection.Text=_bot.PresenceLabel;}};
        refresh.Start();
        body.Children.Add(Para("Создайте приложение и бота в Discord Developer Portal. Скопируйте Bot Token сюда. Токен вашего личного аккаунта не используется.",13.5).M(b:9));
        var token=new PasswordBox{FontFamily=Ui.Font,FontSize=15,Background=Side,Foreground=Text,BorderBrush=Edge,Padding=new(10),MaxLength=256};
        token.Name("Токен бота");
        body.Children.Add(token);
        body.Children.Add(Para("Оставьте поле пустым, чтобы использовать ранее сохранённый токен. Он хранится отдельно от истории под защитой Windows и не попадает в резервные копии.",12,Soft).M(t:7,b:10));
        SoftButton presenceToggle=null!,autoToggle=null!;
        void Toggles()
        {
            presenceToggle.Body(H(Graphic.Icon(presence?Glyph.Check:Glyph.Close,presence?Mint:Soft,14).M(r:7),T("Получать статусы с серверов бота",13,Text)).Left());
            autoToggle.Body(H(Graphic.Icon(auto?Glyph.Check:Glyph.Close,auto?Mint:Soft,14).M(r:7),T("Подключать бота при запуске",13,Text)).Left());
        }
        presenceToggle=Btn("",()=>{presence=!presence;Toggles();},32).Left();
        autoToggle=Btn("",()=>{auto=!auto;Toggles();},32).Left();Toggles();
        body.Children.Add(presenceToggle);body.Children.Add(autoToggle);
        body.Children.Add(Para("Для статусов добавьте бота на свой сервер и включите Presence Intent в Developer Portal. Офлайн и невидимый режим неразличимы. Точный последний вход, личные переписки и список друзей API не предоставляет.",12.5,Muted).M(t:8,b:12));
        var buttons=new WrapPanel();
        SoftButton connect=null!;
        connect=LabelBtn("Подключить",async()=>{
            if(!connect.IsEnabled)return;
            connect.IsEnabled=false;follow=false;status.Text="Проверяем токен бота…";connection.Text="";
            DiscordBotSource? candidate=null;
            try
            {
                string secret=token.Password.Trim();
                if(secret.Length==0)secret=BotSecret.Read()??"";
                if(secret.Length==0){connection.Text="Введите Bot Token из Developer Portal.";return;}
                candidate=PrepareBot();
                bool ok=await candidate.ConnectAsync(secret,presence,cancel.Token);
                if(cancel.IsCancellationRequested || _closed)return;
                status.Text=candidate.ConnectionLabel;connection.Text=candidate.PresenceLabel;
                if(!ok)return;
                BotSecret.Save(secret.StartsWith("Bot ",StringComparison.OrdinalIgnoreCase)?secret[4..].Trim():secret);
                var previous=_bot;_bot=candidate;candidate=null;previous?.Dispose();
                _prefs.BotPresence=presence;_prefs.BotAutoConnect=auto;_prefs.DiscordApi=true;
                _store.Save(_prefs);UpdateToggles();token.Clear();
                status.Text=Bot.ConnectionLabel;connection.Text=Bot.PresenceLabel;follow=true;
                foreach(var known in Bot.KnownPresences)CommitApiPresence(known);
            }
            catch(OperationCanceledException){}
            catch(Exception e) when(e is IOException or UnauthorizedAccessException or CryptographicException)
            {if(!cancel.IsCancellationRequested)connection.Text="Не удалось сохранить токен. Проверьте права на папку приложения.";}
            finally{candidate?.Dispose();if(!cancel.IsCancellationRequested)connect.IsEnabled=true;}
        },Glyph.Plug,true);
        buttons.Children.Add(connect.M(r:8,b:5));
        buttons.Children.Add(LabelBtn("Developer Portal",()=>OpenLink("https://discord.com/developers/applications"),Glyph.External).M(b:5));
        body.Children.Add(buttons);
        body.Children.Add(Btn(T("Отключить и удалить токен",12.5,Red),()=>{
            CloseDialog();
            Prompt("Удалить токен бота?",Para("Бот отключится и сохранённый токен будет удалён с этого компьютера. Чаты, снимки, заметки и события останутся."),()=>{
                try
                {
                    BotSecret.Remove();_bot?.Dispose();_bot=null;
                    _prefs.BotAutoConnect=false;_store.Save(_prefs);
                    CloseDialog();Notify("Токен бота удалён");
                }
                catch(Exception e) when(e is IOException or UnauthorizedAccessException)
                {Notify("Не удалось удалить токен. Проверьте права на папку.",true);}
            },"Удалить",danger:true);
        },30).Left().M(t:10));
        body.Children.Add(Para("Для собственных снимков включите Discord API под полем ввода. В наблюдении можно выбрать людей, события и интервал. Накопление работает, пока DiscordViewer открыт.",12.5,Soft).M(t:10));
        Prompt("Discord API · Бот",body,null,"Закрыть",null,focus:token,width:580);
        _dismiss=()=>{refresh.Stop();cancel.Cancel();cancel.Dispose();};
    }
}
