using System.Security.Cryptography;
using System.Text;
using System.Text.Json;
using Microsoft.Data.Sqlite;
namespace DiscordViewer;
internal sealed partial class History
{
    internal List<Report> ApiSnapshots(string? id=null)=>id==null?
        Read<Report>("SELECT payload FROM api_snapshot ORDER BY ticks DESC"):
        Read<Report>("SELECT payload FROM api_snapshot WHERE person=@p0 ORDER BY ticks DESC",PersonKey(id));
    internal static bool ValidApiSnapshot(Report? r)=>r is {Site:Source.DiscordApi,Kind:ResultKind.Ready,Data.Count:>0 and <=40} &&
        Query.IsId(r.Id) && Query.DateOf(r.Id)!=null && r.Data.All(f=>f!=null && f.Name!=null && f.Value!=null && f.Name.Length<=100 && f.Value.Length<=4096);
    private void InsertApiSnapshot(Report report,SqliteTransaction tx)
    {
        if(!ValidApiSnapshot(report))throw new System.IO.InvalidDataException("Некорректный снимок API.");
        string key=Convert.ToHexString(SHA256.HashData(JsonSerializer.SerializeToUtf8Bytes(report,Json)));
        Execute("INSERT OR IGNORE INTO api_snapshot(id,person,ticks,payload) VALUES(@p0,@p1,@p2,@p3)",tx,
            key,PersonKey(report.Id!),report.Checked.UtcTicks,Seal(report));
    }
    private void CaptureApiSnapshot(Report report,SqliteTransaction tx)
    {
        if(!ValidApiSnapshot(report))return;
        var last=Read<Report>("SELECT payload FROM api_snapshot WHERE person=@p0 ORDER BY ticks DESC,rowid DESC LIMIT 1",tx,PersonKey(report.Id!)).FirstOrDefault();
        if(last!=null && SnapshotComparison.Compare(last,report).All(d=>d.Same))return;
        InsertApiSnapshot(report,tx);
    }
    internal (Person Person,List<PersonChange> Changes) SaveApiReport(Report report)
    {
        if(!ValidApiSnapshot(report))throw new System.IO.InvalidDataException("Некорректный снимок API.");
        var person=GetPerson(report.Id!);
        bool enabled=person.Notifications;
        if(!person.Watching || person.Paused)person.Notifications=false;
        var changes=person.RecordPartial(report);
        person.Notifications=enabled;
        SaveObservation(person,changes);
        return (person,changes);
    }
    internal (Person Person,List<PersonChange> Changes)? SaveApiPresence(BotPresence presence)
    {
        var person=GetPerson(presence.Id);
        if(!person.Watching || person.Paused)return null;
        var prior=person.LastGood.FirstOrDefault(r=>r.Site==Source.DiscordApi) ?? ApiSnapshots(presence.Id).FirstOrDefault();
        var fields=(prior?.Data??[]).Where(f=>f.Name!="Статус").Append(DiscordBotSource.StatusField(presence)).ToList();
        return SaveApiReport(new(Source.DiscordApi,ResultKind.Ready,presence.Id,fields){
            Checked=presence.Time,Sections=[new("Статус","Событие Discord Gateway; остальные поля могут быть из предыдущего снимка.")]});
    }
}
