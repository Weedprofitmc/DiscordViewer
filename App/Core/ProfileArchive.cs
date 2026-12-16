using System.Security.Cryptography;
using System.Text.Json;
namespace DiscordViewer;

internal sealed record SnapshotDelta(string Name,Field? Before,Field? After,string State)
{
    internal bool Same=>State=="Без изменений";
}
internal static class SnapshotComparison
{
    internal static List<SnapshotDelta> Compare(Report before,Report after)
    {
        if(before.Id==null || before.Id!=after.Id || before.Site!=after.Site)
            throw new ArgumentException("Для сравнения выберите снимки одного человека из одного источника.");
        string Key(Field f)=>f.Availability==FieldAvailability.Removed?"<removed>":
            f.Name is "Аватар" or "Баннер"?f.Fingerprint??MediaIdentity.Of(f.Value):
            f.Name=="Знакомые"?string.Join("\n",f.Value.Split('\n',StringSplitOptions.RemoveEmptyEntries|StringSplitOptions.TrimEntries).Distinct().Order()):
            ChangeDetection.Canonical(f.Name,f.Value);
        var old=(before.Data??[]).GroupBy(f=>f.Name).ToDictionary(g=>g.Key,g=>g.Last());
        var current=(after.Data??[]).GroupBy(f=>f.Name).ToDictionary(g=>g.Key,g=>g.Last());
        return old.Keys.Union(current.Keys).Select(name=>{
            old.TryGetValue(name,out var a);current.TryGetValue(name,out var b);
            string state=b==null?"Не получено в новом снимке":a==null?"Ранее не получено":
                Key(a)==Key(b)?"Без изменений":b.Availability==FieldAvailability.Removed?"Удалено источником":
                name=="Знакомые" && (!a.Complete || !b.Complete)?"Частичная выдача изменилась":"Изменено";
            return new SnapshotDelta(name,a,b,state);
        }).ToList();
    }
}
internal sealed record ProfileMedia(Source Site,string Kind,string Url,DateTimeOffset Observed,string? DateLabel=null)
{
    internal static List<ProfileMedia> Collect(IEnumerable<Report> snapshots)
    {
        var items=new List<ProfileMedia>();
        foreach(var report in snapshots.OrderByDescending(r=>r.Checked))
        {
            foreach(var field in report.Data??[])
                if(field.Name is "Аватар" or "Баннер" && field.Availability!=FieldAvailability.Removed &&
                    Uri.TryCreate(field.Value,UriKind.Absolute,out var uri) && MediaIdentity.Allowed(uri))
                    items.Add(new(report.Site,field.Name,field.Value,field.ObservedAt??report.Checked));
            foreach(var history in report.History)
                if(history.Kind is "Аватар" or "Баннер" && Uri.TryCreate(history.Value,UriKind.Absolute,out var uri) && MediaIdentity.Allowed(uri))
                    items.Add(new(report.Site,history.Kind,history.Value,report.Checked,history.Date));
        }
        // Keep the most recent usable signed URL, but retain provenance between sources.
        return items.GroupBy(i=>(i.Site,i.Kind,MediaIdentity.Of(i.Url))).Select(g=>g.First()).ToList();
    }
}
internal sealed partial class History
{
    internal List<Report> ProfileReports(string id,IEnumerable<Report>? extra=null)
    {
        if(!Query.IsId(id))return [];
        var person=GetPerson(id);
        var reports=person.Snapshots.Concat(person.LastGood).Concat(person.Results).Concat(extra??[]).Concat(ApiSnapshots(id)).ToList();
        // Streaming avoids materializing unrelated chat history. No stored payload is changed.
        foreach(var table in new[]{"entry","revision"})
        {
            using var cmd=Command("SELECT payload FROM "+table+" ORDER BY n DESC",null);
            using var reader=cmd.ExecuteReader();
            while(reader.Read())
            {
                var lookup=Open<Lookup>((byte[])reader.GetValue(0));
                reports.AddRange(lookup.Results.Where(r=>r.Id==id && r.Kind is ResultKind.Ready or ResultKind.Manual && r.HasFields));
            }
        }
        return reports.Where(r=>r.Id==id && r.Kind is ResultKind.Ready or ResultKind.Manual && r.HasFields)
            .GroupBy(r=>Convert.ToHexString(SHA256.HashData(JsonSerializer.SerializeToUtf8Bytes(r,Json))))
            .Select(g=>g.First()).OrderByDescending(r=>r.Checked).ToList();
    }
}
