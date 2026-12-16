using System.IO;
using System.Windows;
using System.Windows.Interop;
using DiscordViewer;
internal static partial class Program
{
    static async Task SessionCheck()
    {
        var win=new Window{Opacity=0,ShowActivated=false,ShowInTaskbar=false,Width=1250,Height=820};win.Show();
        var profile=Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.LocalApplicationData),"DiscordViewer","Sites");
        using var source=new SiteSession(Source.Sensor,new WindowInteropHelper(win).EnsureHandle(),profile);
        source.Trace=Console.WriteLine;
        try
        {
            var result=await source.LookupAsync(new("159985870458322944",true),default);
            Console.WriteLine("Sensor profile check "+result.Kind);
            var auth=await source.VerifySessionAsync();
            Console.WriteLine("Sensor session check "+auth.Access);
            Console.WriteLine(source.Diagnostic);
        }
        finally{win.Close();}
    }
}
