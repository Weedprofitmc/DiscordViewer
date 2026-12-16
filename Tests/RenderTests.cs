using System.IO;
using System.Reflection;
using System.Windows;
using System.Windows.Media;
using System.Windows.Media.Imaging;
using System.Windows.Controls;
using DiscordViewer;

internal static partial class Program
{
    static object? Invoke(object window,string member,params object[] args)
    {
        var method=window.GetType().GetMethod(member,BindingFlags.NonPublic|BindingFlags.Instance);
        if(method==null)throw new MissingMethodException(member);
        return method.Invoke(window,args);
    }
    static T FieldValue<T>(object instance,string name) =>
        (T)instance.GetType().GetField(name,BindingFlags.Instance|BindingFlags.NonPublic)!.GetValue(instance)!;
    static async Task RenderTests()
    {
        var root=Path.GetFullPath(Path.Combine("..","TestData",Guid.NewGuid().ToString("N")));
        var pictures=Path.GetFullPath(Path.Combine("..","Previews"));
        Directory.CreateDirectory(pictures);
        var win=new ViewerWindow(root,true) {WindowStartupLocation=WindowStartupLocation.Manual,Opacity=0,ShowActivated=false,ShowInTaskbar=false};
        win.Show();
        Ui.Animations=false;
        Invoke(win,"UpdateStatus",new ClientState(true));
        async Task Shot(string name)
        {
            await Task.Delay(280);
            win.UpdateLayout();
            var element=(FrameworkElement)win.Content;
            var bitmap=new RenderTargetBitmap((int)element.ActualWidth,(int)element.ActualHeight,96,96,PixelFormats.Pbgra32);
            bitmap.Render(element);
            var encoder=new PngBitmapEncoder();
            encoder.Frames.Add(BitmapFrame.Create(bitmap));
            using var file=File.Create(Path.Combine(pictures,name+".png"));
            encoder.Save(file);
            Console.WriteLine("Rendered "+name+" "+bitmap.PixelWidth+"x"+bitmap.PixelHeight);
        }
        try
        {
            await Shot("home");
            Invoke(win,"NewChat");
            var input=FieldValue<TextBox>(win,"_input");
            input.Text="1234";
            Invoke(win,"Submit");
            await Shot("error");
            Invoke(win,"Settings",false);
            await Shot("settings");
            Invoke(win,"CloseDialog");
            var store=FieldValue<History>(win,"_store");
            var chat=FieldValue<Chat>(win,"_current");
            var first=new Lookup {ChatKey=chat.Key,Query=new("demo.user",false),
                Results=[new(Source.Tracker,ResultKind.Login,"246810121416182022"),new(Source.Sensor,ResultKind.Login,"135791113151719212")]};
            store.Add(chat,first);
            input.Clear();
            Invoke(win,"ShowSelection");
            await Shot("two");
            Invoke(win,"NewChat");
            chat=FieldValue<Chat>(win,"_current");
            chat.Renamed=true;chat.Name="Проверка очень длинного имени чата для компактного размера рабочего окна";
            var second=new Lookup {ChatKey=chat.Key,Query=new("1234567890123456789",true),
                Results=[new(Source.Tracker,ResultKind.Login),new(Source.Sensor,ResultKind.Login)]};
            store.Add(chat,second);
            Invoke(win,"ShowSelection");
            await Shot("login");
            second.Results=[
                new(Source.Tracker,ResultKind.Ready,second.Query.Id,[new("Имя пользователя","viewer_test"),new("Просмотры","123"),new("Репутация","15")]),
                new(Source.Sensor,ResultKind.Ready,second.Query.Id,[new("Имя пользователя","viewer_test"),new("Регистрация","24.04.2024, 09:11:12"),new("Сообщения","4 589"),new("Всего в войсе","12ч 17м")])];
            store.Update(second);
            Invoke(win,"ShowSelection");
            await Shot("fields");
            win.Width=690;win.Height=500;
            await Shot("compact");
            Invoke(win,"ToggleArchive",chat);
            Invoke(win,"ChangeTab",true);
            await Shot("archived");
            Invoke(win,"NewChat");
            await Shot("compactHome");
            Invoke(win,"DeletePrompt",FieldValue<Chat>(win,"_current"));
            await Shot("delete");
            Invoke(win,"CloseDialog");
        }
        finally {win.Close();}
    }
}
