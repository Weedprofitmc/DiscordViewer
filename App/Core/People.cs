using System.IO;
using System.Security.Cryptography;
using System.Text;
using System.Text.Json;

namespace DiscordViewer;

internal sealed class Person
{
    public string Id {get;set;}="";
    public string Name {get;set;}="";
    public string Note {get;set;}="";
    public bool Watching {get;set;}
    public bool Paused {get;set;}
    public bool Pinned {get;set;}
    public List<string> Tags {get;set;}=[];
    public DateTimeOffset? LastSuccess {get;set;}
    public List<Report> LastGood {get;set;}=[];
    public List<Report> Snapshots {get;set;}=[];
    public bool Notifications {get;set;}
    public bool NotifyStatus {get;set;}=true;
    public bool NotifyName {get;set;}=true;
    public bool NotifyDisplayName {get;set;}=true;
    public bool NotifyTag {get;set;}
    public bool NotifyAvatar {get;set;}=true;
    public bool NotifyBanner {get;set;}=true;
    public bool NotifyAbout {get;set;}
    public bool NotifyAcquaintances {get;set;}
    public List<Report> NotificationBaseline {get;set;}=[];
    public List<PersonChange> Changes {get;set;}=[];
    public DateTimeOffset? Checked {get;set;}
    public List<Report> Results {get;set;}=[];
    public List<Observation> Timeline {get;set;}=[];
    internal List<PersonChange> Record(IEnumerable<Report> results)
        =>RecordCore(results.ToList(),false);
    internal List<PersonChange> RecordPartial(Report report)=>RecordCore([report],true);
    private List<PersonChange> RecordCore(List<Report> results,bool partial)
    {
        var received=results.ToList();
        var changes=ChangeDetection.Observe(this,received);
        var normalized=received.Select(r=>r.Id!=null && r.Id!=Id?new Report(r.Site,ResultKind.Mismatch):r).ToList();
        Results=partial?Results.Where(r=>!normalized.Any(n=>n.Site==r.Site)).Concat(normalized).ToList():normalized;
        Checked=DateTimeOffset.Now;
        foreach(var r in normalized.Where(r=>r.Kind==ResultKind.Ready && r.Id==Id))
        {
            LastSuccess=LastSuccess is {} previous && previous>r.Checked?previous:r.Checked;
            LastGood.RemoveAll(old=>old.Site==r.Site);LastGood.Add(r);
            Snapshots.Insert(0,r);
            var name=r.Data?.FirstOrDefault(f=>f.Name=="Имя пользователя")?.Value;
            if(name!=null)Name=name;
            var status=r.Data?.FirstOrDefault(f=>f.Name=="Статус")?.Value;
            var seen=r.Data?.FirstOrDefault(f=>f.Name=="Последний заход")?.Value;
            if(status==null && seen==null)continue;
            Timeline.Add(new(r.Site,r.Checked,status,seen));
        }
        Timeline=Timeline.OrderByDescending(t=>t.Time).Take(500).ToList();
        Snapshots=Snapshots.Take(100).ToList();
        return changes;
    }
}
internal sealed record PersonChange(Source Site,DateTimeOffset Time,string Field,string Before,string After)
{
    public Field? OldField {get;init;}
    public Field? NewField {get;init;}
}
internal static class ChangeDetection
{
    internal static string Canonical(string field,string value)
    {
        value=value.Trim();
        if(field=="Имя пользователя")return value.TrimStart('@').ToLowerInvariant();
        if(field!="Статус")return value;
        value=value.ToLowerInvariant();
        if(field=="Статус")return value switch
        {
            "в сети" or "онлайн" or "online"=>"online",
            "оффлайн" or "не в сети" or "offline"=>"offline",
            "нет на месте" or "idle"=>"idle",
            "не беспокоить" or "dnd"=>"dnd",
            _=>value
        };
        return value;
    }
    internal static List<PersonChange> Observe(Person person,List<Report> reports)
    {
        var changes=new List<PersonChange>();
        foreach(var report in reports.Where(r=>r.Kind==ResultKind.Ready && r.Id==person.Id))
        {
            var old=person.NotificationBaseline.FirstOrDefault(r=>r.Site==report.Site);
            var fields=old?.Data?.ToDictionary(f=>f.Name)??[];
            foreach(var field in report.Data??[])
            {
                if(field.Name is not ("Статус" or "Имя пользователя" or "Отображаемое имя" or "Тег" or "Аватар" or "Баннер" or "О себе" or "Знакомые"))continue;
                bool enabled=Enabled(person,field.Name);
                var value=field;
                if(fields.TryGetValue(field.Name,out var before))
                {
                    if(field.Name=="Знакомые" && (!before.Complete || !field.Complete))
                    {
                        var known=before.Value.Split('\n',StringSplitOptions.RemoveEmptyEntries).ToHashSet();
                        var incoming=field.Value.Split('\n',StringSplitOptions.RemoveEmptyEntries).ToHashSet();
                        if(!incoming.Except(known).Any()){
                            fields[field.Name]=field with{Value=string.Join("\n",known.Union(incoming).Order()),Complete=false};continue;
                        }
                        value=field with{Value=string.Join("\n",known.Union(incoming).Order()),Complete=false};
                    }
                    string Fingerprint(Field f)=>f.Availability==FieldAvailability.Removed?"<removed>":
                        f.Fingerprint??(f.Name is "Аватар" or "Баннер"?MediaIdentity.Of(f.Value):Canonical(f.Name,f.Value));
                    if(Fingerprint(before)!=Fingerprint(value) && enabled)
                        changes.Add(new(report.Site,report.Checked,field.Name,before.Value,value.Value){OldField=before,NewField=value});
                }
                fields[field.Name]=value;
            }
            person.NotificationBaseline.RemoveAll(r=>r.Site==report.Site);
            person.NotificationBaseline.Add(report with{Data=fields.Values.ToList()});
        }
        person.Changes=changes.Concat(person.Changes).Take(100).ToList();
        return changes;
    }
    internal static bool Enabled(Person p,string field)=>p.Notifications && (field switch{
        "Статус"=>p.NotifyStatus,
        "Имя пользователя"=>p.NotifyName,
        "Отображаемое имя"=>p.NotifyDisplayName,
        "Тег"=>p.NotifyTag,
        "Аватар"=>p.NotifyAvatar,
        "Баннер"=>p.NotifyBanner,
        "О себе"=>p.NotifyAbout,
        "Знакомые"=>p.NotifyAcquaintances,
        _=>false
    });
}
internal sealed record Observation(Source Site,DateTimeOffset Time,string? Status,string? LastSeen);
internal sealed class BackupData
{
    public int Version {get;set;}=3;
    public List<Chat> Chats {get;set;}=[];
    public List<Lookup> Entries {get;set;}=[];
    public List<Person> People {get;set;}=[];
    public List<Lookup> Revisions {get;set;}=[];
    public List<NotificationEvent> Events {get;set;}=[];
    public List<Report> ApiSnapshots {get;set;}=[];
}
internal sealed partial class History
{
    internal List<Person> People()=>Read<Person>("SELECT payload FROM person ORDER BY rowid");
    private static string PersonKey(string id)=>Convert.ToHexString(SHA256.HashData(Encoding.UTF8.GetBytes(id)));
    internal Person GetPerson(string id)=>Read<Person>("SELECT payload FROM person WHERE id=@p0",PersonKey(id)).SingleOrDefault()??new Person{Id=id};
    internal void Save(Person p)
    {
        using var tx=_db.BeginTransaction();SavePerson(p,tx);tx.Commit();
        PersonSaved?.Invoke(p);
    }
    private void SavePerson(Person p,Microsoft.Data.Sqlite.SqliteTransaction? tx)
    {
        if(!Query.IsId(p.Id) || Query.DateOf(p.Id)==null || p.Note.Length>12000 || p.Name.Length>72)throw new InvalidDataException();
        // An opaque deterministic key keeps Discord IDs out of the database index.
        string key=PersonKey(p.Id);
        var old=Read<Person>("SELECT payload FROM person WHERE id=@p0",tx,key).SingleOrDefault();
        Execute("INSERT INTO person(id,payload) VALUES(@p0,@p1) ON CONFLICT(id) DO UPDATE SET payload=@p1",tx,key,Seal(p));
        if((old?.Note??"")!=p.Note)
            foreach(var entry in Read<Lookup>("SELECT payload FROM entry",tx).Where(e=>e.KnownId==p.Id))IndexEntry(entry,tx);
    }
    internal List<Lookup> AllEntries()=>Read<Lookup>("SELECT payload FROM entry ORDER BY n");
    internal List<Lookup> Revisions()=>Read<Lookup>("SELECT payload FROM revision ORDER BY n");
    internal List<Lookup> Related(Lookup entry)=>AllEntries().Concat(Revisions()).Where(e=>e.Key!=entry.Key &&
        (entry.KnownId!=null?e.KnownId==entry.KnownId:e.Query==entry.Query)).OrderByDescending(e=>e.Time).ToList();
    internal BackupData Snapshot()=>new(){Chats=ListChats(),Entries=AllEntries(),People=People(),Revisions=Revisions(),Events=Events(-1),ApiSnapshots=ApiSnapshots()};
    internal int Restore(BackupData data)
    {
        if(data.Version is not (1 or 2 or 3) || data.Chats==null || data.Entries==null || data.People==null || data.Revisions==null || data.Events==null || data.ApiSnapshots==null ||
            data.Chats.Count>100000 || data.Entries.Count>500000 || data.People.Count>100000 || data.Revisions.Count>500000 || data.Events.Count>500000 ||
            data.Chats.Any(c=>c==null) || data.Entries.Any(e=>e==null) || data.Revisions.Any(e=>e==null))
            throw new InvalidDataException("Неверный формат резервной копии.");
        var keys=data.Chats.Select(c=>c.Key).ToHashSet();
        bool InvalidEntry(Lookup e)=>e==null || !keys.Contains(e.ChatKey) || e.Query==null ||
            !Query.TryParse(e.Query.Label,out var q,out _) || q!=e.Query || e.Results==null || e.Results.Count>3 ||
            e.Results.Any(r=>r==null || !Enum.IsDefined(r.Site) || !Enum.IsDefined(r.Kind) ||
                r.Id!=null && !Query.IsId(r.Id) || r.Data is {Count:>40} || r.Data?.Any(f=>f==null || f.Name==null || f.Value==null || f.Name.Length>100 || f.Value.Length>4096)==true);
        if(keys.Count!=data.Chats.Count || data.Entries.Select(e=>e.Key).Distinct().Count()!=data.Entries.Count ||
            data.Chats.Any(c=>c.Key==Guid.Empty || string.IsNullOrWhiteSpace(c.Name) || c.Name.Length>200 || c.Draft==null || c.Draft.Length>16000) ||
            data.Entries.Any(InvalidEntry) || data.Revisions.Any(InvalidEntry) ||
            data.People.Any(p=>p==null || !Query.IsId(p.Id) || Query.DateOf(p.Id)==null || p.Note==null || p.Note.Length>12000 || p.Name==null || p.Name.Length>72 ||
                p.Results==null || p.Timeline==null || p.Timeline.Count>500 || p.Tags==null || p.Tags.Count>100 ||
                p.Tags.Any(t=>t==null || t.Length>100) || p.NotificationBaseline==null || p.Changes==null ||
                p.LastGood==null || p.Snapshots==null || p.Snapshots.Count>100) ||
            data.Events.Any(item=>item==null || !Query.IsId(item.PersonId) || item.PersonName==null || item.PersonName.Length>200 ||
                item.Changes is not {Count:>0 and <=40} ||
                item.Changes.Any(c=>c==null || !Enum.IsDefined(c.Site) || c.Field==null || c.Field.Length>100 ||
                    c.Before==null || c.After==null || c.Before.Length>24000 || c.After.Length>24000)))
            throw new InvalidDataException("Резервная копия содержит некорректные данные.");
        if(data.ApiSnapshots.Count>500000 || data.ApiSnapshots.Any(r=>!ValidApiSnapshot(r)))
            throw new InvalidDataException("Некорректная история Discord API.");
        // Import a separate copy of every chat. Existing history is preserved.
        using var tx=_db.BeginTransaction();
        foreach(var chat in data.Chats)
        {
            var old=chat.Key;
            chat.Key=Guid.NewGuid();
            chat.Count=data.Entries.Count(e=>e.ChatKey==old);
            Execute("INSERT INTO chat(id,updated,payload) VALUES(@p0,@p1,@p2)",tx,chat.Key,chat.Modified.UtcTicks,Seal(chat));
            foreach(var e in data.Entries.Where(e=>e.ChatKey==old))
            {
                e.Key=Guid.NewGuid();e.ChatKey=chat.Key;
                e.Results=e.Results.Select(r=>r.InProgress?r with{Kind=ResultKind.Cancelled}:r).ToList();
                Execute("INSERT INTO entry(id,chat,payload) VALUES(@p0,@p1,@p2)",tx,e.Key,chat.Key,Seal(e));
            }
            foreach(var e in data.Revisions.Where(e=>e.ChatKey==old))
            {
                e.Key=Guid.NewGuid();e.ChatKey=chat.Key;
                Execute("INSERT INTO revision(chat,payload) VALUES(@p0,@p1)",tx,chat.Key,Seal(e));
            }
        }
        foreach(var p in data.People)
        {
            var key=Convert.ToHexString(SHA256.HashData(Encoding.UTF8.GetBytes(p.Id)));
            // Keep an existing local note and watch configuration on collisions.
            Execute("INSERT OR IGNORE INTO person(id,payload) VALUES(@p0,@p1)",tx,key,Seal(p));
        }
        foreach(var item in data.Events)
        {
            if(!Query.IsId(item.PersonId) || item.Changes is not {Count:>0 and <=40})throw new InvalidDataException();
            InsertEvent(item,tx);
        }
        foreach(var report in data.ApiSnapshots)InsertApiSnapshot(report,tx);
        foreach(var e in Read<Lookup>("SELECT payload FROM entry",tx))IndexEntry(e,tx);
        tx.Commit();
        return data.Chats.Count;
    }
}
internal static class Backup
{
    private static readonly byte[] Magic=Encoding.ASCII.GetBytes("DVBACK01");
    internal static void Write(string path,BackupData data,string password)
    {
        if(password.Length<8)throw new ArgumentException("Для копии нужен пароль от 8 символов.");
        byte[] raw=JsonSerializer.SerializeToUtf8Bytes(data,new JsonSerializerOptions{IgnoreReadOnlyProperties=true});
        byte[] salt=RandomNumberGenerator.GetBytes(16),nonce=RandomNumberGenerator.GetBytes(12),tag=new byte[16],cipher=new byte[raw.Length];
        byte[] key=Rfc2898DeriveBytes.Pbkdf2(password,salt,210000,HashAlgorithmName.SHA256,32);
        try
        {
            using var aes=new AesGcm(key,16);
            aes.Encrypt(nonce,raw,cipher,tag,Magic);
            using var stream=new MemoryStream();
            foreach(var part in new[]{Magic,salt,nonce,tag,cipher})stream.Write(part);
            string temp=path+"."+Guid.NewGuid().ToString("N")+".tmp";
            try {File.WriteAllBytes(temp,stream.ToArray());File.Move(temp,path,true);}
            finally {if(File.Exists(temp))File.Delete(temp);}
        }
        finally {CryptographicOperations.ZeroMemory(key);CryptographicOperations.ZeroMemory(raw);}
    }
    internal static BackupData Read(string path,string password)
    {
        var info=new FileInfo(path);
        if(info.Length is <52 or >134217728)throw new InvalidDataException("Размер файла не поддерживается.");
        byte[] bytes=File.ReadAllBytes(path);
        if(!bytes.AsSpan(0,8).SequenceEqual(Magic))throw new InvalidDataException("Это не резервная копия DiscordViewer.");
        byte[] key=Rfc2898DeriveBytes.Pbkdf2(password,bytes.AsSpan(8,16),210000,HashAlgorithmName.SHA256,32);
        byte[] raw=new byte[bytes.Length-52];
        try
        {
            using var aes=new AesGcm(key,16);
            aes.Decrypt(bytes.AsSpan(24,12),bytes.AsSpan(52),bytes.AsSpan(36,16),raw,Magic);
            return JsonSerializer.Deserialize<BackupData>(raw,new JsonSerializerOptions{MaxDepth=32})??throw new InvalidDataException();
        }
        finally {CryptographicOperations.ZeroMemory(key);CryptographicOperations.ZeroMemory(raw);}
    }
}
