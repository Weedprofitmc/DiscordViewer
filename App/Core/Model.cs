using System.Globalization;
using System.Text;
using System.Text.Json.Serialization;
using System.Text.RegularExpressions;

namespace DiscordViewer;

internal enum Source { Tracker, Sensor, DiscordApi }

internal static class Site
{
    internal static readonly Source[] Both = [Source.Tracker, Source.Sensor];
    internal static readonly Source[] All = [Source.Tracker,Source.Sensor,Source.DiscordApi];
    internal static string Name(this Source s) => s switch{Source.Tracker=>"Discord Tracker",Source.Sensor=>"Discord Sensor",_=>"Discord API"};
    internal static string Host(this Source s) => s switch{Source.Tracker=>"discord-tracker.com",Source.Sensor=>"discord-sensor.com",_=>"discord.com"};
    internal static string Home(this Source s) => s==Source.DiscordApi?"https://discord.com/developers/applications":"https://" + s.Host() + "/";
    internal static string Profile(this Source s, string? id)
        => Query.IsId(id) ? s==Source.DiscordApi?"https://discord.com/users/"+id:s.Home() + (s == Source.Tracker ? "profile/" : "members/") + id : s.Home();

    internal static bool IsPage(this Source site, Uri? uri) =>
        site!=Source.DiscordApi && uri is { IsAbsoluteUri: true, IsDefaultPort: true, Scheme: "https", UserInfo: "" } &&
        (uri.IdnHost == site.Host() || (site == Source.Sensor && uri.IdnHost == "a.discord-sensor.com"));

    internal static bool IsDiscord(Uri? uri) =>
        uri is { IsAbsoluteUri: true, IsDefaultPort: true, Scheme: "https", UserInfo: "" } &&
        uri.IdnHost is "discord.com" or "www.discord.com" or "canary.discord.com" or "ptb.discord.com";

    internal static string? ReadId(this Source site, Uri? uri)
    {
        if (!site.IsPage(uri)) return null;
        var path = uri!.AbsolutePath.Trim('/').Split('/');
        if (path.Length is 2 or 3 && path[0] == (site == Source.Tracker ? "profile" : "members") && Query.IsId(path[1]) &&
            (path.Length==2 || path[2] is "friends" or "nicknames" or "media" or "avatars" or "banners" or "profile"))
            return path[1];
        if (site == Source.Tracker && path is ["tracker", "user", var id] && Query.IsId(id)) return id;
        return null;
    }
}

internal sealed record Query(string Value, bool IsNumber)
{
    internal const string Help = "Укажите Discord ID, @имя, упоминание или ссылку на профиль.";
    internal string Label => IsNumber ? Value : "@" + Value;
    internal string? Id => IsNumber ? Value : null;

    internal static bool IsId(string? value) => value is { Length: >= 15 and <= 20 } && value[0] != '0'
        && value.All(char.IsAsciiDigit) && ulong.TryParse(value, NumberStyles.None, CultureInfo.InvariantCulture, out _);

    internal static DateTimeOffset? DateOf(string? id)
    {
        if (!IsId(id)) return null;
        long ms = (long)(ulong.Parse(id!, CultureInfo.InvariantCulture) >> 22) + 1420070400000;
        var date = DateTimeOffset.FromUnixTimeMilliseconds(ms);
        return date <= DateTimeOffset.UtcNow.AddMinutes(2) ? date : null;
    }

    internal static bool TryParse(string? raw, out Query result, out string error)
    {
        result = null!;
        error = Help;
        if (string.IsNullOrWhiteSpace(raw) || raw.Length > 512) return false;
        string s = raw.Trim();
        if (s.Any(char.IsControl)) return false;
        var mention = Regex.Match(s, @"^<@!?([0-9]{15,20})>$", RegexOptions.CultureInvariant);
        if (mention.Success) s = mention.Groups[1].Value;
        else if (Uri.TryCreate(s, UriKind.Absolute, out var u))
        {
            var match = Site.IsDiscord(u) ? Regex.Match(u.AbsolutePath, @"^/users/([0-9]{15,20})/?$") : null;
            var id = match is { Success: true } ? match.Groups[1].Value : Source.Tracker.ReadId(u) ?? Source.Sensor.ReadId(u);
            if (id == null) return false;
            s = id;
        }
        if (s.All(char.IsAsciiDigit))
        {
            if (!IsId(s)) { error = "Проверьте длину ID. Для имени из цифр поставьте @ в начале."; return false; }
            if (DateOf(s) == null) { error = "В этом ID дата из будущего. Проверьте цифры."; return false; }
            result = new(s, true);
            return true;
        }
        if (s.StartsWith('@')) s = s[1..];
        if (s.Length is < 2 or > 32 || s.Contains("..") || s.Any(c => !char.IsAsciiLetterOrDigit(c) && c is not ('.' or '_')))
        {
            error = "В имени допустимы латинские буквы, цифры, точка и _. Для серверного ника скопируйте ID.";
            return false;
        }
        result = new(s.ToLowerInvariant(), false);
        return true;
    }
}

internal enum ResultKind
{
    Waiting, Loading, Ready, Login, Challenge, Missing, Unavailable, Changed, Ambiguous,
    Cancelled, Throttled, Mismatch, BrowserMissing, Manual, Restricted, NotConfigured, IdRequired
}

internal enum FieldAvailability { Available, Removed }
internal sealed record Field(string Name, string Value)
{
    public FieldAvailability Availability {get;init;}
    public string? Fingerprint {get;init;}
    public DateTimeOffset? ObservedAt {get;init;}
    public bool Complete {get;init;}
}

internal sealed record Report(Source Site, ResultKind Kind, string? Id = null, List<Field>? Data = null)
{
    public DateTimeOffset Checked { get; init; } = DateTimeOffset.Now;
    public string? RelationLabel {get;init;}
    public bool RelationsComplete {get;init;}
    public List<RelatedPerson> RelatedPeople {get;init;}=[];
    public List<ProfileHistoryItem> History {get;init;}=[];
    public List<SectionInfo> Sections {get;init;}=[];
    internal bool InProgress => Kind is ResultKind.Waiting or ResultKind.Loading;
    internal bool HasFields => Data is { Count: > 0 };
    internal bool NeedsLogin => Kind is ResultKind.Login or ResultKind.Challenge;
    internal string Status => Kind switch
    {
        ResultKind.Waiting => "В очереди",
        ResultKind.Loading => "Идёт поиск…",
        ResultKind.Ready => "Данные профиля",
        ResultKind.Login => "Требуется вход",
        ResultKind.Challenge => "Проверка на сайте",
        ResultKind.Missing => "Профиль не найден",
        ResultKind.Throttled => "Лимит запросов",
        ResultKind.Ambiguous => "Несколько совпадений",
        ResultKind.Unavailable => "Сайт недоступен",
        ResultKind.BrowserMissing => "Нужен WebView2",
        ResultKind.Cancelled => "Поиск прерван",
        ResultKind.Changed => "Проверьте страницу",
        ResultKind.Mismatch => "ID не совпадает",
        ResultKind.Manual => "Из вставленного текста",
        ResultKind.Restricted => "Доступ к профилю ограничен",
        ResultKind.NotConfigured => "Бот не подключён",
        ResultKind.IdRequired => "Нужен числовой ID",
        _ => "Нет ответа"
    };
    internal string? Details => Kind switch
    {
        ResultKind.Login => Site==Source.DiscordApi?"Токен бота отклонён. Откройте настройки Discord API.":"Войдите на сайте через Discord. Затем обновите ответ.",
        ResultKind.Challenge => "Откройте сайт и пройдите проверку в его окне.",
        ResultKind.Throttled => "Сайт просит подождать. Повторите поиск позже.",
        ResultKind.Ambiguous => "Выберите нужный профиль на сайте и отправьте его ID.",
        ResultKind.Unavailable => "Проверьте подключение и повторите запрос.",
        ResultKind.BrowserMissing => "Установите Microsoft Edge WebView2 Runtime или откройте сайт в браузере.",
        ResultKind.Mismatch => "Сайт показал другой профиль. Его данные не сохранены.",
        ResultKind.Changed => "Не удалось прочитать профиль. Откройте сайт, чтобы проверить результат.",
        ResultKind.Restricted => "Сеанс сайта подтверждён, но источник не предоставил доступ к этому разделу.",
        ResultKind.NotConfigured => "Подключите бота в настройках Discord API. Токен вводится только в приложении.",
        ResultKind.IdRequired => "Официальный API не ищет произвольных пользователей по имени. Отправьте числовой Discord ID.",
        _ => null
    };
}

internal sealed class Lookup
{
    public Guid Key { get; set; } = Guid.NewGuid();
    public Guid ChatKey { get; set; }
    public DateTimeOffset Time { get; set; } = DateTimeOffset.Now;
    public required Query Query { get; set; }
    public List<Report> Results { get; set; } = [];
    internal bool Busy => Results.Any(r => r.InProgress);
    internal bool Conflict => Results.Select(r => r.Id).OfType<string>().Distinct().Count() > 1;
    internal string? KnownId => Query.Id ?? (Conflict ? null : Results.Select(r => r.Id).FirstOrDefault(id => id != null));
    internal void Update(Report report)
    {
        int i = Results.FindIndex(x => x.Site == report.Site);
        if (i >= 0) Results[i] = report;
        else Results.Add(report);
    }
}

internal sealed class Chat
{
    public Guid Key { get; set; } = Guid.NewGuid();
    public string Name { get; set; } = "Новый чат";
    public string Preview { get; set; } = "";
    public bool Renamed { get; set; }
    public int Count { get; set; }
    public bool Archived { get; set; }
    public bool Pinned {get;set;}
    public string Draft {get;set;}="";
    public DateTimeOffset Modified { get; set; } = DateTimeOffset.Now;
}

internal sealed class Preferences
{
    public bool Tracker { get; set; } = true;
    public bool Sensor { get; set; } = true;
    public bool DiscordApi {get;set;}
    public bool BotAutoConnect {get;set;}=true;
    public bool BotPresence {get;set;}
    public bool Motion { get; set; } = true;
    public string ClientId { get; set; } = "";
    public Guid? LastChat { get; set; }
    public bool Quiet {get;set;}
    public bool NotificationSound {get;set;}
    public int WatchMinutes {get;set;}=5;
    public bool AutoWatch {get;set;}
    public bool IsSelected(Source s) => s switch{Source.Tracker=>Tracker,Source.Sensor=>Sensor,_=>DiscordApi};
}

internal static class Transcript
{
    internal static readonly CultureInfo Ru = CultureInfo.GetCultureInfo("ru-RU");
    internal static string LocalDate(string id) =>
        Query.DateOf(id)?.ToLocalTime().ToString("d MMMM yyyy 'в' HH:mm", Ru) ?? "не определена";
    internal static string Answer(Lookup entry)
    {
        var sb = new StringBuilder();
        sb.AppendLine(entry.Query.Label + "   ·   " + entry.Time.ToLocalTime().ToString("dd.MM.yyyy HH:mm zzz", Ru));
        if (entry.Conflict) sb.AppendLine("Источники вернули разные ID. Это могут быть разные аккаунты.");
        if (entry.KnownId is { } known)
        {
            if (!entry.Query.IsNumber) sb.AppendLine("Найденный ID   " + known);
            sb.AppendLine("Дата по ID   " + LocalDate(known) + " (местное время)");
            sb.AppendLine("https://discord.com/users/" + known);
        }
        foreach (var r in entry.Results)
        {
            sb.AppendLine().AppendLine(r.Site.Name() + "   ·   " + r.Status);
            if (r.Id is not null && entry.Conflict) sb.AppendLine("ID из поиска   " + r.Id);
            if (r.Data != null)
                foreach (var f in r.Data) sb.AppendLine(f.Name + "   " + f.Value);
            sb.AppendLine(r.Site.Profile(r.Id ?? entry.Query.Id));
        }
        return sb.ToString().TrimEnd();
    }

    internal static string All(Chat chat, IEnumerable<Lookup> entries)
    {
        var sb = new StringBuilder("DiscordViewer   /   " + chat.Name);
        foreach (var e in entries) sb.AppendLine().AppendLine().AppendLine(new string('─', 48)).AppendLine(Answer(e));
        return sb.ToString().TrimEnd();
    }
    internal static void Save(string path, string content) =>
        System.IO.File.WriteAllText(path, content + Environment.NewLine, new UTF8Encoding(true));
}
