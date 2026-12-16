using System.Windows;
using System.IO;
using System.Security.Cryptography;
using System.Windows.Threading;

namespace DiscordViewer;

internal static class Program
{
    [STAThread]
    public static void Main()
    {
        var root=Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.LocalApplicationData),"DiscordViewer");
        using var single=new Mutex(true,@"Local\DiscordViewer.94F06C23.1",out var first);
        using var activate=new EventWaitHandle(false,EventResetMode.AutoReset,@"Local\DiscordViewer.94F06C23.focus");
        if(!first){activate.Set();return;}
        var app=new Application {ShutdownMode=ShutdownMode.OnMainWindowClose};
        Ui.InstallResources(app);
        app.DispatcherUnhandledException+=(_,e)=>
        {
            if(e.Exception is Microsoft.Data.Sqlite.SqliteException or CryptographicException or UnauthorizedAccessException or IOException)
            {
                e.Handled=true;
                MessageBox.Show("Не удалось открыть или сохранить локальную историю. Проверьте права на папку и свободное место.\n\n"+root,
                    "DiscordViewer", MessageBoxButton.OK,MessageBoxImage.Warning);
            }
        };
        try
        {
            var window=new ViewerWindow(root);
            app.MainWindow=window;
            var handle=ThreadPool.RegisterWaitForSingleObject(activate,(_,_)=>app.Dispatcher.BeginInvoke(DispatcherPriority.Normal,()=>{
                var target=app.Windows.OfType<Window>().FirstOrDefault(w=>w is SourceWindow && w.IsVisible)??window;
                if(target.WindowState==WindowState.Minimized)target.WindowState=WindowState.Normal;
                target.Activate();
            }),null,Timeout.Infinite,false);
            try {app.Run(window);}
            finally { handle.Unregister(null); }
        }
        catch(Exception ex)
        {
            MessageBox.Show("Не удалось запустить DiscordViewer. Данные не сброшены.\nПапка приложения  "+root+
                "\nСведения об ошибке  "+ex.GetType().Name+" ("+ex.HResult+")","DiscordViewer",MessageBoxButton.OK,MessageBoxImage.Error);
        }
    }
}
