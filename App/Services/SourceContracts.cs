namespace DiscordViewer;
internal enum SourceAccess { Unknown, SigningIn, SessionConfirmed, ProfileConfirmed, LoginRequired, Challenge, Unavailable }
internal sealed record SourceState(SourceAccess Access,DateTimeOffset Checked,string? Detail=null)
{
    internal string Label=>Access switch{
        SourceAccess.SigningIn=>"Вход выполняется",
        SourceAccess.SessionConfirmed=>"Сеанс подтверждён",
        SourceAccess.ProfileConfirmed=>"Доступ к профилю подтверждён",
        SourceAccess.LoginRequired=>"Требуется вход",
        SourceAccess.Challenge=>"Проверка на сайте",
        SourceAccess.Unavailable=>"Источник недоступен",
        _=>"Вход ещё не проверен"
    };
}
internal interface IProfileSource
{
    Source Site {get;}
    SourceState State {get;}
    Task<Report> LookupAsync(Query query,CancellationToken cancel,Action? began=null);
}
internal sealed class LookupProgress
{
    internal int Total {get;set;}
    internal int Completed {get;set;}
    internal string Current {get;set;}="";
}
internal static class MonitorCoordinator
{
    internal static async Task Run(IEnumerable<Person> people,Func<Source,IProfileSource> source,
        Func<string,Person> latest,Action<Person,List<PersonChange>> commit,CancellationToken token,Action<string>? progress=null,IEnumerable<Source>? sites=null)
    {
        foreach(var original in people)
        {
            token.ThrowIfCancellationRequested();
            var current=latest(original.Id);
            if(!current.Watching || current.Paused)continue;
            progress?.Invoke(current.Id);
            List<Report> reports=[];
            foreach(var site in sites??Site.Both)
            {
                token.ThrowIfCancellationRequested();
                reports.Add(await source(site).LookupAsync(new(current.Id,true),token));
            }
            token.ThrowIfCancellationRequested();
            current=latest(original.Id);
            if(!current.Watching || current.Paused)continue;
            var changes=current.Record(reports);commit(current,changes);
        }
    }
}
