using System.IO;
using System.Windows;
using System.Windows.Interop;
using DiscordViewer;

internal static partial class Program
{
    [STAThread]
    static int Main(string[] args)
    {
        var app = new Application { ShutdownMode = ShutdownMode.OnExplicitShutdown };
        int exitCode = 0;
        app.Startup += async (_,_) =>
        {
            try { await Run(args); Console.WriteLine("OK"); }
            catch(Exception e) { Console.WriteLine(e); exitCode = 1; }
            finally { app.Shutdown(); }
        };
        app.Run();
        return exitCode;
    }

    static async Task Run(string[] args)
    {
        Ui.InstallResources(Application.Current);
        if(args.Contains("--research"))await Research();
        if(args.Contains("--session-check"))await SessionCheck();
        if(args.Contains("--ui")) await RenderTests();
        if(args.Contains("--core")) await CoreTests();
        if(args.Contains("--upgrade")) await UpgradeTests();
        if(args.Contains("--personviews")) await PersonViewTests();
        if(args.Contains("--bot")) await BotTests();
        if(args.Contains("--sections")) await SectionTests();
        if(args.Contains("--features")) await Features();
        if(args.Contains("--sensor-diag")) await SensorDiagnostic();
        if(args.Contains("--notifications")) await NotificationTests();
        if(args.Contains("--auth")) await AuthTests();
        if(args.Contains("--media")) await MediaTests();
        if(args.Contains("--connector")) await ConnectorTests();
        if(args.Contains("--liveui")) await LiveWindow();
        if(args.Contains("--live"))
        {
            string root = Path.GetFullPath(Path.Combine("..","TestWeb", args.Contains("--fresh") ? Guid.NewGuid().ToString("N") : "live2"));
            var windows = Site.Both.Select(s => new Window { Width = 1280, Height = 820, ShowInTaskbar=false, Title = "DiscordViewer test " + s }).ToList();
            var sources = Site.Both.Select((s,i)=>new SiteSession(s,new WindowInteropHelper(windows[i]).EnsureHandle(),root)).ToList();
            try
            {
                foreach(var src in sources)
                {
                    src.Trace = line=>Console.WriteLine($"{DateTime.Now:T} {src.Site} {line}");
                    src.OriginChanged = host=>Console.WriteLine(src.Site+"   " + host);
                    src.ConfigureForTest = web => web.NavigationCompleted += (_,e) => Console.WriteLine($"{src.Site} HTTP {e.HttpStatusCode} {e.WebErrorStatus}");
                }
                List<string> values = args.SkipWhile(a=>a!="--live").Skip(1).ToList();
                if (values.Count == 0) values.Add("mee6");
                foreach(var value in values)
                {
                    if(!Query.TryParse(value, out var query, out var error)) throw new ArgumentException(error);
                    var both = await Task.WhenAll(sources.Select(async src =>
                    {
                        var r=await src.LookupAsync(query,CancellationToken.None);
                        Console.WriteLine($"{src.Site}  {r.Kind}   id={r.Id}   fields={r.Data?.Count}   {src.Current?.AbsolutePath}");
                        return r;
                    }));
                }
            }
            finally { sources.ForEach(x=>x.Dispose()); windows.ForEach(w=>w.Close()); }
        }
        await Task.CompletedTask;
    }
}
