using System.Windows;
using System.Windows.Controls;
using System.Windows.Input;
using System.Windows.Media;
using static DiscordViewer.Ui;

namespace DiscordViewer;

internal sealed partial class ViewerWindow
{
    private Mascot? _art;
    private ScrollViewer? _intro;
    private TextBlock? _heading;
    private void ConstructRoom()
    {
        var header=_room.Put(Grid("a * a a a a","* 1"));
        MakeHandle(header);
        header.Put(LineH(),0,1,6);
        _toggleBar=header.Put(IconBtn(Glyph.Channels,"Показать чаты",ToggleSidebar,33,19).M(14,0,-13));
        header.Put(_title.M(26,0,10),1);
        _title.MouseLeftButtonDown+=(_,e)=>{if(e.ClickCount==2 && _current!=null && !_watchView && !_eventsView){e.Handled=true;Rename(_current);}};
        _save=header.Put(IconBtn(Glyph.Save,"Сохранить чат в .txt   Ctrl+S",()=>SaveChat(_current!),34,18),2);
        _menu=header.Put(IconBtn(Glyph.Dots,"Меню чата",()=>{if(_current!=null)ChatMenu(_menu,_current);},34,19).M(2,0,12),3);
        header.Put(new Border { Background=Line,Height=20,Width=1 },4);
        var keys=WindowKeys();keys.VerticalAlignment=VerticalAlignment.Center;
        header.Put(keys.M(6,0,6),5);
        _room.Put(_body,0,1);
        _room.Put(_composeHost,0,2);
        _feed.MaxWidth=780;_feed.Margin=new(32,0,32,12);_feed.VerticalAlignment=VerticalAlignment.Top;
        _messages.Content=_feed;
        _composer=BuildComposer();
    }
    private Border BuildComposer()
    {
        _error.Visibility=Visibility.Collapsed;
        var stack=V();
        _packetBar.Visibility=Visibility.Collapsed;
        stack.Children.Add(_packetBar.M(3,0,3,7));
        stack.Children.Add(_error.M(3,0,3,8));
        var inputArea=Grid("* a","a a");
        var field=Box(Well,16,inputArea,Edge);
        field.Padding=new(16,10,11,11);
        _input.VerticalContentAlignment=VerticalAlignment.Center;
        _input.Height=37;
        inputArea.Put(WithHint(_input,"Discord ID или @имя пользователя").M(2,0,4,0));
        _input.AcceptsReturn=true;_input.Height=52;_input.TextWrapping=TextWrapping.Wrap;
        _input.VerticalScrollBarVisibility=ScrollBarVisibility.Auto;
        inputArea.Put(IconBtn(Glyph.Clipboard,"Вставить из буфера обмена",Paste,32,18,Soft),1);
        _input.PreviewKeyDown+=(_,e)=>{if(e.Key==Key.Enter && !Keyboard.Modifiers.HasFlag(ModifierKeys.Shift)){e.Handled=true;Submit();}};
        _input.TextChanged+=(_,_)=>_error.Visibility=Visibility.Collapsed;
        _input.GotKeyboardFocus+=(_,_)=>field.BorderBrush=B(0x5C5960);
        _input.LostKeyboardFocus+=(_,_)=>field.BorderBrush=Edge;
        var sources=new WrapPanel{VerticalAlignment=VerticalAlignment.Center};
        foreach(var s in Site.All)
        {
            var b=Btn("",()=>ToggleSource(s),31,Blank,Hover,7,8).M(0,0,6);
            _toggles[s]=b;
            sources.Children.Add(b);
        }
        sources.Children.Add(IconBtn(Glyph.Layer,"Управление источниками",()=>Settings(true),29,16,Soft));
        inputArea.Put(sources.Left().M(-6,10),0,1);
        var send=Btn(Graphic.Icon(Glyph.Send,Dark,21,2.4),Submit,37,Coral,Peach,11,0).Tip("Отправить запрос   Enter");
        send.Width=37;
        inputArea.Put(send.Right().M(0,9),1,1);
        inputArea.PreviewMouseDown+=(_,e)=>{if(e.OriginalSource==inputArea)_input.Focus();};
        field.MouseLeftButtonDown+=(_,e)=>{if(e.OriginalSource==field)_input.Focus();};
        stack.Children.Add(field);
        UpdateToggles();
        var group=Box(Blank,0,stack).M(28,9,28,23);
        group.MaxWidth=758;
        return group;
    }
    private void ShowIntro()
    {
        _art=new Mascot();
        _heading=T("Кого ищем?",30,Text,true).Center();
        var stack=V(_art.Center(),_heading.M(t:13),T("Отправьте ID или имя из профиля Discord.",15,Muted).Center().M(t:7));
        _composer.Margin=new Thickness(25,27,25,11);
        stack.Children.Add(_composer);
        var help=Btn(H(Graphic.Icon(Glyph.Help,Soft,16),T("Где найти ID?",13,Muted).M(6)),Help,32,Blank,Well,8,10)
            .Center().Name("Где найти ID?");
        stack.Children.Add(help);
        stack.MaxWidth=680;
        stack.Margin=new(0,10,0,41);
        _intro=new FlowScroll{Content=stack,VerticalContentAlignment=VerticalAlignment.Center};
        _body.Put(_intro);
        ResizeIntro();
    }
    private void ResizeIntro()
    {
        if(_art==null || _heading==null)return;
        var compact=ActualHeight<610;
        var width=compact?189:270;
        _art.Width=width;_art.Height=width*58/108.0;
        _heading.FontSize=compact?25:30;
        if(_intro?.Content is StackPanel p)p.Margin=new(0,8,0,compact?14:49);
        if(Empty && !_archive)_composer.Margin=new(25,compact?15:27,25,11);
    }
    private void ToggleSource(Source site)
    {
        if(_prefs.IsSelected(site) && Site.All.Count(_prefs.IsSelected)==1)
        {Notify("Оставьте хотя бы один источник",true);return;}
        if(site==Source.Sensor)_prefs.Sensor=!_prefs.Sensor;
        else if(site==Source.DiscordApi)_prefs.DiscordApi=!_prefs.DiscordApi;
        else _prefs.Tracker=!_prefs.Tracker;
        _store.Save(_prefs);
        UpdateToggles();
        FocusQuery();
    }
    private void UpdateToggles()
    {
        foreach(var (site,button) in _toggles)
        {
            bool yes=_prefs.IsSelected(site);
            var col=SourceColor(site);
            var icon=Graphic.Icon(SourceIcon(site),yes?col:Soft,16,1.9);
            var caption=T(site.Name(),12.75,yes?Text:Soft,true).M(6);
            var body=H(icon,caption);
            if(yes) body.Children.Add(Graphic.Icon(Glyph.Check,col,13,2.2).M(6));
            button.Body(body.Center());
            button.Colors(yes?B(0x2F3038):Blank,B(0x393A43));
            button.Tip((yes?"Исключить из поиска  ·  ":"Искать в  ·  ")+site.Name());
        }
    }
    private void Error(string error)
    {
        _error.Text=error;
        _error.Visibility=Visibility.Visible;Enter(_error,4);
        _input.Focus();_input.SelectAll();
    }
    private void AppendRow(Lookup entry,bool animate)
    {
        _composer.Margin=new(28,10,28,23);
        var group=V();
        if(_feed.Children.Count>0)group.Children.Add(LineH().M(t:15,b:4));
        string time=entry.Time.ToLocalTime().ToString(entry.Time.LocalDateTime.Date==DateTime.Today?"HH:mm":"d MMM  HH:mm",Transcript.Ru);
        var bubble=Btn(T(entry.Query.Label,15,Text,true),()=>Copy(entry.Query.Label),40,B(0x363139),B(0x473B41),13,15).Tip("Копировать запрос");
        group.Children.Add(H(T(time,12,Soft).M(r:11),bubble).Right().M(t:23,b:18));
        var answer=Box(Blank,0,Answer(entry));
        group.Children.Add(answer);
        _rows[entry.Key]=answer;
        _feed.Children.Add(group);
        if(animate)Enter(group,12,240);
    }
    private UIElement Answer(Lookup entry)
    {
        var main=Grid("40 *","33 a");
        main.Put(Graphic.Face(32).Left());
        var top=main.Put(Grid("a * a a a"),1);
        top.Put(T("DiscordViewer",15,Text,true));
        if(entry.Busy)
        {
            var ring=Graphic.Icon(Glyph.Rotate,Soft,15);
            Spin(ring);top.Put(ring.Left().M(11),1);
        }
        top.Put(IconBtn(Glyph.Copy,"Копировать ответ",()=>Copy(Transcript.Answer(entry)),29,16,Soft),2);
        top.Put(IconBtn(Glyph.Save,"Сохранить ответ в .txt",()=>SaveText(entry.Query.Label,Transcript.Answer(entry)),29,16,Soft),3);
        var repeat=entry.Busy
            ?IconBtn(Glyph.Stop,"Остановить поиск",()=>{if(_active.TryGetValue(entry.Key,out var work))work.Cancel.Cancel();},29,15,Red)
            :IconBtn(Glyph.Rotate,"Повторить запрос",()=>Send(entry.Query),29,16,Soft);
        if(!_archive)top.Put(repeat,4);
        var content=main.Put(V(),1,1);
        content.Children.Add(ProfileTools(entry));
        if(entry.Conflict)
        {
            content.Children.Add(Para("У этого имени разные ID. Проверьте, какой профиль вам нужен.",14,Peach).M(t:6,b:8));
        }
        else if(entry.KnownId is { } id)
        {
            if(entry.Query.Id==null)
            {
                var number=Btn(H(T("ID из поиска",13,Muted),T(id,14.5,Text,true).M(10),Graphic.Icon(Glyph.Copy,Soft,15).M(8)),
                    ()=>Copy(id),29,Blank,Hover,6,5).Left().M(-5,5);
                number.Tip("Копировать ID");
                content.Children.Add(number);
            }
            var date=H(Graphic.Icon(Glyph.Clock,Soft,16),T("Дата по ID",13.5,Muted).M(7),T(Transcript.LocalDate(id),14,Text,true).M(10));
            date.Tip("Дата создания идентификатора в вашем часовом поясе. Сам ID не подтверждает, что профиль существует.");
            content.Children.Add(date.M(t:6,b:10));
        }
        var sites=V();
        int i=0;
        foreach(var report in entry.Results)
        {
            if(i++>0)sites.Children.Add(LineH().M(15,0,15));
            sites.Children.Add(SourceRow(entry,report));
        }
        content.Children.Add(Box(B(0x1F2026),12,sites,Line).M(t:6,b:12));
        if(entry.Results.All(r=>r.Kind==ResultKind.Login))
            content.Children.Add(Para("Для подробностей войдите на каждом сайте через Discord.",13,Soft).M(b:6));
        return main;
    }

    private FrameworkElement SourceRow(Lookup entry,Report r)
    {
        var site=r.Site;
        var container=V().M(14,11,10,11);
        var row=Grid("a * a a");
        row.Put(Graphic.Icon(SourceIcon(site),SourceColor(site),19).M(r:9));
        var text=V(T(site.Name(),14,Text,true));
        string status=r.HasFields ? (r.Kind==ResultKind.Manual?"Вставлено вручную":"Обновлено в "+r.Checked.ToLocalTime().ToString("HH:mm")) : r.Status;
        var info=T(status,12.5,r.HasFields?Mint:r.Kind==ResultKind.Mismatch?Red:Soft).M(t:2);
        if(r.InProgress)Pulse(info);
        if(r.Details!=null) info.Tip(r.Details);
        text.Children.Add(info);
        row.Put(text,1);
        var id=r.Id??entry.Query.Id;
        void Open(bool stay=false)
        {
            if(site==Source.DiscordApi){BotSettings();return;}
            var retry=!_archive && !r.HasFields && !entry.Busy;
            SourceFor(site).ShowSite(id,retry?()=>{_=StartQuery(entry,[site]);}:null,stay);
        }
        if(!r.InProgress)
        {
            string label=site==Source.DiscordApi?"Настроить":r.Kind switch{ResultKind.Login=>"Войти",ResultKind.Challenge=>"Проверить",ResultKind.BrowserMissing=>"WebView2",_=>"Открыть"};
            var action=Btn(H(T(label,13,r.NeedsLogin?Peach:Muted,true),Graphic.Icon(Glyph.Go,r.NeedsLogin?Peach:Muted,13).M(4)),
                ()=>{if(r.Kind==ResultKind.BrowserMissing)OpenLink("https://developer.microsoft.com/microsoft-edge/webview2/");else Open(r.Kind is ResultKind.Challenge or ResultKind.Ambiguous or ResultKind.Changed && id==null);},
                32,Blank,Hover,7,8).Name(label+" • "+site.Name());
            row.Put(action.M(6),2);
            SoftButton more=null!;
            more=IconBtn(Glyph.Dots,"Действия с источником",()=>
            {
                var list=new List<(Glyph,string,Action,bool)> {
                    (Glyph.External,"Открыть в браузере",()=>OpenLink(site.Profile(id)),false),
                    (Glyph.Copy,id==null?"Копировать имя":"Копировать ID",()=>Copy(id??entry.Query.Value),false)
                };
                if(!_archive && !entry.Busy)
                {
                    list.Add((Glyph.Rotate,"Обновить ответ",()=>{_=StartQuery(entry,[site]);},false));
                    if(site!=Source.DiscordApi)list.Add((Glyph.Clipboard,"Вставить профиль",()=>PasteProfile(entry,r),false));
                }
                MenuAt(more,list);
            },28,16,Soft);
            row.Put(more,3);
        }
        container.Children.Add(row);
        if(entry.Conflict && r.Id is { } resolved)
        {
            var selection=H(Btn(H(T(resolved,14.5,Text,true),Graphic.Icon(Glyph.Copy,Soft,14).M(7)),
              ()=>Copy(resolved),29,Blank,Hover,6,6).Tip("Копировать ID"));
            if(!_archive)selection.Children.Add(Btn(T("Искать по ID",12.5,Peach,true),()=>Send(new(resolved,true)),29).M(6));
            container.Children.Add(selection.M(22,4));
        }
        if(r.HasFields)
        {
            var grid=Grid("166 *",string.Join(' ',Enumerable.Repeat("a",r.Data!.Count)));
            int n=0;
            foreach(var field in r.Data)
            {
                grid.Put(T(field.Name,13.5,Muted).M(0,4,8,4),0,n);
                grid.Put(Btn(T(field.Availability==FieldAvailability.Removed?"Удалено":field.Name is "Аватар" or "Баннер"?"Посмотреть изображение":
                    field.Name=="Знакомые"?"Посмотреть список":field.Value,14,Text,true,true).Left(),()=>{
                        if(field.Name is "Аватар" or "Баннер")CurrentImage(r,field);
                        else if(field.Name=="Знакомые")RelatedPeople(r);
                        else Copy(field.Value);
                    },0,Blank,Hover,5,4)
                    .Tip("Копировать поле").M(b:1),1,n);
                n++;
            }
            container.Children.Add(grid.M(28,7,10,1));
            if(site==Source.DiscordApi && r.Id!=null)
                container.Children.Add(Btn(T("Собственная история",12.5,Peach),()=>ShowPersonCard(r.Id),29).Left().M(22,5));
            else if(r.History.Count>0 || r.Sections.Count>0)
                container.Children.Add(Btn(T("История и доступные вкладки",12.5,Peach),()=>SourceHistory(r),29).Left().M(22,5));
        }
        else if(r.Details is { } details && r.Kind!=ResultKind.Login)
            container.Children.Add(Para(details,13,Muted).M(28,7,10,2));
        return container;
    }
}
