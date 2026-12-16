namespace DiscordViewer;
internal static class Batch
{
    internal sealed record Row(int Line,Query? Query,string? Error);
    internal static List<Row> Parse(string text)
    {
        var parts=text.Split(['\r','\n',',',';'],StringSplitOptions.RemoveEmptyEntries|StringSplitOptions.TrimEntries);
        if(parts.Length>100)return [new(1,null,"За один раз можно отправить до 100 запросов.")];
        return parts.Select((p,i)=>Query.TryParse(p,out var q,out var error)?new Row(i+1,q,null):new Row(i+1,null,error)).ToList();
    }
    internal static bool TryParse(string text,out List<Query> queries,out string error)
    {
        queries=[];error="";
        var parts=text.Split(['\r','\n',',',';'],StringSplitOptions.RemoveEmptyEntries|StringSplitOptions.TrimEntries);
        if(parts.Length is 0 or >100){error="Отправьте от 1 до 100 ID или имён. Каждый запрос с новой строки.";return false;}
        foreach(var part in parts)
        {
            if(!Query.TryParse(part,out var q,out error)){error="«"+part[..Math.Min(part.Length,48)]+"» — "+error;queries.Clear();return false;}
            if(!queries.Contains(q))queries.Add(q);
        }
        return true;
    }
}
