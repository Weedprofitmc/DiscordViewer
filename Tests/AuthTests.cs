using System.IO;
using System.Text;
using System.Windows;
using System.Windows.Interop;
using DiscordViewer;
using Microsoft.Web.WebView2.Core;
internal static partial class Program
{
    static async Task AuthTests()
    {
        const string id="159985870458322944";
        var win=new Window{Width=1200,Height=820,Opacity=0,ShowInTaskbar=false,ShowActivated=false};
        win.Show();
        var folder=Path.GetFullPath("../TestWeb/auth-"+Guid.NewGuid().ToString("N"));
        CoreWebView2? browser=null;
        using var session=new SiteSession(Source.Sensor,new WindowInteropHelper(win).EnsureHandle(),folder);
        bool hasCookie=false;
        bool popupClosed=false;
        bool simulateSignedIn=false;
        string profile=$"""<main><h1>viewer.test</h1><p>Discord ID: {id}</p><p>username: viewer.test</p></main><div style="opacity:0"><h5>Чтобы просматривать профили, войдите в аккаунт</h5></div>""";
        void Fake(CoreWebView2 web,bool popup)
        {
            web.AddWebResourceRequestedFilter("*",CoreWebView2WebResourceContext.All);
            web.WebResourceRequested+=(_,args)=>
            {
                var uri=new Uri(args.Request.Uri);
                if(uri.AbsolutePath=="/api/get-user-data")
                {
                    string json=simulateSignedIn?"{\"id\":\"159985870458322944\"}":"{}";
                    args.Response=web.Environment.CreateWebResourceResponse(new MemoryStream(Encoding.UTF8.GetBytes(json)),
                        simulateSignedIn?200:401,simulateSignedIn?"OK":"Unauthorized","Content-Type: application/json");
                    return;
                }
                string body=uri.AbsolutePath=="/auth/popup"
                    ?"""<script>document.cookie='fixture_session=ok;path=/;Secure;SameSite=Lax'; if(window.opener)window.opener.postMessage('fixture-auth','https://discord-sensor.com'); setTimeout(()=>window.close(),150);</script>"""
                    :simulateSignedIn?profile:"""<main><h5>Чтобы просматривать профили, войдите в аккаунт</h5><button onclick="window.open('/auth/popup','fixture')">Войти</button></main>""";
                args.Response=web.Environment.CreateWebResourceResponse(new MemoryStream(Encoding.UTF8.GetBytes("<!doctype html><meta charset=utf-8>"+body)),
                    200,"OK","Content-Type: text/html; charset=utf-8\r\nCache-Control: no-store");
            };
        }
        session.ConfigureForTest=web=>{browser=web;Fake(web,false);};
        session.ConfigurePopupForTest=web=>{
            foreach(var popup in Application.Current.Windows.OfType<AuthPopup>()){
                popup.Opacity=0;popup.ShowActivated=false;popup.Closed+=(_,_)=>popupClosed=true;
            }
            Fake(web,true);
        };
        session.Resize(new(0,0,1200,800));
        try
        {
            await session.PresentAsync(id,false);
            await Task.Delay(300);
            await browser!.ExecuteScriptAsync("""
              window.addEventListener('message',e=>{if(e.origin==='https://discord-sensor.com' && e.data==='fixture-auth')localStorage.setItem('fixture_opener','received');});
              document.querySelector('button').click();
              """);
            await WaitFor(()=>popupClosed,10);
            var cookies=await browser.CookieManager.GetCookiesAsync("https://discord-sensor.com");
            hasCookie=cookies.Any(c=>c.Name=="fixture_session" && c.Value=="ok");
            Check(hasCookie,"Окно авторизации сохраняет cookie в том же профиле WebView2");
            Check(await browser.ExecuteScriptAsync("localStorage.getItem('fixture_opener')")=="\"received\"",
                "Сохраняется связь window.opener и обратное сообщение входа");
            // Cookie is a synthetic fixture value, no real account is accessed.
            simulateSignedIn=true;session.Hide();
            Check((await session.VerifySessionAsync()).Access==SourceAccess.SessionConfirmed,"Сеанс подтверждается ответом Sensor, а не наличием cookie");
            var result=await session.LookupAsync(new(id,true),default);
            Check(result.Kind==ResultKind.Ready,"Скрытое окно входа не превращает авторизованный профиль в гостевой");
            Check(session.State.Access==SourceAccess.ProfileConfirmed,"Доступ к профилю подтверждается отдельно от входа");
            await session.PresentAsync(id,true);
            browser.Navigate("https://a.discord-sensor.com/members/"+id);
            await Task.Delay(300);session.Hide();
            Check(session.ProfileUrl(id).StartsWith("https://a.discord-sensor.com/"),"Возврат на домен Sensor сохраняется для последующих запросов");
        }
        finally{win.Close();}
        using var reopened=new SiteSession(Source.Sensor,new WindowInteropHelper(new Window()).EnsureHandle(),folder);
        Check(reopened.ProfileUrl(id).StartsWith("https://a.discord-sensor.com/"),"Выбранный домен Sensor сохраняется после перезапуска");
    }
}
