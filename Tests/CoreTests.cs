using System.IO;
using System.Text;
using DiscordViewer;

internal static partial class Program
{
    static int checks;
    static void Check(bool valid,string test)
    {
        if(!valid)throw new InvalidOperationException(test);
        checks++;
        Console.WriteLine("PASS  "+test);
    }
    static async Task CoreTests()
    {
        string id="159985870458322944";
        string secondId="245678901234567890";
        var idQuery=new Query(id,true);
        foreach(var s in new[]{id,"<@"+id+">","<@!"+id+">","  "+id+"  ","https://discord.com/users/"+id,
          "https://discord-tracker.com/tracker/user/"+id+"/",Source.Tracker.Profile(id),Source.Sensor.Profile(id)+"?ref=123"})
            Check(Query.TryParse(s,out var result,out _) && result==idQuery,"ID  "+s);
        foreach(var s in new[]{"@One.Name","one.name"," ONE.NAME "})
            Check(Query.TryParse(s,out var result,out _) && result.Label=="@one.name","Имя  "+s);
        Check(Query.TryParse("@3344",out _,out _),"Имя из цифр");
        foreach(var s in new[]{"","a","123","123 dot"," @","@a..b","ab\ncd","<@&"+id+">","https://discord.com@host.invalid/users/"+id,
           "https://discord.com.evil.invalid/users/"+id,"https://notdiscord-sensor.com/members/"+id,"18446744073709551616","9999999999999999999",
           "http://discord.com/users/"+id,"https://discord.com:454/users/"+id,"../test","javascript:alert(1)","<@x>","@"+new string('x',33)})
            Check(!Query.TryParse(s,out _,out _),"Отклонён ввод  "+s.Replace("\n"," "));
        Check(Query.DateOf("175928847299117063")?.ToUnixTimeMilliseconds()==1462015105796,"Время Discord Snowflake");
        var sample=new Snapshot("profile",["username:\nviewer.example","Discord ID: "+id,"Тег: DV","Репутация: 99","Просмотров: 12 003",
           "Регистрация: 10.02.2020, 03:04:05","Всего в войсе: 1д 4ч 18м","Сообщений:\n23","unknown: ignored"]);
        var parsed=Profiles.Parse(Source.Sensor,idQuery,id,sample);
        Check(parsed is {Kind:ResultKind.Ready,Data.Count:7},"Семь полей Sensor, неизвестные пропущены");
        Check(Profiles.Parse(Source.Tracker,idQuery,id,new Snapshot("profile",["СОЗДАЛ АККАУНТ\n19 июля 2024 00:03","ПРОСМОТРОВ\n5","РЕПУТАЦИЯ\n0"],"demo"))?.Data?.Count==4,"Заголовок и строки Tracker");
        Check(Profiles.Parse(Source.Tracker,idQuery,secondId,sample)?.Kind==ResultKind.Mismatch,"Чужой ID в адресе");
        Check(Profiles.Parse(Source.Sensor,idQuery,id,new Snapshot("profile",["Discord ID: "+secondId,"Просмотры: 400"]))?.Kind==ResultKind.Mismatch,"Чужой ID в тексте");
        Check(Profiles.Parse(Source.Sensor,idQuery,id,new Snapshot("profile",["страница пуста"]))==null,"Пустая страница не даёт ложный ответ");
        string page="Реклама\nDiscord ID:\n"+id+"\nusername: viewer.example\nРепутация:\n99";
        Check(Profiles.FromPasted(Source.Sensor,idQuery,null,page)?.Kind==ResultKind.Manual,"Ручное добавление полей");
        Check(Profiles.FromPasted(Source.Sensor,idQuery,null,"username: viewer.example")?.Kind==ResultKind.Mismatch,"Ручная вставка без ID отклонена");
        Check(Profiles.FromPasted(Source.Sensor,new Query("another",false),null,page)?.Kind==ResultKind.Mismatch,"Проверка имени ручной вставки");
        var conflict=new Lookup {Query=new("demo",false),Results=[new(Source.Sensor,ResultKind.Login,id),new(Source.Tracker,ResultKind.Login,secondId)]};
        string conflictText=Transcript.Answer(conflict);
        Check(conflict.Conflict && conflict.KnownId==null && conflictText.Contains(id) && conflictText.Contains(secondId) && conflictText.Contains("разные ID"),"Разные пользователи по одному имени");
        var folder=Path.GetFullPath(Path.Combine("..","TestData",Guid.NewGuid().ToString("N")));
        var chat=new Chat();
        var entry=new Lookup {ChatKey=chat.Key,Query=idQuery,Results=[parsed!,new(Source.Tracker,ResultKind.Login)]};
        using(var db=new History(folder))
        {
            db.Create(chat);db.Add(chat,entry);
            Check(chat.Name==id && chat.Count==1,"Название из первого запроса");
            chat.Renamed=true; chat.Name="Группа A"; db.Save(chat);
            var next=new Lookup{ChatKey=chat.Key,Query=new("demo",false),Results=[new(Source.Sensor,ResultKind.Waiting)]};
            db.Add(chat,next);
            next.Update(new(Source.Sensor,ResultKind.Missing));
            Check(db.Update(next),"Обновление ответа");
            Check(chat.Name=="Группа A" && chat.Count==2,"Название не перезаписывается");
            Check(db.Entries(chat.Key,1)[0].Key==next.Key && db.Entries(chat.Key,1,1)[0].Key==entry.Key,"Порядок и постраничная загрузка");
            try{db.Add(chat,next);throw new Exception("Принят дубликат");}
            catch(Microsoft.Data.Sqlite.SqliteException){Check(chat.Count==2 && db.Entries(chat.Key).Count==2,"Откат при ошибке записи");}
            chat.Archived=true;db.Save(chat);
            try{db.Add(chat,new Lookup{ChatKey=chat.Key,Query=idQuery});throw new Exception("Архив не защищён");}
            catch(InvalidOperationException){Check(true,"Архив только для чтения");}
            db.Save(new Preferences{LastChat=chat.Key,Tracker=false,Motion=false});
            for(int i=0;i<121;i++)db.Create(new Chat{Name="Игра "+i});
            Check(db.ListChats().Count==122,"Больше сотни чатов");
        }
        byte[] raw=File.ReadAllBytes(Path.Combine(folder,"history.sqlite3"));
        Check(!Encoding.UTF8.GetString(raw).Contains(id) && !Encoding.UTF8.GetString(raw).Contains("viewer.example"),"В базе нет открытых ID и имён");
        using(var db=new History(folder))
        {
            var c=db.ListChats().Single(x=>x.Key==chat.Key);
            var rows=db.Entries(c.Key);
            Check(c.Archived && c.Name=="Группа A" && rows.Count==2 && rows[0].Results.First().Data?.Count==7,"История и архив после перезапуска");
            Check(!db.LoadPreferences().Tracker && !db.LoadPreferences().Motion && db.LoadPreferences().LastChat==chat.Key,"Настройки сохраняются");
            c.Archived=false;db.Save(c);
            Check(!db.ListChats().Single(z=>z.Key==c.Key).Archived,"Восстановление чата");
            var outPath=Path.Combine(folder,"экспорт.txt");
            Transcript.Save(outPath,Transcript.All(c,rows));
            var text=File.ReadAllText(outPath,Encoding.UTF8);
            Check(text.Contains("Группа A") && text.Contains("viewer.example") && text.Contains("12 003") && text.Contains("Профиль не найден") &&
                text.Contains(Source.Sensor.Profile(id)) && text.Contains(Source.Tracker.Profile(id)) && text.Contains("@demo"),"Экспорт TXT с русским текстом и ссылками");
            Check(File.ReadAllBytes(outPath).Take(3).SequenceEqual(new byte[]{239,187,191}),"UTF-8 BOM для Блокнота");
            db.Delete(c.Key);
            Check(!db.Update(entry) && db.Entries(c.Key).Count==0 && db.ListChats().Count==121,"Удаление с каскадом, поздний ответ не восстанавливает чат");
        }
        var bytes=Encoding.UTF8.GetBytes("""{"evt":"READY","data":{"user":{"username":"viewer.user"}}}""");
        using var buffer=new MemoryStream();
        await DiscordLink.WriteAsync(buffer,1,bytes,default);
        buffer.Position=0;
        var (op,payload)=await DiscordLink.FrameAsync(buffer,default);
        Check(op==1 && bytes.SequenceEqual(payload) && DiscordLink.ReadAccount(payload)=="viewer.user","Локальный протокол Discord READY");
        try{await DiscordLink.FrameAsync(new MemoryStream(new byte[]{1,0,0,0,255,255,255,255}),default);throw new Exception("Длина не проверена");}
        catch(InvalidDataException){Check(true,"Защита длины сообщения Discord");}
        Console.WriteLine($"Passed {checks} checks");
    }
}
