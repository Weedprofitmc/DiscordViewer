using System.Windows;
using System.Windows.Controls;
using System.Windows.Threading;
using static DiscordViewer.Ui;
namespace DiscordViewer;
internal sealed partial class ViewerWindow
{
    private bool _watchView,_watchBusy,_autoWatch;
    private readonly DispatcherTimer _watchTimer=new(){Interval=TimeSpan.FromMinutes(5)};
    private CancellationTokenSource? _watchCancel;
    private string _watchQuery="",_watchTag="";
    private bool _watchPausedOnly;
    private string _checkingId="";
    private int _watchLimit=30;
    private void StartWatchTimer()
    {
        _autoWatch=_prefs.AutoWatch;
        _prefs.WatchMinutes=Math.Clamp(_prefs.WatchMinutes,2,60);
        _watchTimer.Interval=TimeSpan.FromMinutes(_prefs.WatchMinutes);
        _watchTimer.Tick+=(_,_)=>{if(_autoWatch && IsEnabled)CheckPeople();};
        _watchTimer.Start();
    }
    private void ShowWatch()
    {
        FlushDraft();
        _eventsView=false;_watchView=true;_drawer=false;Reflow();RenderWatch();Enter(_body);
    }
    private void RenderWatch()
    {
        if(!_watchView)return;
        _title.Text="Наблюдение";_save.Visibility=Visibility.Collapsed;_menu.Visibility=Visibility.Collapsed;
        _composeHost.Child=null;_body.Children.Clear();
        var page=Grid("*","a *").M(25,21,25,15);
        var controls=page.Put(V());
        var header=Grid("* a");
        header.Put(V(T("Выбранные люди",24,Text,true),Para("Профили, заметки и события из ваших источников.",13.5).M(t:6)));
        header.Put(LabelBtn("Добавить",AddPerson,Glyph.Add,primary:true).M(12),1);
        controls.Children.Add(header);
        var actions=new WrapPanel{Margin=new(0,16,0,9)};
        actions.Children.Add(LabelBtn(_watchBusy?"Остановить":"Проверить сейчас",()=>{if(_watchBusy)_watchCancel?.Cancel();else CheckPeople();},_watchBusy?Glyph.Stop:Glyph.Rotate).M(r:8,b:6));
        actions.Children.Add(LabelBtn(_autoWatch?"Автообновление · вкл":"Автообновление · выкл",()=>{
            _autoWatch=!_autoWatch;_prefs.AutoWatch=_autoWatch;_store.Save(_prefs);
            if(_autoWatch)CheckPeople();RenderWatch();
        },Glyph.Clock).M(r:8,b:6));
        SoftButton interval=null!;
        interval=Btn(T("Раз в "+_prefs.WatchMinutes+" мин.",12.5,Muted),()=>MenuAt(interval,
            new[]{2,5,10,15,30,60}.Select(value=>(Glyph.Clock,value+" минут",(Action)(()=>{
                _prefs.WatchMinutes=value;_store.Save(_prefs);_watchTimer.Interval=TimeSpan.FromMinutes(value);RenderWatch();
            }),false)).ToList()),36,Well,Hover);
        actions.Children.Add(interval.M(r:8,b:6));
        actions.Children.Add(Btn(T(_prefs.Quiet?"Тихий режим · вкл":"Тихий режим",12.5,_prefs.Quiet?Peach:Muted),()=>{
            _prefs.Quiet=!_prefs.Quiet;_store.Save(_prefs);if(_prefs.Quiet)CloseChangeNotifications();RenderWatch();
        },36,Well,Hover).M(r:8,b:6));
        actions.Children.Add(Btn(T(_prefs.NotificationSound?"Звук · вкл":"Звук · выкл",12.5,Muted),()=>{
            _prefs.NotificationSound=!_prefs.NotificationSound;_store.Save(_prefs);RenderWatch();
        },36,Well,Hover).M(b:6));
        controls.Children.Add(actions);
        controls.Children.Add(Para(_watchBusy?"Проверяем  ·  "+_checkingId:
            _autoWatch?"Наблюдение включено. После закрытия приложения проверки остановятся.":"Автообновление выключено. Можно проверить вручную.",12.5,Soft).M(b:11));
        var input=Entry("Поиск по наблюдению",13.5,120);input.Text=_watchQuery;
        var filters=Grid("* a a");
        filters.Put(Field(input,"Имя, ID, заметка или метка",37).M(r:8));
        SoftButton tag=null!;
        tag=Btn(T(_watchTag.Length==0?"Все метки":_watchTag,12.5,Muted),()=>{
            var tags=_store.People().SelectMany(p=>p.Tags).Distinct(StringComparer.OrdinalIgnoreCase).Order().Prepend("").Take(24);
            MenuAt(tag,tags.Select(value=>(Glyph.Layer,value.Length==0?"Все метки":value,(Action)(()=>{_watchTag=value;RenderWatch();}),false)).ToList());
        },36,Well,Hover);
        filters.Put(tag.M(r:6),1);
        filters.Put(Btn(T(_watchPausedOnly?"На паузе":"Все люди",12.5,Muted),()=>{_watchPausedOnly=!_watchPausedOnly;RenderWatch();},36,Well,Hover),2);
        controls.Children.Add(filters.M(b:10));
        var list=V();list.VerticalAlignment=VerticalAlignment.Top;
        page.Put(new FlowScroll{Content=list},0,1);
        void RenderPeople()
        {
            list.Children.Clear();
            var people=_store.People().Where(p=>p.Watching && (!_watchPausedOnly||p.Paused) &&
                (_watchTag.Length==0 || p.Tags.Contains(_watchTag,StringComparer.OrdinalIgnoreCase)) &&
                (p.Name+"\n"+p.Id+"\n"+p.Note+"\n"+string.Join(" ",p.Tags)).Contains(_watchQuery,StringComparison.OrdinalIgnoreCase))
                .OrderByDescending(p=>p.Pinned).ThenBy(p=>p.Name).ToList();
            if(people.Count==0)
                list.Children.Add(Box(Well,12,V(Graphic.Icon(Glyph.Signal,Coral,28).Center(),T("Здесь пока пусто",20,Text,true).Center().M(t:12),
                    Para("Добавьте ID или измените фильтры.",14,Muted).Center().M(t:6)),Line,23));
            foreach(var person in people.Take(_watchLimit))list.Children.Add(PersonCard(person));
            if(people.Count>_watchLimit)list.Children.Add(LabelBtn("Ещё люди",()=>{_watchLimit+=30;RenderPeople();}).Center().M(t:10));
        }
        var delay=new DispatcherTimer{Interval=TimeSpan.FromMilliseconds(220)};
        delay.Tick+=(_,_)=>{delay.Stop();_watchQuery=input.Text.Trim();RenderPeople();};
        input.TextChanged+=(_,_)=>{delay.Stop();delay.Start();};input.Unloaded+=(_,_)=>delay.Stop();
        RenderPeople();_body.Put(page);
    }
    private UIElement PersonCard(Person person)
    {
        var p=V();
        var head=Grid("* a a a a");
        head.Put(Btn(V(T((person.Pinned?"•  ":"")+(person.Name.Length>0?person.Name:person.Id),17,Text,true),T(person.Id,12.5,Soft).M(t:3)).Left(),
            ()=>ShowPersonCard(person.Id),0,pad:0).Tip("Карточка человека"));
        head.Put(IconBtn(Glyph.Edit,"Заметка и метки",()=>EditPerson(person.Id)),1);
        head.Put(IconBtn(Glyph.Clock,"История наблюдений",()=>ObservationHistory(person)),2);
        head.Put(IconBtn(person.Paused?Glyph.Go:Glyph.Stop,person.Paused?"Возобновить":"Приостановить",()=>{
            var current=_store.GetPerson(person.Id);current.Paused=!current.Paused;_store.Save(current);RenderWatch();
        }),3);
        SoftButton menu=null!;
        menu=IconBtn(Glyph.Dots,"Действия с человеком",()=>MenuAt(menu,new(){
            (Glyph.Pin,person.Pinned?"Открепить":"Закрепить",()=>{var current=_store.GetPerson(person.Id);current.Pinned=!current.Pinned;_store.Save(current);RenderWatch();},false),
            (Glyph.At,"Карточка человека",()=>ShowPersonCard(person.Id),false),
            (Glyph.Search,"Новый запрос",()=>{_archive=false;NewChat();Send(new(person.Id,true));},false),
            (Glyph.Close,"Убрать из наблюдения",()=>{var current=_store.GetPerson(person.Id);current.Watching=false;_store.Save(current);RenderWatch();},false)
        }));
        head.Put(menu,4);p.Children.Add(head);
        if(person.Paused)p.Children.Add(T("Наблюдение на паузе",12.5,Peach).M(t:6));
        if(person.Tags.Count>0)p.Children.Add(T(string.Join("  ·  ",person.Tags),12.5,Sensor).M(t:7));
        p.Children.Add(NotificationControls(person).M(t:10));
        if(person.Note.Length>0)p.Children.Add(Para(person.Note,13.5,Muted).M(t:8));
        foreach(var source in Site.All.Where(s=>s!=Source.DiscordApi || _prefs.DiscordApi || person.Results.Any(r=>r.Site==s)))
        {
            var attempt=person.Results.FirstOrDefault(r=>r.Site==source);
            var report=attempt?.Kind==ResultKind.Ready?attempt:person.LastGood.FirstOrDefault(r=>r.Site==source);
            var status=report?.Data?.FirstOrDefault(f=>f.Name=="Статус")?.Value;
            var seen=report?.Data?.FirstOrDefault(f=>f.Name=="Последний заход")?.Value;
            bool stale=report==null || DateTimeOffset.Now-report.Checked>TimeSpan.FromMinutes(Math.Max(10,_prefs.WatchMinutes*2));
            var row=Grid("* a");
            row.Put(T(source.Name()+(stale?"  ·  данные устарели":""),13,SourceColor(source),true));
            row.Put(Btn(T(source==Source.DiscordApi?"Настроить":attempt?.NeedsLogin==true?"Войти":"Открыть",12.5,Peach),()=>{
                if(source==Source.DiscordApi)BotSettings();else SourceFor(source).ShowSite(person.Id,()=>CheckPeople(person.Id));
            },29),1);
            p.Children.Add(LineH().M(t:12,b:6));p.Children.Add(row);
            p.Children.Add(Para("Статус  ·  "+(status??"Нет данных"),14,Text).M(t:3));
            p.Children.Add(Para("Последнее появление  ·  "+(seen??"Нет данных"),13.5,Muted).M(t:3));
            if(attempt!=null && attempt.Kind!=ResultKind.Ready)p.Children.Add(Para("Последняя попытка  ·  "+attempt.Status,12.5,Peach).M(t:4));
            if(report!=null)p.Children.Add(T("Данные источника от "+report.Checked.ToLocalTime().ToString("dd.MM.yyyy HH:mm"),12,Soft).M(t:5));
        }
        p.Children.Add(T(person.Checked is {} when?"Попытка проверки  ·  "+when.ToLocalTime().ToString("dd.MM.yyyy HH:mm"):"Ещё не проверяли",12,Soft).M(t:12));
        return Box(B(0x1F2026),12,p,Line,16).M(t:5,b:10);
    }
    private void EditPerson(string id)
    {
        var person=_store.GetPerson(id);
        var note=Entry("Личная заметка",14,12000);note.AcceptsReturn=true;note.Height=120;note.TextWrapping=TextWrapping.Wrap;note.VerticalScrollBarVisibility=ScrollBarVisibility.Auto;note.Text=person.Note;
        var tags=Entry("Метки через запятую",14,400);tags.Text=string.Join(", ",person.Tags);
        Prompt("Заметка и метки",V(T(id,13,Soft).M(b:10),Box(Side,8,note,Edge,12),
            T("Метки через запятую",13,Muted).M(t:14,b:5),Field(tags,"Например, Dota, знакомые")),()=>{
                person.Note=note.Text.Trim();person.Tags=tags.Text.Split(',',StringSplitOptions.RemoveEmptyEntries|StringSplitOptions.TrimEntries)
                    .Select(t=>t[..Math.Min(t.Length,32)]).Distinct(StringComparer.OrdinalIgnoreCase).Take(20).ToList();
                _store.Save(person);CloseDialog();RenderWatch();
            },"Сохранить",focus:note,width:510);
    }
    private void AddPerson()
    {
        var input=Entry("Discord ID",15,100);var error=Para("",13,Red);
        Prompt("Добавить в наблюдение",V(Para("Вставьте числовой ID выбранного человека.",14).M(b:12),Field(input,"Discord ID"),error),()=>{
            if(!Query.TryParse(input.Text,out var q,out var err)||!q.IsNumber){error.Text=err.Length>0?err:"Для наблюдения нужен числовой ID.";return;}
            var p=_store.GetPerson(q.Value);p.Watching=true;_store.Save(p);CloseDialog();RenderWatch();CheckPeople(p.Id);
        },"Добавить",focus:input);
    }
    private async void CheckPeople(string? only=null)
    {
        if(_watchBusy || _closed)return;
        var people=_store.People().Where(p=>p.Watching && !p.Paused && (only==null || p.Id==only)).ToList();
        if(people.Count==0)return;
        _watchBusy=true;
        using var cts=new CancellationTokenSource();_watchCancel=cts;
        if(_watchView)RenderWatch();
        try
        {
            await MonitorCoordinator.Run(people,ProfileSourceFor,_store.GetPerson,(person,changes)=>{
                if(_closed)return;
                _store.SaveObservation(person,changes);RefreshEventCount();
                if(changes.Count>0)ShowChangeNotification(person,changes);
                if(_watchView)RenderWatch();
            },cts.Token,id=>{_checkingId=id;if(_watchView)RenderWatch();},Site.All.Where(_prefs.IsSelected));
        }
        catch(OperationCanceledException){}
        catch(Exception){if(!_closed)Notify("Проверка не завершена. Повторите позже.",true);}
        finally
        {
            _watchBusy=false;_watchCancel=null;_checkingId="";
            if(!_closed && _watchView)RenderWatch();
        }
    }
    private void ObservationHistory(Person p)
    {
        var body=V(Para("Снимки источников и сохранённые события.",13.5).M(b:10));
        foreach(var change in p.Changes.Take(40))
        {
            var row=Grid("* a");
            row.Put(Para(change.Time.ToLocalTime().ToString("dd.MM HH:mm")+"  ·  "+change.Site.Name()+"  ·  "+change.Field,13,Muted));
            row.Put(Btn(T("До и после",12.5,Peach),()=>{CloseDialog();ChangeDetails(change,p.Id);},29),1);
            body.Children.Add(row.M(t:6));
        }
        if(p.Timeline.Count==0 && p.Changes.Count==0)body.Children.Add(Para("История появится после успешных проверок."));
        foreach(var e in p.Timeline.Take(60))
            body.Children.Add(Para(e.Time.ToLocalTime().ToString("dd.MM.yyyy HH:mm")+" · "+e.Site.Name()+"\n"+
                (e.Status??"Статус неизвестен")+" · последнее появление "+(e.LastSeen??"не указано"),13,Soft).M(t:10));
        Prompt("История наблюдений",body,null,cancel:null,width:550);
    }
}
