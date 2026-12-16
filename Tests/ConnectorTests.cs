using System.IO;
using System.Text;
using System.Windows;
using System.Windows.Controls;
using DiscordViewer;
using Microsoft.Web.WebView2.Core;

internal static partial class Program
{
    static async Task WaitFor(Func<bool> done,int seconds=15)
    {
        using var limit=new CancellationTokenSource(TimeSpan.FromSeconds(seconds));
        while(!done())await Task.Delay(45,limit.Token);
    }
    static ViewerWindow TestWindow(out History store)
    {
        var root=Path.GetFullPath(Path.Combine("..","TestData",Guid.NewGuid().ToString("N")));
        var win=new ViewerWindow(root,true){ShowActivated=false,ShowInTaskbar=false,Opacity=0};
        store=FieldValue<History>(win,"_store");
        win.Show();
        return win;
    }
    static async Task LiveWindow()
    {
        var win=TestWindow(out var db);
        try
        {
            foreach(var s in Site.Both)
            {
                var w=(SourceWindow)Invoke(win,"SourceFor",s)!;
                w.Session.Trace=msg=>Console.WriteLine(s+" "+msg);
            }
            var input=FieldValue<TextBox>(win,"_input");
            input.Text="@mee6";
            Invoke(win,"Submit");
            var chat=FieldValue<Chat>(win,"_current");
            await WaitFor(()=>!db.Entries(chat.Key).Single().Busy,120);
            var results=db.Entries(chat.Key).Single().Results;
            foreach(var r in results)Console.WriteLine($"{r.Site}  {r.Kind}   returned an ID: {Query.IsId(r.Id)}");
            Check(results.Count==2 && results.All(r=>r.Kind==ResultKind.Login && Query.IsId(r.Id)), "Оба сайта вернули адреса профилей гостю и запросили вход");
        }
        finally {win.Close();}
    }

    /// <summary>
    /// This test injects local fixture responses into a separate test-only WebView2 profile.
    /// No account or real site is required. The shipping application contains no test pages.
    /// </summary>
    static async Task ConnectorTests()
    {
        string id="1234567890123456789",other="234567890123456789";
        var win=TestWindow(out var db);
        const string tracker="<main><h1>viewer.test</h1><p>DISCORD ID</p><p>{id}</p><p>СОЗДАЛ АККАУНТ</p><p>29 апреля 2024 21:12</p><span>ПРОСМОТРОВ</span><strong>102</strong><div>РЕПУТАЦИЯ</div><div>0</div></main>";
        const string sensor="<main><div>username: viewer.test</div><div>Discord ID: {id}</div><div>Регистрация: 29.04.2024, 21:12:33</div><p>Всего в войсе: <button>17ч 22м</button></p><p>Сообщений: 4 204</p><div style='display:none'>Просмотров: 8000</div></main>";
        try
        {
            string mode="profile";
            foreach(var s in Site.Both)
            {
                var w=(SourceWindow)Invoke(win,"SourceFor",s)!;
                w.Session.Trace=msg=>Console.WriteLine(s+" "+msg);
                Check(!w.Session.AllowNavigation("https://discord.com/login") && !w.Session.AllowNavigation("https://example.net")&&
                    !w.Session.AllowNavigation("file:///C:/Windows") && w.Session.AllowNavigation(s.Home()),"Ограничение переходов "+s);
                w.Session.ConfigureForTest=web=>
                {
                    web.AddWebResourceRequestedFilter("*",CoreWebView2WebResourceContext.All);
                    web.WebResourceRequested+=(_,args)=>
                    {
                        var url=new Uri(args.Request.Uri);
                        string page=(s==Source.Tracker?tracker:sensor).Replace("{id}",mode=="mismatch"?other:s.ReadId(url)??id);
                        if(mode=="presence")page=page.Replace("</main>","<p>Статус: Онлайн</p><p>Последний заход: 15.12.2026, 12:15:00</p></main>");
                        if(mode=="gate")page+="<aside>Чтобы просматривать профили, войдите в аккаунт</aside>";
                        if(mode=="limit")page="<main>Слишком много запросов</main>";
                        if(mode=="missing")page="<main>Пользователь не найден</main>";
                        if(url.AbsolutePath=="/")page=$"""
                            <main><form onsubmit="event.preventDefault(); location.href='{s.Profile(id)}'">
                            <input name="searchValue" type="search" aria-label="Никнейм или ID"/>
                            <button type="submit">Поиск</button></form></main>
                            """;
                        var bytes=Encoding.UTF8.GetBytes("<!doctype html><meta charset=utf-8><title>Fixture</title>"+page);
                        args.Response=web.Environment.CreateWebResourceResponse(new MemoryStream(bytes),200,"OK","Content-Type: text/html; charset=utf-8\r\nCache-Control: no-store");
                    };
                };
            }
            var input=FieldValue<TextBox>(win,"_input");
            input.Text="@viewer.test";
            Invoke(win,"Submit");
            var chat=FieldValue<Chat>(win,"_current");
            Check(chat.Count==1,"Первый запрос создаёт чат");
            Invoke(win,"NewChat");
            input.Text=other;
            Invoke(win,"Submit");
            var next=FieldValue<Chat>(win,"_current");
            await WaitFor(()=>!db.Entries(chat.Key).Single().Busy && !db.Entries(next.Key).Single().Busy,55);
            var results=db.Entries(chat.Key).Single().Results;
            foreach(var report in results)Console.WriteLine(report.Site+" "+report.Status+" "+report.Id+" "+string.Join(", ",report.Data?.Select(f=>f.Name+"="+f.Value)??[]));
            Check(results.Count==2 && results.All(r=>r.Kind==ResultKind.Ready && r.Id==id && r.Data?.Count==4),"WebView2 читает видимые поля двух тестовых страниц");
            Check(!results.Any(r=>r.Data!.Any(f=>f.Value=="8000")),"Скрытые строки не попали в результат");
            Check(db.Entries(next.Key).Single().Results.All(r=>r.Id==other) && next.Key!=chat.Key,"Одновременные запросы не смешиваются");
            var browser=((SourceWindow)Invoke(win,"SourceFor",Source.Sensor)!).Session;
            Query query=new(id,true);
            mode="presence";
            db.Save(new Person{Id=id,Watching=true});
            Invoke(win,"CheckPeople",id);
            await WaitFor(()=>!FieldValue<bool>(win,"_watchBusy"),35);
            var watched=db.GetPerson(id);
            Check(watched.Results.Count==2 && watched.Results.All(r=>r.Kind==ResultKind.Ready) &&
                watched.Timeline.Count==2 && watched.Timeline.All(e=>e.Status=="Онлайн" && e.LastSeen=="15.12.2026, 12:15:00"),
                "Наблюдение получает статус и последний заход из обеих страниц");
            mode="gate";
            var gate=await browser.LookupAsync(query,default);
            Check(gate.Kind==ResultKind.Login && !gate.HasFields,"Экран входа скрывает все поля");
            mode="missing";
            Check((await browser.LookupAsync(query,default)).Kind==ResultKind.Missing,"Нет совпадения");
            mode="mismatch";
            Check((await browser.LookupAsync(query,default)).Kind==ResultKind.Mismatch,"Отличающийся ID с тестовой страницы отклонён");
            mode="limit";
            Check((await browser.LookupAsync(query,default)).Kind==ResultKind.Throttled,"Лимит запросов");
            Invoke(win,"ToggleArchive",next);
            Check(db.ListChats().Single(c=>c.Key==next.Key).Archived,"Архив из главного окна");
            Invoke(win,"ToggleArchive",next);
            Check(!db.ListChats().Single(c=>c.Key==next.Key).Archived,"Восстановление из главного окна");
            Invoke(win,"DeletePrompt",next);
            Invoke(win,"CloseDialog");
            Check(db.Entries(next.Key).Count==1,"Отмена удаления");
            Invoke(win,"RemoveChat",next);
            Check(db.Entries(next.Key).Count==0 && db.Entries(chat.Key).Count==1,"Удаляется только выбранный чат");
        }
        finally {win.Close();}
    }
}
