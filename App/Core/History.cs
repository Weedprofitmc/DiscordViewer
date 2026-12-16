using Microsoft.Data.Sqlite;
using System.IO;
using System.Security.Cryptography;
using System.Text;
using System.Text.Json;

namespace DiscordViewer;

/// <summary>Single writer on the dispatcher. Only opaque keys and ordering data are unencrypted.</summary>
internal sealed partial class History : IDisposable
{
    private static readonly JsonSerializerOptions Json = new() { IgnoreReadOnlyProperties = true };
    private static readonly byte[] Entropy = Encoding.UTF8.GetBytes("DiscordViewer / local history / v1");
    private readonly SqliteConnection _db;
    private static readonly object Sync = new();
    private static bool _initialized;
    internal event Action<Person>? PersonSaved;

    internal History(string folder)
    {
        Directory.CreateDirectory(folder);
        lock (Sync)
        {
            if (!_initialized)
            {
                SQLitePCL.raw.SetProvider(new SQLitePCL.SQLite3Provider_winsqlite3());
                SQLitePCL.raw.FreezeProvider();
                _initialized = true;
            }
        }
        var config = new SqliteConnectionStringBuilder
        {
            DataSource = Path.Combine(folder, "history.sqlite3"),
            Mode = SqliteOpenMode.ReadWriteCreate, Pooling = false, DefaultTimeout = 3
        };
        _db = new(config.ConnectionString);
        _db.Open();
        Execute("""
            PRAGMA foreign_keys=ON;
            PRAGMA secure_delete=ON;
            PRAGMA journal_mode=DELETE;
            CREATE TABLE IF NOT EXISTS chat (id TEXT PRIMARY KEY, updated INTEGER NOT NULL, payload BLOB NOT NULL);
            CREATE TABLE IF NOT EXISTS entry (n INTEGER PRIMARY KEY AUTOINCREMENT, id TEXT UNIQUE NOT NULL,
                chat TEXT NOT NULL REFERENCES chat(id) ON DELETE CASCADE, payload BLOB NOT NULL);
            CREATE INDEX IF NOT EXISTS entry_by_chat ON entry(chat,n);
            CREATE TABLE IF NOT EXISTS preference (key INTEGER PRIMARY KEY, payload BLOB NOT NULL);
            CREATE TABLE IF NOT EXISTS person (id TEXT PRIMARY KEY, payload BLOB NOT NULL);
            CREATE TABLE IF NOT EXISTS revision (n INTEGER PRIMARY KEY AUTOINCREMENT, chat TEXT NOT NULL REFERENCES chat(id) ON DELETE CASCADE, payload BLOB NOT NULL);
            """);
        Migrate();
    }

    private static byte[] Seal<T>(T value)
    {
        byte[] raw = JsonSerializer.SerializeToUtf8Bytes(value, Json);
        try { return ProtectedData.Protect(raw, Entropy, DataProtectionScope.CurrentUser); }
        finally { CryptographicOperations.ZeroMemory(raw); }
    }

    private static T Open<T>(byte[] value)
    {
        byte[] raw = ProtectedData.Unprotect(value, Entropy, DataProtectionScope.CurrentUser);
        try
        {
            var decoded=JsonSerializer.Deserialize<T>(raw, Json) ?? throw new InvalidDataException();
            if(decoded is Lookup entry)
            {
                using var doc=JsonDocument.Parse(raw);
                if(doc.RootElement.TryGetProperty("Results",out var results))
                    for(int i=0;i<entry.Results.Count && i<results.GetArrayLength();i++)
                        if(!results[i].TryGetProperty("Checked",out _))
                            entry.Results[i]=entry.Results[i] with{Checked=entry.Time};
            }
            return decoded;
        }
        finally { CryptographicOperations.ZeroMemory(raw); }
    }

    private SqliteCommand Command(string sql, SqliteTransaction? tx, params object[] args)
    {
        var c = _db.CreateCommand();
        c.CommandText = sql;
        c.Transaction = tx;
        for (int i = 0; i < args.Length; i++)
            c.Parameters.AddWithValue("@p" + i, args[i] is Guid key ? key.ToString("N") : args[i]);
        return c;
    }
    private int Execute(string sql, SqliteTransaction? tx = null, params object[] args)
    {
        using var c = Command(sql, tx, args);
        return c.ExecuteNonQuery();
    }
    private List<T> Read<T>(string sql, params object[] args)
        =>Read<T>(sql,null,args);
    private List<T> Read<T>(string sql,SqliteTransaction? tx,params object[] args)
    {
        var result = new List<T>();
        using var c = Command(sql, tx, args);
        using var reader = c.ExecuteReader();
        while (reader.Read()) result.Add(Open<T>((byte[])reader.GetValue(0)));
        return result;
    }

    internal Preferences LoadPreferences()
    {
        var p = Read<Preferences>("SELECT payload FROM preference WHERE key=1").SingleOrDefault() ?? new();
        if (!p.Sensor && !p.Tracker && !p.DiscordApi) p.Sensor = p.Tracker = true;
        if (!Query.IsId(p.ClientId)) p.ClientId = "";
        return p;
    }
    internal void Save(Preferences prefs) =>
        Execute("INSERT OR REPLACE INTO preference(key,payload) VALUES(1,@p0)", null, Seal(prefs));

    internal List<Chat> ListChats() =>
        Read<Chat>("SELECT payload FROM chat ORDER BY updated DESC,rowid DESC");

    internal void Create(Chat chat) =>
        Execute("INSERT INTO chat(id,updated,payload) VALUES(@p0,@p1,@p2)", null, chat.Key, chat.Modified.UtcTicks, Seal(chat));

    internal void Save(Chat chat, SqliteTransaction? tx = null)
    {
        if (Execute("UPDATE chat SET updated=@p1,payload=@p2 WHERE id=@p0", tx, chat.Key, chat.Modified.UtcTicks, Seal(chat)) != 1)
            throw new InvalidOperationException("Чат не найден");
    }

    internal void Add(Chat chat, Lookup entry)
    {
        if (chat.Archived || entry.ChatKey != chat.Key) throw new InvalidOperationException("Чат недоступен");
        using var tx = _db.BeginTransaction();
        Execute("INSERT INTO entry(id,chat,payload) VALUES(@p0,@p1,@p2)", tx, entry.Key, chat.Key, Seal(entry));
        var old = (chat.Count, chat.Name, chat.Modified, chat.Preview);
        try
        {
            if (chat.Count == 0 && !chat.Renamed) chat.Name = entry.Query.Label;
            chat.Preview = entry.Query.Label;
            chat.Count++;
            chat.Modified = entry.Time;
            Save(chat, tx);
            IndexEntry(entry,tx);
            tx.Commit();
        }
        catch
        {
            (chat.Count, chat.Name, chat.Modified, chat.Preview) = old;
            throw;
        }
    }

    internal bool Update(Lookup entry)
    {
        var old=Read<Lookup>("SELECT payload FROM entry WHERE id=@p0 AND chat=@p1",entry.Key,entry.ChatKey).SingleOrDefault();
        if(old==null)return false;
        using var tx=_db.BeginTransaction();
        static string Signature(Lookup e)=>string.Join("\n",e.Results.Where(r=>r.HasFields).Select(r=>r.Site+" "+r.Id+" "+string.Join("|",r.Data!)));
        if(old.Results.Any(r=>r.HasFields) && Signature(old)!=Signature(entry))
        {
            old.Key=Guid.NewGuid();
            Execute("INSERT INTO revision(chat,payload) VALUES(@p0,@p1)",tx,old.ChatKey,Seal(old));
        }
        bool updated=Execute("UPDATE entry SET payload=@p0 WHERE id=@p1 AND chat=@p2",tx,Seal(entry),entry.Key,entry.ChatKey)==1;
        if(updated)IndexEntry(entry,tx);
        tx.Commit();return updated;
    }

    internal List<Lookup> Entries(Guid key, int limit = -1, int skip = 0)
    {
        var rows = Read<Lookup>("SELECT payload FROM entry WHERE chat=@p0 ORDER BY n DESC LIMIT @p1 OFFSET @p2", key, limit, skip);
        rows.Reverse();
        return rows;
    }

    internal void Delete(Guid id) => Execute("DELETE FROM chat WHERE id=@p0", null, id);
    public void Dispose(){CryptographicOperations.ZeroMemory(_searchKey);_db.Dispose();}
}
