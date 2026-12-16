using System.Text.RegularExpressions;
namespace DiscordViewer;
internal static class MediaIdentity
{
    internal static string Of(string value)
    {
        if(!Uri.TryCreate(value,UriKind.Absolute,out var uri))return value.Trim();
        if(uri.Host is "cdn.discordapp.com" or "media.discordapp.net")
        {
            var match=Regex.Match(uri.AbsolutePath,@"^/(avatars|banners)/(\d{15,20})/([A-Za-z0-9_]+)\.[A-Za-z0-9]+$");
            if(match.Success)return match.Groups[1].Value+"/"+match.Groups[2].Value+"/"+match.Groups[3].Value;
        }
        var incidental=new HashSet<string>(StringComparer.OrdinalIgnoreCase){"size","width","height","w","h","quality","q","format","dpr","animated","ex","is","hm","expires","signature","sig","token"};
        string query=string.Join("&",uri.Query.TrimStart('?').Split('&',StringSplitOptions.RemoveEmptyEntries)
            .Where(s=>!incidental.Contains(Uri.UnescapeDataString(s.Split('=')[0]))).Order(StringComparer.Ordinal));
        return uri.GetLeftPart(UriPartial.Path)+(query.Length>0?"?"+query:"");
    }
    internal static bool Allowed(Uri uri)=>uri is {Scheme:"https",IsDefaultPort:true,UserInfo:""} &&
        (uri.Host is "cdn.discordapp.com" or "media.discordapp.net" || Site.Both.Any(s=>s.IsPage(uri)));
    internal static Uri? Preview(string value)
    {
        if(!Uri.TryCreate(value,UriKind.Absolute,out var uri) || !Allowed(uri))return null;
        if(uri.Host is "cdn.discordapp.com" or "media.discordapp.net" && uri.AbsolutePath.EndsWith(".webp",StringComparison.OrdinalIgnoreCase))
        {
            var builder=new UriBuilder(uri){Path=uri.AbsolutePath[..^5]+".png"};return builder.Uri;
        }
        return uri;
    }
}
