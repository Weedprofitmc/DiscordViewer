using System.IO;
using System.Security.Cryptography;
using System.Text;
using System.Text.Json;
using System.Windows;
using System.Windows.Automation;
using System.Windows.Controls;
using System.Windows.Media;
using System.Windows.Media.Imaging;
using DiscordViewer;
internal static partial class Program
{
    static IEnumerable<T> Descendants<T>(DependencyObject root) where T:DependencyObject
    {
        if(root is T match)yield return match;
        for(int i=0;i<VisualTreeHelper.GetChildrenCount(root);i++)
            foreach(var child in Descendants<T>(VisualTreeHelper.GetChild(root,i)))yield return child;
    }
    static void Press(FrameworkElement root,string label)
    {
        root.UpdateLayout();
        var button=Descendants<Button>(root).FirstOrDefault(b=>AutomationProperties.GetName(b)==label ||
            Descendants<TextBlock>(b).Any(t=>t.Text==label));
        if(button==null)throw new Exception("Нет кнопки: "+label);
        button.RaiseEvent(new RoutedEventArgs(Button.ClickEvent));
    }
    static byte[] Png(Color color,int width=64,int height=64)
    {
        var pixels=new byte[width*height*4];
        for(int i=0;i<pixels.Length;i+=4){pixels[i]=color.B;pixels[i+1]=color.G;pixels[i+2]=color.R;pixels[i+3]=255;}
        var bitmap=BitmapSource.Create(width,height,96,96,PixelFormats.Bgra32,null,pixels,width*4);
        var encoder=new PngBitmapEncoder();encoder.Frames.Add(BitmapFrame.Create(bitmap));
        using var buffer=new MemoryStream();encoder.Save(buffer);return buffer.ToArray();
    }
    static async Task PersonViewTests()
    {
        const string id="159985870458322944";
        string a="https://cdn.discordapp.com/avatars/"+id+"/old.png?ex=one",b="https://cdn.discordapp.com/avatars/"+id+"/new.png?ex=two";
        string banner="https://cdn.discordapp.com/banners/"+id+"/cover.png?size=1024";
        Report Make(string name,string avatar)=>new(Source.Sensor,ResultKind.Ready,id,
            [new("Имя пользователя",name),new("Отображаемое имя","Имя с длинной русской подписью для проверки переноса"),
             new("Аватар",avatar),new("Баннер",banner),new("О себе","Описание профиля. Проверка длинной строки и сохранённой информации.")]);
        var old=Make("old.name",a) with{Checked=DateTimeOffset.Now.AddDays(-2)};
        var current=Make("new.name",b) with{Checked=DateTimeOffset.Now,
            History=[new("Аватар",a,"10 декабря 2026")],RelationLabel="Возможные друзья",
            RelatedPeople=[new("234567890123456789","Знакомый из тестового снимка")]};
        var win=TestWindow(out var db);
        string folder=FieldValue<string>(win,"_folder");
        void Seed(string url,byte[] png)
        {
            string path=Path.Combine(folder,"Media");Directory.CreateDirectory(path);
            File.WriteAllBytes(Path.Combine(path,Convert.ToHexString(SHA256.HashData(Encoding.UTF8.GetBytes(url)))+".cache"),
                ProtectedData.Protect(png,null,DataProtectionScope.CurrentUser));
        }
        Seed(a,Png(Colors.Coral));Seed(b,Png(Colors.Teal));Seed(banner,Png(Colors.SlateBlue,1600,400));
        async Task Shot(string name,Window? target=null)
        {
            await Task.Delay(130);var root=(FrameworkElement)(target??win).Content;root.UpdateLayout();
            var image=new RenderTargetBitmap((int)root.ActualWidth,(int)root.ActualHeight,96,96,PixelFormats.Pbgra32);image.Render(root);
            var encoder=new PngBitmapEncoder();encoder.Frames.Add(BitmapFrame.Create(image));Directory.CreateDirectory("../Previews");
            using var stream=File.Create("../Previews/"+name+".png");encoder.Save(stream);
        }
        try
        {
            var chat=new Chat{Name="История до обновления",Draft="Мой черновик"};db.Create(chat);
            var lookup=new Lookup{ChatKey=chat.Key,Query=new(id,true),Results=[old]};db.Add(chat,lookup);
            lookup.Results=[current];db.Update(lookup);
            var person=new Person{Id=id,Watching=true,Note="Моя сохранённая заметка",Tags=["Игры"]};
            person.Record([current]);db.Save(person);
            var reports=db.ProfileReports(id);
            Check(reports.Count==2 && reports.Any(r=>r.Checked==old.Checked),"Карточка объединяет ревизии чатов и наблюдения без дубликатов");
            Check(reports.All(r=>r.Id==id),"Карточка не объединяет разных людей");
            var diff=SnapshotComparison.Compare(old,current);
            Check(diff.Count(d=>!d.Same)==2 && diff.Single(d=>d.Name=="Аватар").State=="Изменено","Снимки сравнивают имя и аватар отдельно от неизменённых полей");
            var resized=old with{Data=old.Data!.Select(f=>f.Name=="Аватар"?f with{Value=a.Replace("old.png?ex=one","old.webp?size=512&ex=other")}:f).ToList()};
            Check(SnapshotComparison.Compare(old,resized).All(d=>d.Same),"Размер и подпись изображения не создают ложную разницу снимков");
            Check(SnapshotComparison.Compare(old,old with{Data=[]}).All(d=>d.State=="Не получено в новом снимке"),"Пропавшее поле не называется удалённым");
            Check(SnapshotComparison.Compare(old,old with{Data=[new("Аватар",""){Availability=FieldAvailability.Removed}]}).Single(d=>d.Name=="Аватар").State=="Удалено источником",
                "Подтверждённое удаление отличимо от отсутствия поля");
            try{SnapshotComparison.Compare(old,current with{Site=Source.Tracker});throw new Exception("Смешаны источники");}catch(ArgumentException){}
            Check(true,"Сравнение разных источников отклоняется");
            Check(ProfileMedia.Collect(reports).Count==3,"Галерея объединяет текущие и исторические медиа без повторов");
            string before=JsonSerializer.Serialize(db.Snapshot());
            Invoke(win,"ShowPersonCard",id);await Shot("personCard");
            var overlay=FieldValue<Border>(win,"_overlay");
            Press(overlay,"Медиа");await Shot("personMedia");
            win.Width=690;win.Height=500;await Shot("personMediaCompact");
            Press(overlay,"Снимки");Press(overlay,"Сравнить два снимка");await Shot("snapshotCompareCompact");
            Press(overlay,"Показать все поля");await Shot("snapshotAllCompact");
            Check(overlay.Child is FrameworkElement element && element.ActualWidth<=win.ActualWidth-39,"Карточка и сравнение помещаются в узкое окно");
            Invoke(win,"CloseDialog");
            Check(JsonSerializer.Serialize(db.Snapshot())==before,"Просмотр карточки и сравнения не изменяет историю, настройки и заметки");
            Invoke(win,"ShowPersonCard",id);Press(overlay,"Заметка");overlay.UpdateLayout();
            var note=Descendants<TextBox>(overlay).Single(t=>AutomationProperties.GetName(t)=="Личная заметка");
            note.Text="Обновлённая заметка";
            var latest=db.GetPerson(id);latest.Paused=true;latest.Notifications=true;db.Save(latest);
            Press(overlay,"Сохранить заметку");
            var saved=db.GetPerson(id);
            Check(saved.Note=="Обновлённая заметка" && saved.Paused && saved.Notifications && saved.Snapshots.Count==1,
                "Сохранение заметки сохраняет актуальные настройки и снимки");
            Invoke(win,"CloseDialog");

            var bitmap=(BitmapSource)new ImageSourceConverter().ConvertFrom(Png(Colors.Coral))!;
            bitmap.Freeze();
            var pending=new TaskCompletionSource<BitmapSource?>();
            var media=ProfileMedia.Collect(reports);
            var viewer=new MediaWindow(media,0,(url,token)=>url==media[0].Url?pending.Task:Task.FromResult<BitmapSource?>(bitmap)){
                Owner=win,Opacity=0,ShowInTaskbar=false,ShowActivated=false};
            viewer.Show();
            try
            {
                await Task.Delay(80);
                Check(viewer.WindowState==WindowState.Maximized && viewer.WindowStyle==WindowStyle.None,"Просмотр действительно открывается на весь экран");
                viewer.WindowState=WindowState.Normal;
                Invoke(viewer,"Move",1);await Task.Delay(80);pending.SetResult(null);await Task.Delay(80);
                Check(FieldValue<BitmapSource?>(viewer,"_bitmap")==bitmap,"Запоздавшая загрузка не заменяет новое выбранное изображение");
                Invoke(viewer,"SetScale",2d);
                Check(FieldValue<double>(viewer,"_scale")==2d,"Полноэкранный просмотр изменяет масштаб");
                await Shot("mediaViewer",viewer);
                Invoke(viewer,"Fit");
                Check(FieldValue<bool>(viewer,"_fit"),"Вписывание восстанавливает автоматический размер");
            }
            finally{viewer.Close();}

            using var cache=new MediaCache(Path.Combine(folder,"Media"));
            Check(await cache.GetAsync(a,default,4096)!=null,"Полноэкранное изображение читается из прежнего защищённого кеша");
            Check((await cache.GetAsync(banner,default))?.PixelWidth==800 && (await cache.GetAsync(banner,default,4096))?.PixelWidth==1600,
                "Просмотр получает большее разрешение из тех же кешированных байтов");
            Check(db.ListChats().Any(c=>c.Key==chat.Key && c.Draft=="Мой черновик") && db.GetPerson(id).Note=="Обновлённая заметка",
                "Существующие черновики и личные данные сохранены");
        }
        finally{win.Close();}
    }
}
