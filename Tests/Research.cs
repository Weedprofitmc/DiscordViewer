using System.IO;
using System.Security.Cryptography;
using System.Text;
using System.Windows;
using System.Windows.Interop;
using DiscordViewer;
using Microsoft.Web.WebView2.Core;
internal static partial class Program
{
    static async Task Research()
    {
        var root=Path.GetFullPath("../Research");Directory.CreateDirectory(root);
        var win=new Window{Opacity=0,ShowActivated=false,ShowInTaskbar=false,Width=1250,Height=820};
        win.Show();
        using var session=new SiteSession(Source.Sensor,new WindowInteropHelper(win).EnsureHandle(),Path.GetFullPath("../TestWeb/research"));
        session.ConfigureForTest=web=>{
            web.WebResourceResponseReceived+=async(_,e)=>{
                var u=new Uri(e.Request.Uri);
                if(u.Host!="discord-sensor.com" || !u.AbsolutePath.EndsWith(".js"))return;
                try
                {
                    using var stream=await e.Response.GetContentAsync();
                    using var reader=new StreamReader(stream);
                    var content=await reader.ReadToEndAsync();
                    var name=Convert.ToHexString(SHA256.HashData(Encoding.UTF8.GetBytes(u.AbsolutePath)))[..16]+".js";
                    await File.WriteAllTextAsync(Path.Combine(root,name),content);
                }
                catch(Exception){}
            };
        };
        try
        {
            session.Resize(new(0,0,1250,800));await session.PresentAsync(null,false);
            await Task.Delay(18000);
            Console.WriteLine("Public script files "+Directory.GetFiles(root,"*.js").Length);
        }
        finally{win.Close();}
    }
}
