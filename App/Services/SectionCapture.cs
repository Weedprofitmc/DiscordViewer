using System.Text.Json;
namespace DiscordViewer;
internal sealed partial class SiteSession
{
    private static readonly string SectionCode=ReadScript("ReadSection.js");
    private sealed record SectionReply(string State,string? Label=null,List<RelatedPerson>? People=null,bool Complete=false,List<ProfileHistoryItem>? History=null);
    private async Task<SectionReply?> ReadSectionAsync(string origin,string basis,string id,string action,string section,CancellationToken cancel)
    {
        cancel.ThrowIfCancellationRequested();
        var before=Current;
        bool Allowed(Uri? uri)=>_site.IsPage(uri) && uri!.GetLeftPart(UriPartial.Authority)==origin &&
            (uri.AbsolutePath==basis || uri.AbsolutePath.StartsWith(basis.TrimEnd('/')+"/",StringComparison.Ordinal));
        if(_disposed || _interactive || !Allowed(before))return null;
        static string Arg(string value)=>JsonSerializer.Serialize(value);
        string js="("+SectionCode+")("+string.Join(",",new[]{origin,basis,id,action,section}.Select(Arg))+")";
        string raw=await Web!.ExecuteScriptAsync(js).WaitAsync(cancel);
        if(!Allowed(Current) || raw=="null" || raw.Length>40000)return null;
        return JsonSerializer.Deserialize<SectionReply>(raw,Options);
    }
    private async Task<Report> CaptureSectionsAsync(Report baseline,CancellationToken cancel)
    {
        if(baseline.Id==null || Current==null || Current.AbsolutePath=="/")return baseline;
        var origin=Current.GetLeftPart(UriPartial.Authority);
        var basis=Current.AbsolutePath.TrimEnd('/');
        var details=new List<SectionInfo>();
        var history=new List<ProfileHistoryItem>();
        var people=new List<RelatedPerson>();
        var data=baseline.Data?.ToList()??[];
        string? relationLabel=baseline.RelationLabel;
        bool complete=baseline.RelationsComplete;
        async Task<SectionReply?> Wait(string label)
        {
            SectionReply? reply=null;
            for(int i=0;i<8;i++)
            {
                await Task.Delay(250,cancel);
                reply=await ReadSectionAsync(origin,basis,baseline.Id,"read",label,cancel);
                if(reply==null || reply.State is "ready" or "login" or "limit")break;
            }
            return reply;
        }
        foreach(var label in _connector.Sections)
        {
            cancel.ThrowIfCancellationRequested();
            var clicked=await ReadSectionAsync(origin,basis,baseline.Id,"click",label,cancel);
            if(clicked?.State!="clicked"){details.Add(new(label,clicked?.State=="login"?"Требуется вход":"Вкладка недоступна"));continue;}
            if(label=="Медиа")
            {
                await Task.Delay(300,cancel);
                foreach(var kind in new[]{"Аватары","Баннеры"})
                {
                    var selected=await ReadSectionAsync(origin,basis,baseline.Id,"select",kind,cancel);
                    if(selected?.State!="clicked")selected=await ReadSectionAsync(origin,basis,baseline.Id,"click",kind,cancel);
                    var reply=selected?.State=="clicked"?await Wait(kind):null;
                    if(reply?.History!=null)history.AddRange(reply.History);
                    details.Add(new(kind,reply?.State=="ready"?"Прочитано":reply?.State=="login"?"Требуется вход":"Нет доступных данных"));
                }
                continue;
            }
            var result=await Wait(label);
            if(result?.State=="limit"){RateLimited();details.Add(new(label,"Лимит запросов"));break;}
            details.Add(new(label,result?.State=="ready"?"Прочитано":result?.State=="login"?"Требуется вход":"Нет доступных данных"));
            if(result?.State!="ready")continue;
            if(result.People!=null)
            {
                people=result.People.Where(p=>Query.IsId(p.Id)&&p.Id!=baseline.Id).GroupBy(p=>p.Id).Select(g=>g.First()).Take(100).ToList();
                relationLabel=result.Label??label;complete=result.Complete;
                if(people.Count>0 || complete)
                {
                    data.RemoveAll(f=>f.Name=="Знакомые");
                    data.Add(new("Знакомые",string.Join("\n",people.Select(p=>p.Id).Order())){Complete=complete,ObservedAt=DateTimeOffset.Now});
                }
            }
            if(result.History!=null)history.AddRange(result.History);
        }
        return baseline with{Data=data,Sections=details,History=history.Distinct().Take(150).ToList(),
            RelatedPeople=people,RelationLabel=relationLabel,RelationsComplete=complete};
    }
}
