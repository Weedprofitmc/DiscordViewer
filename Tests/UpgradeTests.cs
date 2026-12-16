using System.IO;
using System.Text;
using System.Windows;
using System.Windows.Controls;
using DiscordViewer;
using Microsoft.Data.Sqlite;
internal static partial class Program
{
    static async Task UpgradeTests()
    {
        const string id="159985870458322944";
        string root=Path.GetFullPath("../TestData/upgrade-"+Guid.NewGuid().ToString("N"));
        Guid key;
        var person=new Person{Id=id,Name="Первое имя",Watching=true,Notifications=true,NotifyAcquaintances=true};
        Report Profile(params Field[] fields)=>new(Source.Sensor,ResultKind.Ready,id,fields.ToList());
        using(var db=new History(root))
        {
            var chat=new Chat{Name="Старый чат",Draft="несохранённый ввод",Pinned=true};key=chat.Key;db.Create(chat);
            db.Add(chat,new Lookup{ChatKey=key,Query=new(id,true),Results=[Profile(new Field("О себе","уникальный секретный текст"))]});
            person.Record([Profile(new Field("Статус","Онлайн"))]);db.Save(person);
        }
        // Recreate the actual unversioned shape without altering old encrypted payloads.
        using(var sql=new SqliteConnection("Data Source="+Path.Combine(root,"history.sqlite3")+";Pooling=False"))
        {
            sql.Open();using var command=sql.CreateCommand();
            command.CommandText="DROP TABLE search_index;DROP TABLE metadata;DROP TABLE notice;PRAGMA user_version=0;";command.ExecuteNonQuery();
        }
        using(var db=new History(root))
        {
            Check(db.ListChats().Single().Draft=="несохранённый ввод" && db.ListChats().Single().Pinned,"Миграция сохраняет черновик и закрепление");
            Check(db.Search("секретный").Contains(key),"Миграция создаёт индекс старых ответов");
            person=db.GetPerson(id);
            var changes=person.Record([Profile(new Field("Статус","Не в сети"))]);db.SaveObservation(person,changes);
            Check(db.UnreadCount()==1 && db.Events().Single().Changes.Single().Before=="Онлайн","Наблюдение атомарно сохраняет событие и исходное значение");
            Check(person.Record([Profile(new Field("Статус","Не в сети"))]).Count==0,"Повторный ответ не создаёт дубликат");
            var snapshot=db.Snapshot();snapshot.Events.Add(new(){PersonId="неверный ID",Changes=[]});
            int before=db.ListChats().Count;
            try{db.Restore(snapshot);throw new Exception("Принята неверная копия");}
            catch(InvalidDataException){}
            Check(db.ListChats().Count==before && db.Events().Count==1,"Ошибка импорта откатывает все добавленные чаты и события");
        }
        using(var db=new History(root))
        {
            Check(db.UnreadCount()==1,"Непрочитанное событие переживает перезапуск");
            db.ReadAllEvents();
        }
        using(var db=new History(root))
            Check(db.UnreadCount()==0 && db.Events().Single().Read,"Прочтение сохраняется после перезапуска");
        Check(!Encoding.UTF8.GetString(File.ReadAllBytes(Path.Combine(root,"history.sqlite3"))).Contains("секретный"),"База и поисковый индекс не раскрывают текст ответа");

        var p=new Person{Id=id,Notifications=true,NotifyAcquaintances=true};
        Field Friends(string value,bool complete)=>new("Знакомые",value){Complete=complete};
        p.Record([Profile(Friends("111\n222",false))]);
        Check(p.Record([Profile(Friends("222",false))]).Count==0,"Неполная выдача знакомых не создаёт ложное удаление");
        Check(p.Record([Profile(Friends("111\n222\n333",false))]).Count==1,"Добавление в частичный список сохраняется");
        Check(p.Record([Profile(Friends("333\n111",false))]).Count==0,"Порядок и повторное появление знакомых не создают событие");
        p.NotifyDisplayName=false;p.NotifyName=true;
        p.Record([Profile(new Field("Отображаемое имя","А"),new("Имя пользователя","first"))]);
        var independent=p.Record([Profile(new Field("Отображаемое имя","Б"),new("Имя пользователя","second"))]);
        Check(independent.Count==1 && independent[0].Field=="Имя пользователя","Юзернейм и отображаемое имя включаются независимо");
        p.Record([new(Source.Sensor,ResultKind.Login)]);
        Check(p.Record([Profile(new Field("Имя пользователя","second"))]).Count==0,"Повторный вход не сбрасывает точку сравнения");
        Check(MediaIdentity.Of("https://cdn.discordapp.com/avatars/"+id+"/abc.webp?size=64&ex=one")==
            MediaIdentity.Of("https://cdn.discordapp.com/avatars/"+id+"/abc.png?size=512&ex=two"),"Размер, формат и подпись CDN не считаются новой картинкой");
        var rows=Batch.Parse(id+"\nневерный ввод\n"+id);
        Check(rows.Where(r=>r.Query!=null).Select(r=>r.Query).Distinct().Count()==1 && rows.Any(r=>r.Error!=null),"Пакет хранит ошибки строк и отправляет уникальные запросы");

        var window=TestWindow(out var store);
        try
        {
            store.SaveObservation(person,[new(Source.Sensor,DateTimeOffset.Now,"О себе","Старое описание","Новое описание")]);
            Invoke(window,"ShowEvents");await Task.Delay(150);
            Check(FieldValue<bool>(window,"_eventsView"),"Центр событий открывается отдельно");
            window.Width=690;window.Height=500;window.UpdateLayout();
            var element=(FrameworkElement)window.Content;
            var bitmap=new System.Windows.Media.Imaging.RenderTargetBitmap((int)element.ActualWidth,(int)element.ActualHeight,96,96,System.Windows.Media.PixelFormats.Pbgra32);
            bitmap.Render(element);var encoder=new System.Windows.Media.Imaging.PngBitmapEncoder();encoder.Frames.Add(System.Windows.Media.Imaging.BitmapFrame.Create(bitmap));
            Directory.CreateDirectory("../Previews");using var file=File.Create("../Previews/eventsCompact.png");encoder.Save(file);
            Invoke(window,"ChangeDetails",new PersonChange(Source.Sensor,DateTimeOffset.Now,"О себе","Старый текст","Новый текст"),id);
            Check(FieldValue<Border>(window,"_overlay").IsVisible,"Просмотр изменения открывается в узком окне");
        }
        finally{window.Close();}
    }
}

