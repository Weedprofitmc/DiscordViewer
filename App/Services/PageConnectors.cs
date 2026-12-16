using System.Text.RegularExpressions;
namespace DiscordViewer;
internal interface IPageConnector
{
    Source Site {get;}
    bool Allows(Uri? uri);
    string[] Sections {get;}
}
internal abstract class PageConnector(Source site):IPageConnector
{
    public Source Site=>site;
    public abstract string[] Sections {get;}
    private static readonly HashSet<string> Reserved=new(StringComparer.OrdinalIgnoreCase){
        "auth","api","servers","functions","gallery","events","news","settings","tos","privacy","links","advertising","faq","feed","tracking","features","legal","login","logout","ref"};
    public bool Allows(Uri? uri)
    {
        if(!site.IsPage(uri))return false;
        var path=uri!.AbsolutePath.Trim('/').Split('/');
        if(path.Length==0 || path[0].Length==0)return true;
        if(site.ReadId(uri)!=null)return true;
        return path.Length<=2 && !Reserved.Contains(path[0]) &&
            Regex.IsMatch(path[0],@"^[a-zA-Z0-9._-]{2,64}$") &&
            (path.Length==1 || path[1] is "friends" or "nicknames" or "media" or "avatars" or "banners" or "profile");
    }
}
internal sealed class SensorConnector():PageConnector(Source.Sensor)
{
    public override string[] Sections=>["Знакомые","Никнеймы","Медиа"];
}
internal sealed class TrackerConnector():PageConnector(Source.Tracker)
{
    public override string[] Sections=>["Знакомые","Никнеймы","Аватары","Баннеры"];
}
internal sealed record RelatedPerson(string Id,string Name);
internal sealed record ProfileHistoryItem(string Kind,string Value,string? Date=null);
internal sealed record SectionInfo(string Name,string Status);
