using System.IO;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Media;
using System.Windows.Media.Imaging;
using DiscordViewer;
internal static partial class Program
{
    static async Task NotificationTests()
    {
        const string id="159985870458322944";
        Report Make(Source site,string status,string name)=>new(site,ResultKind.Ready,id,[new("Статус",status),new("Имя пользователя",name)]);
        var p=new Person{Id=id,Watching=true,Notifications=true};
        Check(p.Record([Make(Source.Sensor,"online","first")]).Count==0,"Первое наблюдение не вызывает уведомление");
        Check(p.Record([Make(Source.Sensor,"Онлайн","first")]).Count==0,"Синонимы статуса не вызывают уведомление");
        var changes=p.Record([Make(Source.Sensor,"Не в сети","second")]);
        Check(changes.Count==2,"Уведомления об изменении имени и статуса");
        p.Notifications=false;
        Check(p.Record([Make(Source.Sensor,"online","third")]).Count==0,"Общий переключатель отключает оба события");
        p.Notifications=true;p.NotifyStatus=false;
        Check(p.Record([Make(Source.Sensor,"offline","third")]).Count==0,"Статус отключается независимо");
        p.NotifyName=false;p.NotifyStatus=true;
        Check(p.Record([Make(Source.Sensor,"offline","fourth")]).Count==0,"Имя отключается независимо");
        p.Record([new(Source.Sensor,ResultKind.Login)]);
        Check(p.Record([Make(Source.Sensor,"offline","fourth")]).Count==0,"Вход и возврат не создают ложную смену статуса");
        Check(p.Record([Make(Source.Sensor,"online","fourth")]).Single().Field=="Статус","Изменение после ошибки сравнивается с последним известным статусом");
        Check(p.Record([Make(Source.Tracker,"online","different")]).Count==0,"Разные источники имеют отдельную начальную точку");
        Check(p.Record([new(Source.Sensor,ResultKind.Ready,"234567890123456789",[new("Статус","dnd")])]).Count==0,"Чужой ID не вызывает уведомление");
        var root=Path.GetFullPath("../TestData/notify-"+Guid.NewGuid().ToString("N"));
        using(var db=new History(root)){db.Save(p);}
        using(var db=new History(root)){
            var saved=db.GetPerson(id);
            Check(saved.Notifications && saved.NotifyStatus && !saved.NotifyName && saved.NotificationBaseline.Count==2,
                "Настройки каждого человека и начальные значения переживают перезапуск");
        }
        var win=TestWindow(out var store);
        try
        {
            store.Save(p);Invoke(win,"ShowWatch");
            await Task.Delay(100);
            void Shot(string name)
            {
                win.UpdateLayout();var element=(FrameworkElement)win.Content;
                var image=new RenderTargetBitmap((int)element.ActualWidth,(int)element.ActualHeight,96,96,PixelFormats.Pbgra32);
                image.Render(element);var png=new PngBitmapEncoder();png.Frames.Add(BitmapFrame.Create(image));
                using var output=File.Create("../Previews/"+name+".png");png.Save(output);
            }
            Shot("notifications");
            Ui.Animations=true;
            Invoke(win,"PlayStartup");
            await Task.Delay(280);Shot("startup");
            await Task.Delay(1000);
            Check(FieldValue<System.Windows.Controls.Grid>(win,"_layer").Children.Count==3,"Анимация запуска завершается и освобождает интерфейс");
            Invoke(win,"ShowChangeNotification",p,new List<PersonChange>{new(Source.Sensor,DateTimeOffset.Now,"Статус","offline","online")});
            await Task.Delay(100);
            Check(Application.Current.Windows.OfType<Window>().Any(w=>w.Title.Contains("Изменение профиля")),"Всплывающее уведомление показывается");
            Invoke(win,"CloseChangeNotifications");
            Check(!Application.Current.Windows.OfType<Window>().Any(w=>w.Title.Contains("Изменение профиля")),"Уведомления закрываются");
            var sample=new List<PersonChange>{new(Source.Sensor,DateTimeOffset.Now,"Статус","offline","online")};
            Invoke(win,"ShowChangeNotification",p,sample);
            Invoke(win,"ShowChangeNotification",p,sample);
            p.NotifyStatus=false;store.Save(p);
            FieldValue<List<Window>>(win,"_changeNotifications").Single().Close();
            await Task.Delay(150);
            Check(FieldValue<List<Window>>(win,"_changeNotifications").Count==0 &&
                FieldValue<Queue<(string,List<PersonChange>)>>(win,"_pendingNotifications").Count==0,
                "Отключённое событие проверяется повторно перед показом из очереди");
            p.NotifyStatus=true;store.Save(p);
            FieldValue<Preferences>(win,"_prefs").Quiet=true;
            store.SaveObservation(p,sample);
            Invoke(win,"ShowChangeNotification",p,sample);
            Check(FieldValue<List<Window>>(win,"_changeNotifications").Count==0 && store.UnreadCount()==1,
                "Тихий режим сохраняет событие без всплывающего окна");
        }
        finally{win.Close();}
    }
}
