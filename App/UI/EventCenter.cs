using System.Windows;
using System.Windows.Controls;
using System.Windows.Threading;
using static DiscordViewer.Ui;
namespace DiscordViewer;
internal sealed partial class ViewerWindow
{
    private bool _eventsView;
    private SoftButton? _eventNav;
    private string _eventQuery="",_eventType="Все события";
    private Source? _eventSource;
    private int _eventDays;
    private bool _unreadOnly;
    private int _eventLimit=150;
    private readonly List<NotificationEvent> _eventCache=[];
    private MediaCache? _media;
    private MediaCache Images=>_media??=new(System.IO.Path.Combine(_folder,"Media"));
    private void RefreshEventCount()
    {
        if(_eventNav==null || _closed)return;
        int count=_store.UnreadCount();
        _eventNav.Body(H(Graphic.Icon(Glyph.Layer,count>0?Coral:Soft,17),T(count>0?"Уведомления  ·  "+count:"Уведомления",13.5,Text,true).M(9)).Left());
    }
    private void ShowEvents()
    {
        FlushDraft();
        _watchView=false;_eventsView=true;_drawer=false;Reflow();
        _title.Text="Центр уведомлений";_save.Visibility=Visibility.Collapsed;_menu.Visibility=Visibility.Collapsed;
        _composeHost.Child=null;_body.Children.Clear();
        _eventCache.Clear();
        var page=Grid("*","a *").M(25,21,25,15);
        var controls=page.Put(V());
        var header=Grid("* a");
        header.Put(V(T("Изменения профилей",23,Text,true),T("История сохраняется после закрытия приложения.",13,Muted).M(t:5)));
        header.Put(LabelBtn("Прочитать всё",()=>{_store.ReadAllEvents();RefreshEventCount();ShowEvents();},Glyph.Check),1);
        controls.Children.Add(header);
        var query=Entry("Поиск по событиям",14,200);query.Text=_eventQuery;
        controls.Children.Add(Field(query,"Человек, ID или текст события").M(t:16,b:9));
        var filters=new WrapPanel();
        SoftButton source=null!,type=null!,period=null!;
        source=Btn(T(_eventSource?.Name()??"Все источники",12.5,Muted),()=>MenuAt(source,
            new List<(Glyph,string,Action,bool)>{
                (Glyph.Layer,"Все источники",()=>{_eventSource=null;ShowEvents();},false),
                (Glyph.Crosshair,"Discord Tracker",()=>{_eventSource=Source.Tracker;ShowEvents();},false),
                (Glyph.Signal,"Discord Sensor",()=>{_eventSource=Source.Sensor;ShowEvents();},false),
                (Glyph.Discord,"Discord API",()=>{_eventSource=Source.DiscordApi;ShowEvents();},false)
            }),31,Well,Hover);
        type=Btn(T(_eventType,12.5,Muted),()=>{
            var names=new[]{"Все события","Статус","Имя пользователя","Отображаемое имя","Аватар","Баннер","О себе","Тег","Знакомые"};
            MenuAt(type,names.Select(name=>(Glyph.Layer,name,(Action)(()=>{_eventType=name;ShowEvents();}),false)).ToList());
        },31,Well,Hover);
        period=Btn(T(_eventDays==0?"За всё время":"За "+_eventDays+" дн.",12.5,Muted),()=>MenuAt(period,
            new[]{0,1,7,30}.Select(days=>(Glyph.Clock,days==0?"За всё время":"За "+days+" дн.",(Action)(()=>{_eventDays=days;ShowEvents();}),false)).ToList()),31,Well,Hover);
        filters.Children.Add(source.M(r:6,b:6));filters.Children.Add(type.M(r:6,b:6));filters.Children.Add(period.M(r:6,b:6));
        filters.Children.Add(Btn(T(_unreadOnly?"Только непрочитанные":"Все записи",12.5,_unreadOnly?Peach:Muted),()=>{_unreadOnly=!_unreadOnly;ShowEvents();},31,Well,Hover).M(b:6));
        controls.Children.Add(filters);
        var content=V();content.VerticalAlignment=VerticalAlignment.Top;
        page.Put(new FlowScroll{Content=content},0,1);
        void Render()
        {
            content.Children.Clear();
            var items=_store.FilterEvents(e=>(!_unreadOnly || !e.Read) && (_eventDays==0 || e.Time>=DateTimeOffset.Now.AddDays(-_eventDays)) &&
                (_eventSource==null || e.Changes.Any(c=>c.Site==_eventSource)) &&
                (_eventType=="Все события" || e.Changes.Any(c=>c.Field==_eventType)) &&
                (e.PersonId+"\n"+e.PersonName+"\n"+string.Join("\n",e.Changes.Select(ChangeText))).Contains(_eventQuery,StringComparison.OrdinalIgnoreCase),_eventLimit+1);
            if(items.Count==0)content.Children.Add(Para("Событий пока нет или под фильтры ничего не подошло. Настройки уведомлений находятся у каждого человека в наблюдении.",15,Muted).M(t:25));
            foreach(var item in items.Take(_eventLimit))
            {
                var card=V();
                var top=Grid("* a");
                top.Put(H(Dot(item.Read?Soft:Coral,6).M(r:8),T(item.PersonName.Length>0?item.PersonName:item.PersonId,15,Text,true)));
                top.Put(Btn(T(item.Read?"Прочитано":"Отметить прочитанным",12,item.Read?Soft:Peach),()=>{
                    _store.ReadEvent(item);RefreshEventCount();Render();
                },29),1);
                card.Children.Add(top);
                card.Children.Add(T(item.Time.ToLocalTime().ToString("dd.MM.yyyy HH:mm")+"  ·  "+item.PersonId,12,Soft).M(t:3,b:8));
                foreach(var change in item.Changes.Where(c=>_eventType=="Все события" || c.Field==_eventType))
                {
                    var row=Grid("* a");
                    row.Put(Para(change.Site.Name()+"  ·  "+change.Field,13,Muted));
                    row.Put(Btn(T("До и после",12.5,Peach),()=>ChangeDetails(change,item.PersonId),29),1);
                    card.Children.Add(row);
                    card.Children.Add(Para(change.Field is "Аватар" or "Баннер"?"Изображение изменилось":
                        change.Field=="Знакомые"?RelationDelta(change):change.Before+"  →  "+change.After,13.5,Text).M(b:7));
                }
                card.Children.Add(H(Btn(T("Профиль",12.5,Peach),()=>{
                    _store.ReadEvent(item);RefreshEventCount();ShowPersonCard(item.PersonId);
                },29).M(r:8),Btn(T("Копировать",12.5,Muted),()=>Copy(item.PersonName+"\n"+item.PersonId+"\n"+string.Join("\n",item.Changes.Select(ChangeText))),29)));
                content.Children.Add(Box(B(0x1F2026),11,card,Line,16).M(t:9,b:3));
            }
            if(items.Count>_eventLimit)content.Children.Add(LabelBtn("Показать более ранние",()=>{_eventLimit+=150;ShowEvents();}).Center().M(t:12));
        }
        var delay=new DispatcherTimer{Interval=TimeSpan.FromMilliseconds(240)};
        delay.Tick+=(_,_)=>{delay.Stop();_eventQuery=query.Text.Trim();Render();};
        query.TextChanged+=(_,_)=>{delay.Stop();delay.Start();};
        query.Unloaded+=(_,_)=>delay.Stop();
        Render();_body.Put(page);RefreshEventCount();Enter(page,6);
    }
    private static string ChangeText(PersonChange c)=>c.Site.Name()+" · "+c.Field+"\n"+c.Before+" → "+c.After;
    private static string RelationDelta(PersonChange c)
    {
        var old=c.Before.Split('\n',StringSplitOptions.RemoveEmptyEntries).ToHashSet();
        var current=c.After.Split('\n',StringSplitOptions.RemoveEmptyEntries).ToHashSet();
        var added=current.Except(old).ToList();
        var removed=c.OldField?.Complete==true && c.NewField?.Complete==true?old.Except(current).ToList():[];
        string value="";
        if(added.Count>0)value+="Добавлены  ·  "+string.Join(", ",added);
        if(removed.Count>0)value+=(value.Length>0?"\n":"")+"Больше не отображаются  ·  "+string.Join(", ",removed);
        return value.Length>0?value:"Источник изменил доступный список. Полнота выдачи может быть ограничена.";
    }
    private async void FillImage(Image image,TextBlock hint,string value,CancellationToken token)
    {
        try
        {
            var bitmap=await Images.GetAsync(value,token);
            if(token.IsCancellationRequested || _closed)return;
            if(bitmap!=null){image.Source=bitmap;hint.Visibility=Visibility.Collapsed;}
            else hint.Text="Изображение недоступно";
        }catch(OperationCanceledException){}
    }
    private FrameworkElement ImagePreview(string label,string value,FieldAvailability availability,CancellationToken token,Action? enlarge=null)
    {
        var image=new Image{MaxHeight=215,Stretch=System.Windows.Media.Stretch.Uniform};
        var hint=Para(availability==FieldAvailability.Removed?"Изображение удалено":"Загрузка…",13,Soft).Center();
        var viewport=Grid();viewport.Height=220;viewport.Put(image);viewport.Put(hint);
        var group=V(T(label,13,Muted,true).M(b:9),Box(Side,9,viewport,Line,9));
        if(availability!=FieldAvailability.Removed && Uri.TryCreate(value,UriKind.Absolute,out var uri) && MediaIdentity.Allowed(uri))
        {
            group.Children.Add(Btn(T("Открыть оригинал",12.5,Peach),()=>OpenLink(value),30).Left().M(t:5));
            if(enlarge!=null)group.Children.Add(Btn(T("На весь экран",12.5,Text),enlarge,30).Left());
            FillImage(image,hint,value,token);
        }
        return group;
    }
    private void ChangeDetails(PersonChange change,string id)
    {
        if(change.Field is "Аватар" or "Баннер")
        {
            var token=new CancellationTokenSource();
            var media=new List<ProfileMedia>();
            if(change.OldField?.Availability!=FieldAvailability.Removed)media.Add(new(change.Site,change.Field,change.Before,change.OldField?.ObservedAt??change.Time));
            if(change.NewField?.Availability!=FieldAvailability.Removed)media.Add(new(change.Site,change.Field,change.After,change.NewField?.ObservedAt??change.Time));
            var pair=Grid("* *");pair.ColumnDefinitions[0].Width=new GridLength(1,GridUnitType.Star);
            pair.Put(ImagePreview("До",change.Before,change.OldField?.Availability??FieldAvailability.Available,token.Token,()=>OpenMedia(media,0)).M(r:7));
            pair.Put(ImagePreview("После",change.After,change.NewField?.Availability??FieldAvailability.Available,token.Token,()=>OpenMedia(media,Math.Max(0,media.Count-1))).M(l:7),1);
            Prompt(change.Field+" · "+id,V(Para(change.Site.Name()+" · "+change.Time.ToLocalTime().ToString("dd.MM.yyyy HH:mm"),12.5).M(b:14),pair),
                null,cancel:null,width:620);
            _dismiss=()=>{token.Cancel();token.Dispose();};
        }
        else if(change.Field=="Знакомые")Prompt("Изменения знакомых",V(Para(RelationDelta(change),14,Text),Para("Сведения по данным "+change.Site.Name()+". Они не подтверждают характер личных отношений.",12.5,Soft).M(t:15)),null,cancel:null,width:540);
        else
        {
            var body=V(T("До",13,Soft,true),ChangedText(change.Before,change.After,false).M(t:5,b:15),
                T("После",13,Soft,true),ChangedText(change.After,change.Before,true).M(t:5));
            Prompt(change.Field,body,null,cancel:null,width:550);
        }
    }
    private static TextBlock ChangedText(string value,string other,bool after)
    {
        int prefix=0,suffix=0;
        while(prefix<Math.Min(value.Length,other.Length) && value[prefix]==other[prefix])prefix++;
        while(suffix<Math.Min(value.Length,other.Length)-prefix && value[^(suffix+1)]==other[^(suffix+1)])suffix++;
        var text=Para("",14,after?Text:Muted);
        text.Inlines.Add(new System.Windows.Documents.Run(value[..prefix]));
        text.Inlines.Add(new System.Windows.Documents.Run(value.Substring(prefix,value.Length-prefix-suffix)){
            Background=after?B(0x35463D):B(0x493333),Foreground=after?Mint:Red});
        if(suffix>0)text.Inlines.Add(new System.Windows.Documents.Run(value[^suffix..]));
        return text;
    }
}
