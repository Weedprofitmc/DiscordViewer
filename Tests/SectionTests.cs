using System.IO;
using System.Text;
using System.Windows;
using System.Windows.Interop;
using DiscordViewer;
using Microsoft.Web.WebView2.Core;
internal static partial class Program
{
    static async Task SectionTests()
    {
        const string id="159985870458322944",friend="234567890123456789";
        var win=new Window{Width=1200,Height=820,Opacity=0,ShowInTaskbar=false,ShowActivated=false};win.Show();
        var folder=Path.GetFullPath("../TestWeb/sections-"+Guid.NewGuid().ToString("N"));
        using var session=new SiteSession(Source.Sensor,new WindowInteropHelper(win).EnsureHandle(),folder);
        session.Resize(new(0,0,1200,800));
        session.ConfigureForTest=web=>{
            web.AddWebResourceRequestedFilter("*",CoreWebView2WebResourceContext.All);
            web.WebResourceRequested+=(_,args)=>{
                string path=new Uri(args.Request.Uri).AbsolutePath;
                string html=path.StartsWith("/members/")?"<script>location.replace('/viewer_alias')</script>":"""
                    <main><h1>viewer.test</h1><p>Discord ID: {id}</p><p>username: viewer.test</p>
                    <nav><button onclick="section('friends')">Знакомые</button><button onclick="section('names')">Никнеймы</button><button onclick="section('media')">Медиа</button></nav>
                    <div id="tab"></div>
                    <script>
                    function media(kind){document.getElementById('photo').src='https://discord-sensor.com/api/attachments/'+kind+'/fixture?size=128';}
                    function section(kind){
                      const tab=document.getElementById('tab');
                      if(kind==='friends')tab.innerHTML='<section><h2>Возможные друзья</h2><div data-friends-list-links><a class="friend-link" href="/members/{friend}">Знакомый</a><button>Показать ещё</button></div></section>';
                      if(kind==='names')tab.innerHTML='<table><thead><tr><th>Никнейм</th><th>Дата</th></tr></thead><tbody><tr><td>old.name</td><td>01.12.2026</td></tr></tbody></table>';
                      if(kind==='media'){tab.innerHTML='<select onchange="media(this.value)"><option value="avatars">Аватары</option><option value="banners">Баннеры</option></select><img id="photo" width="64" height="64">';media('avatars');}
                    }
                    </script></main>
                    """.Replace("{id}",id).Replace("{friend}",friend);
                args.Response=web.Environment.CreateWebResourceResponse(new MemoryStream(Encoding.UTF8.GetBytes("<!doctype html><meta charset=utf-8>"+html)),
                    200,"OK","Content-Type: text/html; charset=utf-8");
            };
        };
        try
        {
            var time=System.Diagnostics.Stopwatch.StartNew();
            var report=await session.LookupAsync(new(id,true),default);
            Check(report.Kind==ResultKind.Ready && report.Id==id && session.Current?.AbsolutePath=="/viewer_alias","Custom link Sensor сохраняет выбранный ID после перенаправления");
            Check(time.Elapsed.TotalSeconds<14 && report.Sections?.Count>0,"Время наблюдения не мешает стабилизации полей и чтению вкладок");
            Check(report.RelatedPeople?.Single().Id==friend && report.RelationLabel=="Возможные друзья" && !report.RelationsComplete,"Штатная вкладка сохраняет имена знакомых, название и неполноту");
            Check(report.History?.Any(h=>h.Kind=="Имя" && h.Value=="old.name")==true,"История имён читается отдельно от текущего профиля");
            Check(report.History?.Count(h=>h.Kind is "Аватар" or "Баннер")==2,"Аватары и баннеры читаются через штатный переключатель медиа");
        }
        finally{win.Close();}
    }
}

