using Microsoft.Data.Sqlite;
using System.Security.Cryptography;
using System.Text;
namespace DiscordViewer;
internal sealed partial class History
{
    internal const int SchemaVersion=3;
    private byte[] _searchKey=[];
    private void Migrate()
    {
        using var versionCommand=Command("PRAGMA user_version",null);
        int version=Convert.ToInt32(versionCommand.ExecuteScalar());
        if(version>SchemaVersion)throw new System.IO.InvalidDataException("База создана более новой версией DiscordViewer.");
        // Additive and transactional. Existing encrypted payloads remain readable.
        using var tx=_db.BeginTransaction();
        Execute("""
            CREATE TABLE IF NOT EXISTS metadata (id INTEGER PRIMARY KEY,payload BLOB NOT NULL);
            CREATE TABLE IF NOT EXISTS notice (id TEXT PRIMARY KEY, ticks INTEGER NOT NULL, unread INTEGER NOT NULL, payload BLOB NOT NULL);
            CREATE INDEX IF NOT EXISTS notice_order ON notice(ticks DESC);
            CREATE TABLE IF NOT EXISTS search_index (token BLOB NOT NULL,chat TEXT NOT NULL REFERENCES chat(id) ON DELETE CASCADE,
                entry TEXT NOT NULL REFERENCES entry(id) ON DELETE CASCADE,PRIMARY KEY(token,entry));
            CREATE INDEX IF NOT EXISTS search_entry ON search_index(entry);
            CREATE TABLE IF NOT EXISTS api_snapshot (id TEXT PRIMARY KEY,person TEXT NOT NULL,ticks INTEGER NOT NULL,payload BLOB NOT NULL);
            CREATE INDEX IF NOT EXISTS api_snapshot_person ON api_snapshot(person,ticks DESC);
            """,tx);
        var key=Read<string>("SELECT payload FROM metadata WHERE id=1",tx).SingleOrDefault();
        if(key==null)
        {
            _searchKey=RandomNumberGenerator.GetBytes(32);
            Execute("INSERT INTO metadata(id,payload) VALUES(1,@p0)",tx,Seal(Convert.ToBase64String(_searchKey)));
        }
        else _searchKey=Convert.FromBase64String(key);
        if(version<2)
        {
            foreach(var e in Read<Lookup>("SELECT payload FROM entry",tx))IndexEntry(e,tx);
            foreach(var p in Read<Person>("SELECT payload FROM person",tx))
                foreach(var change in p.Changes)
                    InsertEvent(new NotificationEvent{PersonId=p.Id,PersonName=p.Name,Time=change.Time,Changes=[change]},tx);
        }
        Execute("PRAGMA user_version="+SchemaVersion,tx);
        tx.Commit();
    }
    private static IEnumerable<string> Grams(string text)
    {
        text=text.ToUpperInvariant();
        for(int i=0;i<text.Length-2;i++)yield return text.Substring(i,3);
    }
    private byte[] Token(string gram)=>HMACSHA256.HashData(_searchKey,Encoding.UTF8.GetBytes(gram))[..16];
    private string SearchText(Lookup entry,SqliteTransaction? tx=null)
    {
        string note=entry.KnownId is {} id?Read<Person>("SELECT payload FROM person WHERE id=@p0",tx,PersonKey(id)).SingleOrDefault()?.Note??"":"";
        return Transcript.Answer(entry)+"\n"+note;
    }
    private void IndexEntry(Lookup entry,SqliteTransaction? tx=null)
    {
        Execute("DELETE FROM search_index WHERE entry=@p0",tx,entry.Key);
        foreach(var gram in Grams(SearchText(entry,tx)).Distinct())
            Execute("INSERT OR IGNORE INTO search_index(token,chat,entry) VALUES(@p0,@p1,@p2)",tx,Token(gram),entry.ChatKey,entry.Key);
    }
    internal HashSet<Guid> Search(string text)=>FindEntries(text).Select(e=>e.ChatKey).ToHashSet();
    internal List<Lookup> FindEntries(string text,Guid? chat=null,int limit=300)
    {
        if(text.Trim().Length<3)return [];
        var grams=Grams(text.Trim()).Distinct().Take(32).Select(Token).ToArray();
        if(grams.Length==0)return [];
        var args=grams.Cast<object>().ToList();
        string placeholders=string.Join(",",Enumerable.Range(0,args.Count).Select(i=>"@p"+i));
        using var cmd=Command($"""
            SELECT e.payload FROM entry e JOIN (
            SELECT entry FROM search_index WHERE token IN ({placeholders})
            GROUP BY entry HAVING COUNT(*)={grams.Length}) s ON e.id=s.entry
            ORDER BY e.n DESC
            """,null,args.ToArray());
        var candidates=new List<Lookup>();
        using(var reader=cmd.ExecuteReader())
            while(reader.Read())
            {
                var e=Open<Lookup>((byte[])reader.GetValue(0));
                if(chat==null || e.ChatKey==chat)candidates.Add(e);
                if(candidates.Count>=2000)break;
            }
        return candidates.Where(e=>SearchText(e).Contains(text.Trim(),StringComparison.OrdinalIgnoreCase)).Take(limit).ToList();
    }
    internal List<NotificationEvent> Events(int limit=300,int skip=0)=>
        Read<NotificationEvent>("SELECT payload FROM notice ORDER BY ticks DESC,rowid DESC LIMIT @p0 OFFSET @p1",limit,skip);
    internal List<NotificationEvent> FilterEvents(Func<NotificationEvent,bool> matches,int limit)
    {
        using var cmd=Command("SELECT payload FROM notice ORDER BY ticks DESC,rowid DESC",null);
        using var reader=cmd.ExecuteReader();
        var result=new List<NotificationEvent>();
        while(reader.Read())
        {
            var item=Open<NotificationEvent>((byte[])reader.GetValue(0));
            if(!matches(item))continue;
            result.Add(item);if(result.Count>=limit)break;
        }
        return result;
    }
    internal int UnreadCount()
    {
        using var c=Command("SELECT COUNT(*) FROM notice WHERE unread=1",null);
        return Convert.ToInt32(c.ExecuteScalar());
    }
    private void InsertEvent(NotificationEvent item,SqliteTransaction? tx=null)=>
        Execute("INSERT OR IGNORE INTO notice(id,ticks,unread,payload) VALUES(@p0,@p1,@p2,@p3)",tx,item.Key,item.Time.UtcTicks,item.Read?0:1,Seal(item));
    internal void SaveObservation(Person p,List<PersonChange> changes)
    {
        using var tx=_db.BeginTransaction();
        SavePerson(p,tx);
        foreach(var report in p.Results.Where(r=>r.Site==Source.DiscordApi && r.Kind==ResultKind.Ready && r.Id==p.Id))
            CaptureApiSnapshot(report,tx);
        foreach(var group in changes.GroupBy(c=>c.Site))
            InsertEvent(new NotificationEvent{PersonId=p.Id,PersonName=p.Name,Time=group.Max(c=>c.Time),Changes=group.ToList()},tx);
        tx.Commit();
        PersonSaved?.Invoke(p);
    }
    internal void ReadEvent(NotificationEvent item)
    {
        item.Read=true;
        Execute("UPDATE notice SET unread=0,payload=@p0 WHERE id=@p1",null,Seal(item),item.Key);
    }
    internal void ReadAllEvents()
    {
        using var tx=_db.BeginTransaction();
        foreach(var item in Read<NotificationEvent>("SELECT payload FROM notice WHERE unread=1",tx))
        {
            item.Read=true;
            Execute("UPDATE notice SET unread=0,payload=@p0 WHERE id=@p1",tx,Seal(item),item.Key);
        }
        tx.Commit();
    }
}
internal sealed class NotificationEvent
{
    public Guid Key {get;set;}=Guid.NewGuid();
    public string PersonId {get;set;}="";
    public string PersonName {get;set;}="";
    public DateTimeOffset Time {get;set;}=DateTimeOffset.Now;
    public bool Read {get;set;}
    public List<PersonChange> Changes {get;set;}=[];
}
