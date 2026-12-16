using System.Text.RegularExpressions;

namespace DiscordViewer;

internal sealed record Snapshot(string State, string[]? Rows = null, string? Heading = null,
    string? Avatar=null,string? Banner=null,string? DisplayName=null,string? About=null,string[]? Acquaintances=null,
    string? RelationLabel=null,bool RelationsComplete=false,string[]? Removed=null);

internal static partial class Profiles
{
    // One recognised field per visible line. Ignore ads, other tabs and free text.
    private sealed record Rule(string Label, string[] Names, Regex Accept);
    private static readonly Regex Number = new(@"^[+\-−]?\d[\d\s.,]*(?:[kкmм]|тыс\.?|млн\.?)?$", RegexOptions.IgnoreCase | RegexOptions.CultureInvariant);
    private static readonly Regex Date = new(@"^(?:\d{1,2}\s+[а-яёa-z]+\s+\d{4}|\d{1,2}[./-]\d{1,2}[./-]\d{4}|\d{4}-\d{1,2}-\d{1,2})(?:,?\s+(?:в\s*)?\d{1,2}:\d\d(?::\d\d)?)?$", RegexOptions.IgnoreCase | RegexOptions.CultureInvariant);
    private static readonly Regex Name = new(@"^@?[A-Za-z0-9._]{2,32}(?:#\d{4})?$", RegexOptions.CultureInvariant);
    private static readonly Rule[] Rules =
    [
        new("Discord ID", ["discord id", "discordid"], new Regex(@"^[1-9][0-9]{14,19}$")),
        new("Имя пользователя", ["имя пользователя", "username"], Name),
        new("Тег", ["тег"], new Regex(@"^[\p{L}\d._+#-]{1,16}$")),
        new("Регистрация", ["дата регистрации", "создал аккаунт", "аккаунт создан", "регистрация"], Date),
        new("Всего в войсе", ["всего в войсе"], new Regex(@"^(?:\d{1,7}\s*(?:дн?\.?|ч\.?|мин\.?|м|сек\.?|с\.?|h|m|s)\s*){1,5}$|^\d{1,6}:\d\d(?::\d\d)?$", RegexOptions.IgnoreCase)),
        new("Просмотры", ["просмотров", "просмотры"], Number),
        new("Репутация", ["репутация"], Number),
        new("Сообщения", ["сообщений"], Number),
        new("Серверы", ["на серверах", "серверов"], Number),
        new("Подписчики", ["подписчиков"], Number),
        new("Подписки", ["подписок"], Number),
        new("Первое появление", ["первое появление"], Date),
        new("Статус", ["статус пользователя", "статус", "status"], new Regex(@"^(?:онлайн|в сети|не в сети|оффлайн|offline|online|idle|dnd|не беспокоить|нет на месте)$",RegexOptions.IgnoreCase)),
        new("Последний заход", ["последний заход", "последний онлайн", "последнее появление", "last seen"], Date)
    ];

    internal static Report? Parse(Source site, Query query, string? routeId, Snapshot snapshot, bool manual = false)
    {
        if (routeId != null && (!Query.IsId(routeId) || Query.DateOf(routeId) == null || query.Id != null && query.Id != routeId))
            return new(site, ResultKind.Mismatch);

        var fields = new Dictionary<string, string>();
        foreach (var row in snapshot.Rows ?? [])
        {
            if (string.IsNullOrWhiteSpace(row) || row.Length > 512) continue;
            var parts = row.Replace('\u00a0', ' ').Replace('\u202f',' ').Split(['\r','\n','\t'], StringSplitOptions.RemoveEmptyEntries | StringSplitOptions.TrimEntries);
            for (int i = 0; i < parts.Length; i++)
            {
                string text = Space().Replace(parts[i], " ");
                foreach (var rule in Rules)
                {
                    var prefix = rule.Names.FirstOrDefault(n => text.StartsWith(n, StringComparison.OrdinalIgnoreCase)
                        && (text.Length == n.Length || text[n.Length] is ' ' or ':'));
                    if (prefix == null) continue;
                    string value = text[prefix.Length..].TrimStart(' ', ':');
                    if (value.Length == 0 && i < parts.Length - 1) value = parts[i + 1].TrimStart(' ', ':');
                    value = Space().Replace(value, " ").Trim();
                    if (value.Length is 0 or > 72 || !rule.Accept.IsMatch(value)) continue;
                    if (rule.Label == "Discord ID" && fields.TryGetValue(rule.Label, out var seen) && seen != value)
                        return new(site, ResultKind.Mismatch);
                    fields.TryAdd(rule.Label, value);
                }
            }
        }
        if (!fields.TryGetValue("Имя пользователя", out var handle) &&
            snapshot.Heading is { } heading && Name.IsMatch(heading) &&
            !new[] { "Discord", "Tracker", "Sensor", "Profile", "User" }.Contains(heading, StringComparer.OrdinalIgnoreCase))
        {
            handle = heading;
            fields.Add("Имя пользователя", handle);
        }
        var bodyId = fields.GetValueOrDefault("Discord ID");
        if (bodyId != null && (Query.DateOf(bodyId) == null || routeId != null && routeId != bodyId || query.Id != null && query.Id != bodyId))
            return new(site, ResultKind.Mismatch);
        if (manual && (bodyId == null || query.Id == null && routeId == null &&
            !string.Equals(handle?.TrimStart('@'), query.Value, StringComparison.OrdinalIgnoreCase))) return new(site, ResultKind.Mismatch);
        var id = bodyId ?? routeId;
        if (id == null) return null;
        fields.Remove("Discord ID");
        void AddText(string key,string? value,int limit)
        {
            if(!string.IsNullOrWhiteSpace(value) && value.Length<=limit && !value.Any(c=>char.IsControl(c) && c is not ('\r' or '\n' or '\t')))
                fields[key]=value.Trim();
        }
        if(snapshot.DisplayName!=handle)AddText("Отображаемое имя",snapshot.DisplayName,72);
        AddText("О себе",snapshot.About,1024);
        foreach(var asset in new[]{("Аватар",snapshot.Avatar),("Баннер",snapshot.Banner)})
            if(Uri.TryCreate(asset.Item2,UriKind.Absolute,out var url) && url.Scheme=="https" && url.IsDefaultPort && url.UserInfo=="" &&
                (url.Host is "cdn.discordapp.com" or "media.discordapp.net" || site.IsPage(url)))
                AddText(asset.Item1,url.AbsoluteUri,2048);
        if(snapshot.Acquaintances is {Length:>0 and <=100} acquaintances && acquaintances.All(Query.IsId))
            fields["Знакомые"]=string.Join("\n",acquaintances.Distinct().Order());
        foreach(var removed in snapshot.Removed??[])
            if(removed is "Аватар" or "Баннер" or "О себе")fields[removed]="";
        if (fields.Count == 0) return null;
        var observed=DateTimeOffset.Now;
        var data = fields.Select(f=>new Field(f.Key,f.Value){
            Fingerprint=f.Key is "Аватар" or "Баннер"?MediaIdentity.Of(f.Value):null,
            ObservedAt=observed,Complete=f.Key!="Знакомые" || snapshot.RelationsComplete,
            Availability=snapshot.Removed?.Contains(f.Key)==true?FieldAvailability.Removed:FieldAvailability.Available
        }).ToList();
        return new(site, manual ? ResultKind.Manual : ResultKind.Ready, id, data){
            Checked=observed,RelationLabel=snapshot.RelationLabel,RelationsComplete=snapshot.RelationsComplete
        };
    }
    [GeneratedRegex(@"[ \t]+")] private static partial Regex Space();

    internal static Report? FromPasted(Source site, Query query, string? resolved, string text)
    {
        if (string.IsNullOrWhiteSpace(text) || text.Length > 24_000) return null;
        var lines = text.Split(['\r','\n'],StringSplitOptions.RemoveEmptyEntries | StringSplitOptions.TrimEntries);
        var rows = lines.Select((s,i) => i+1 == lines.Length ? s : s + "\n" + lines[i+1]).ToArray();
        return Parse(site,query,resolved,new Snapshot("profile",rows),true);
    }
}
