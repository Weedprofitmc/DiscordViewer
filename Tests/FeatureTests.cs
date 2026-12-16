using System.IO;
using System.Security.Cryptography;
using System.Windows;
using DiscordViewer;
internal static partial class Program
{
    static async Task Features()
    {
        const string id="159985870458322944";
        Check(Batch.TryParse(id+"\n@hello\n"+id,out var queries,out _) && queries.Count==2,"Пакетный ввод и удаление дублей");
        Check(!Batch.TryParse(id+"\nневерно",out queries,out _) && queries.Count==0,"Неверная строка не отправляет часть пакета");
        var root=Path.GetFullPath(Path.Combine("..","TestData",Guid.NewGuid().ToString("N")));
        using(var db=new History(root))
        {
            var c=new Chat();db.Create(c);
            var report=new Report(Source.Sensor,ResultKind.Ready,id,[new("Статус","Онлайн"),new("Последний заход","15.12.2026, 12:15:00")])
                {Checked=DateTimeOffset.Parse("2026-12-15T12:15:00Z")};
            var e=new Lookup{ChatKey=c.Key,Query=new(id,true),Results=[report]};db.Add(c,e);
            var p=new Person{Id=id,Watching=true,Note="Встретились в игре"};
            p.Record([report]);db.Save(p);
            Check(db.GetPerson(id).Timeline.Single().Status=="Онлайн" && db.Search("Встретились").Contains(c.Key),"Заметка ищется вместе с ответами");
            Check(db.Entries(c.Key).Single().Results.Single().Checked==report.Checked,"Время источника сохраняется");
            p.Record([new(Source.Sensor,ResultKind.Login)]);
            Check(p.Results.Single().Kind==ResultKind.Login && p.Timeline.Count==1,"Запрос входа не превращается в оффлайн");
            e.Time=e.Time.AddMinutes(1);e.Results=[report with{Data=[new("Статус","Не в сети")]}];db.Update(e);
            Check(db.Related(e).Single().Results.Single().Data!.Single(f=>f.Name=="Статус").Value=="Онлайн","Обновление сохраняет предыдущий снимок");
            var path=Path.Combine(root,"test.dvb");
            Backup.Write(path,db.Snapshot(),"correct-password");
            try{Backup.Read(path,"wrong-password");throw new Exception("Принят неверный пароль");}
            catch(CryptographicException){Check(true,"Неверный пароль отклонён");}
            var data=Backup.Read(path,"correct-password");
            using var target=new History(root+"-restored");
            Check(target.Restore(data)==1 && target.People().Single().Note==p.Note &&
                target.Revisions().Count==1 && target.AllEntries().Single().ChatKey!=c.Key,"Копия переносит чаты, заметки и историю");
            var changed=File.ReadAllBytes(path);changed[^1]^=1;File.WriteAllBytes(path,changed);
            try{Backup.Read(path,"correct-password");throw new Exception("Повреждение не замечено");}
            catch(CryptographicException){Check(true,"Повреждённая копия отклонена");}
            db.Delete(c.Key);Check(db.Revisions().Count==0,"Удаление чата удаляет его снимки");
        }
        var snapshot=Profiles.Parse(Source.Sensor,new(id,true),id,new("profile",["Статус: Онлайн","Последний заход: 15.12.2026, 12:15:00"]));
        Check(snapshot?.Data?.Count==2,"Онлайн и дата распознаются по явным полям");
        var win=TestWindow(out var store);
        try
        {
            Invoke(win,"ShowWatch");
            Check(FieldValue<bool>(win,"_watchView"),"Отдельная страница наблюдения");
            var p=new Person{Id=id,Name="Тестовый профиль",Watching=true,Note="Демонстрационные данные для проверки интерфейса"};
            p.Record([new(Source.Sensor,ResultKind.Login),new(Source.Tracker,ResultKind.Login)]);
            store.Save(p);Invoke(win,"RenderWatch");
            await Task.Delay(150);
            var rootElement=(FrameworkElement)win.Content;
            void Shot(string name)
            {
                win.UpdateLayout();
                var bmp=new System.Windows.Media.Imaging.RenderTargetBitmap((int)rootElement.ActualWidth,(int)rootElement.ActualHeight,96,96,System.Windows.Media.PixelFormats.Pbgra32);
                bmp.Render(rootElement);
                var enc=new System.Windows.Media.Imaging.PngBitmapEncoder();enc.Frames.Add(System.Windows.Media.Imaging.BitmapFrame.Create(bmp));
                using var output=File.Create(Path.GetFullPath("../Previews/"+name+".png"));enc.Save(output);
            }
            Shot("watch");win.Width=690;win.Height=500;await Task.Delay(150);Shot("watchCompact");
            Invoke(win,"NewChat");
            Check(!FieldValue<bool>(win,"_watchView"),"Возврат к чатам из наблюдения");
        }
        finally{win.Close();}
    }
}
