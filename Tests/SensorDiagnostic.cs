using System.IO;
using System.Windows;
using System.Windows.Interop;
using DiscordViewer;
using Microsoft.Web.WebView2.Core;
internal static partial class Program
{
    static async Task SensorDiagnostic()
    {
        var win=new Window{Width=1200,Height=820,Opacity=0,ShowInTaskbar=false,ShowActivated=false};
        win.Show();
        var path=Path.GetFullPath("../TestWeb/sensor-diag-"+Guid.NewGuid().ToString("N"));
        using var session=new SiteSession(Source.Sensor,new WindowInteropHelper(win).EnsureHandle(),path);
        CoreWebView2? page=null;
        session.ConfigureForTest=web=>{
            page=web;
            web.NavigationStarting+=(_,e)=>{var u=new Uri(e.Uri);Console.WriteLine("NAV "+u.Host+u.AbsolutePath+" cancelled="+e.Cancel);};
            web.NavigationCompleted+=(_,e)=>Console.WriteLine("HTTP "+e.HttpStatusCode);
        };
        session.Notice=Console.WriteLine;
        session.Resize(new(0,0,1200,800));
        try
        {
            await session.PresentAsync(null,false);
            await Task.Delay(10000);
            session.SignIn();
            await Task.Delay(12000);
            Console.WriteLine("Final "+session.Current?.Host+session.Current?.AbsolutePath);
            var callback=session.Current?.Query.TrimStart('?').Split('&').FirstOrDefault(p=>p.StartsWith("redirect_uri="));
            if(callback!=null && Uri.TryCreate(Uri.UnescapeDataString(callback["redirect_uri=".Length..]),UriKind.Absolute,out var callbackUri))
                Console.WriteLine("OAuth callback "+callbackUri.Host+callbackUri.AbsolutePath);
            Console.WriteLine(await page!.ExecuteScriptAsync("document.title"));
        }
        finally{win.Close();}
    }
}
