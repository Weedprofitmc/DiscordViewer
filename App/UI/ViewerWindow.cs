using Microsoft.Win32;
using System.IO;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Controls.Primitives;
using System.Windows.Input;
using System.Windows.Media;
using System.Windows.Threading;
using static DiscordViewer.Ui;

namespace DiscordViewer;

internal sealed partial class ViewerWindow : DesktopWindow
{
    private readonly string _folder;
    private readonly History _store;
    private readonly Preferences _prefs;
    private readonly List<Chat> _chats;
    private readonly DiscordLink _link=new();
    private readonly Dictionary<Source,SourceWindow> _sources=[];
    private readonly Dictionary<Guid,Run> _active=[];
    private readonly Dictionary<Guid,string> _drafts=[];
    private readonly Grid _layer=Grid();
    private readonly Grid _layout=Grid("258 *");
    private readonly Grid _room=Grid("*","65 * a");
    private readonly Grid _body=Grid();
    private readonly Grid _sidebar=Grid("*","65 a a a * a");
    private readonly StackPanel _chatItems=V();
    private readonly FlowScroll _chatScroll=new();
    private readonly FlowScroll _messages=new();
    private readonly StackPanel _feed=V();
    private readonly List<Lookup> _loaded=[];
    private readonly Dictionary<Guid,Border> _rows=[];
    private readonly Border _composeHost=Box(Blank);
    private readonly Border _overlay=Box(new SolidColorBrush(Color.FromArgb(146,5,6,9)));
    private readonly Border _shade=Box(new SolidColorBrush(Color.FromArgb(135,8,9,10)));
    private readonly Border _toast=Box(Hover,9,stroke:Edge);
    private readonly DispatcherTimer _toastTimer=new(){Interval=TimeSpan.FromMilliseconds(2900)};
    private readonly TextBox _input=Entry("Discord ID или имя пользователя",16,16000);
    private readonly TextBox _filter=Entry("Поиск по чатам",13.5,90);
    private readonly TextBlock _error=T("",13,Red,false,true);
    private readonly TextBlock _title=T("Новый чат",16.5,Text,true);
    private readonly Dictionary<Source,SoftButton> _toggles=[];
    private Border _composer=null!,_filterBox=null!,_status=null!;
    private SoftButton _save=null!,_menu=null!,_toggleBar=null!,_chatsTab=null!,_archiveTab=null!,_search=null!;
    private Chat? _current;
    private bool _archive,_narrow,_drawer,_folded,_closed;
    private int _limit=100;
    private string _resultTerm="";
    private Action? _accept,_dismiss;
    private Popup? _popup;
    private IInputElement? _previousFocus;
    private readonly bool _preview;
    private bool Empty => _current==null || _current.Count==0;
    private sealed record Run(Lookup Entry,CancellationTokenSource Cancel);
    internal ViewerWindow(string folder,bool preview=false) : base("DiscordViewer",1160,780)
    {
        _preview=preview;
        _folder=folder;
        _store=new(folder);
        _prefs=_store.LoadPreferences();
        _store.PersonSaved+=person=>_bot?.WatchPerson(person.Id,person.Watching && !person.Paused);
        _chats=_store.ListChats();
        Animations=_prefs.Motion;
        _current=_chats.Find(x=>x.Key==_prefs.LastChat && !x.Archived) ?? _chats.FirstOrDefault(c=>!c.Archived);
        Surface.Child=_layer;
        _layer.Put(_layout);
        _layout.Put(_room,1);
        _layout.Put(_shade,0,0,2);
        _layout.Put(_sidebar);
        _shade.Visibility=Visibility.Collapsed;
        _shade.MouseDown+=(_,e)=>{e.Handled=true;_drawer=false;Reflow();};
        _sidebar.Background=Side;
        _room.Background=Main;
        _layer.Put(_overlay); _overlay.Visibility=Visibility.Collapsed;
        _overlay.MouseLeftButtonDown+=(_,e)=>{if(e.OriginalSource==_overlay)CloseDialog();};
        _layer.Put(_toast);
        _toast.Visibility=Visibility.Collapsed;
        _toast.IsHitTestVisible=false;
        _toast.VerticalAlignment=VerticalAlignment.Top;
        _toast.HorizontalAlignment=HorizontalAlignment.Center;_toast.Padding=new(15,9,15,10);_toast.Margin=new(0,72,0,0);
        _toastTimer.Tick+=(_,_)=>{_toastTimer.Stop();_toast.Visibility=Visibility.Collapsed;};
        ConstructBar();
        ConstructRoom();
        InitializeConversationTools();
        StartWatchTimer();
        ShowSelection();
        SizeChanged+=(_,_)=>Reflow();
        Loaded+=(_,_)=>{
            Reflow();
            if(!_preview)
            {
                _link.Changed+=UpdateStatus;
                _link.Start(_prefs.ClientId);
                _=AutoConnectBot();
            }
            FocusQuery();
        };
        PreviewKeyDown+=OnShortcut;
        Deactivated+=(_,_)=>ClosePopup();
        Closing+=(_,_)=>StopAll();
        ContentRendered+=(_,_)=>{if(!_preview)PlayStartup();};
    }

    private SourceWindow SourceFor(Source site)
    {
        if(site==Source.DiscordApi)throw new ArgumentException("Discord API не использует окно сайта.");
        if(!_sources.TryGetValue(site,out var window))
            _sources[site]=window=new SourceWindow(this,site,Path.Combine(_folder,"Sites"));
        return window;
    }

    private void Reflow()
    {
        if(!IsLoaded)return;
        var small=ActualWidth<930;
        if(small!=_narrow){_drawer=false; _narrow=small;}
        var show=small?_drawer:!_folded;
        _layout.ColumnDefinitions[0].Width=new GridLength(!small && show?258:0);
        _sidebar.Visibility=show?Visibility.Visible:Visibility.Collapsed;
        System.Windows.Controls.Grid.SetColumn(_sidebar,small?1:0);
        _sidebar.Width=258;
        _sidebar.HorizontalAlignment=HorizontalAlignment.Left;
        _shade.Visibility=small && show ? Visibility.Visible:Visibility.Collapsed;
        _toggleBar.Visibility=small || !show ? Visibility.Visible:Visibility.Collapsed;
        _room.Margin=show&&!small?new Thickness(1,0,0,0):new Thickness(0);
        _layout.Background=Line;
        if(Empty && !_archive) ResizeIntro();
    }
    private void ToggleSidebar()
    {
        if(_narrow)_drawer=!_drawer;
        else _folded=!_folded;
        Reflow();
        if(_sidebar.IsVisible)Enter(_sidebar,3,140);
    }
    private void FocusQuery()
    {
        if (!_archive && !_eventsView && !_watchView && _overlay.Visibility!=Visibility.Visible && !_drawer)
            Dispatcher.InvokeAsync(()=>{if(_input.IsVisible && _overlay.Visibility!=Visibility.Visible)_input.Focus();},DispatcherPriority.Input);
    }
    private void OnShortcut(object sender,KeyEventArgs e)
    {
        bool ctrl=Keyboard.Modifiers.HasFlag(ModifierKeys.Control);
        if(_overlay.Visibility==Visibility.Visible)
        {
            if(e.Key==Key.Escape){e.Handled=true;CloseDialog();}
            if(e.Key==Key.Enter && Keyboard.FocusedElement is not Button && Keyboard.FocusedElement is not TextBox{AcceptsReturn:true})
            {e.Handled=true;_accept?.Invoke();}
            return;
        }
        if(e.Key==Key.Escape)
        {
            if(_popup!=null)ClosePopup();
            else if(_filterBox.IsVisible)ToggleFilter(false);
            else if(_drawer)ToggleSidebar();
            else if(_input.Text.Length>0)_input.Clear();
            else return;
        }
        else if(ctrl && e.Key==Key.N) NewChat();
        else if(ctrl && e.Key==Key.K)ToggleFilter(true);
        else if(ctrl && e.Key==Key.F && _current!=null && !_watchView && !_eventsView)FindInChat();
        else if(ctrl && e.Key==Key.S && !Empty && !_watchView && !_eventsView)SaveChat(_current!);
        else if(ctrl && e.Key==Key.L) {FocusQuery();_input.SelectAll();}
        else if(e.Key==Key.F2 && _current!=null && !_watchView && !_eventsView) Rename(_current);
        else if(ctrl && e.Key==Key.OemComma)Settings();
        else if(e.Key==Key.F1)Help();
        else return;
        e.Handled=true;
    }
    private void Notify(string message,bool issue=false)
    {
        _toastTimer.Stop();
        _toast.Child=H(Graphic.Icon(issue?Glyph.Alert:Glyph.Check,issue?Coral:Mint,16).M(r:9),T(message,13,Text,true));
        _toast.Visibility=Visibility.Visible;
        Enter(_toast,-6);
        _toastTimer.Start();
    }

    private void Select(Chat? chat,bool hideDrawer=true)
    {
        _watchView=false;
        _eventsView=false;
        _resultTerm=_filter.Text.Trim();
        ClosePopup();
        FlushDraft();
        if (_current!=null) _drafts[_current.Key]=_input.Text;
        _current=chat;
        _input.Text=chat?.Draft??"";
        _input.CaretIndex=_input.Text.Length;
        if(chat!=null)
        {
            _archive=chat.Archived;
            if(!chat.Archived) {_prefs.LastChat=chat.Key;_store.Save(_prefs);}
        }
        if(hideDrawer)_drawer=false;
        Reflow();
        ShowSelection();
        Enter(_body,5,150);FocusQuery();
    }

    private void NewChat()
    {
        _filter.Text="";
        _archive=false;
        var chat=new Chat();
        _store.Create(chat);
        _chats.Insert(0,chat);
        Select(chat);
        _chatScroll.Jump(0);
    }
    private void ToggleArchive(Chat chat)
    {
        bool old=chat.Archived;
        chat.Archived=!old;
        try {_store.Save(chat);} catch {chat.Archived=old;throw;}
        if(!chat.Archived)
        {
            _filter.Clear();
            Select(chat);
        }
        else if(_current==chat)
        {
            _archive=false;
            Select(_chats.FirstOrDefault(x=>!x.Archived));
        }
        else RefreshList();
        Notify(chat.Archived?"Чат перемещён в архив":"Чат восстановлен");
    }
    private void RemoveChat(Chat chat)
    {
        _store.Delete(chat.Key);
        foreach(var work in _active.Values.Where(a=>a.Entry.ChatKey==chat.Key).ToList())work.Cancel.Cancel();
        _chats.Remove(chat);
        if(_current==chat)Select(_chats.FirstOrDefault(x=>x.Archived==_archive));
        else RefreshList();
        _drafts.Remove(chat.Key);
        Notify("Чат удалён");
    }

    private void ShowSelection()
    {
        if(_eventsView){ShowEvents();return;}
        if(_watchView){RenderWatch();return;}
        RefreshList();
        _title.Text=_current?.Name??(_archive?"Архив":"Новый чат");
        _title.ToolTip=_title.Text;
        _error.Visibility=Visibility.Collapsed;
        _save.Visibility=Empty?Visibility.Collapsed:Visibility.Visible;
        _menu.Visibility=_current!=null?Visibility.Visible:Visibility.Collapsed;
        _body.Children.Clear();_composeHost.Child=null; _loaded.Clear(); _rows.Clear(); _feed.Children.Clear();
        if(_composer.Parent is Panel old) old.Children.Remove(_composer);
        else if(_composer.Parent is Border holder)holder.Child=null;
        if(Empty && !_archive) {ShowIntro();return;}
        if(_archive && _current==null)
        {
            var empty=V(Graphic.Icon(Glyph.Archive,Soft,35).Center(),T("В архиве пусто",22,Text,true).Center().M(t:15),
              T("Сюда можно перенести чат через его меню.",14,Muted).Center().M(t:8),
              LabelBtn("К чатам",()=>ChangeTab(false)).Center().M(t:21));
            _body.Put(empty.Center());return;
        }
        if(_archive)
        {
            var b=Grid("* a");
            b.Put(T("Этот чат в архиве",14,Muted,true));
            b.Put(LabelBtn("Восстановить",()=>ToggleArchive(_current!),Glyph.Unarchive),1);
            _composeHost.Child=Box(Well,11,b,Line,14).M(25,10,25,24);
        }
        else _composeHost.Child=_composer;
        _body.Put(_messages);
        if(!Empty)LoadPage();
        else _body.Put(T("Запросов пока нет",17,Soft).Center());
    }
    private void LoadPage()
    {
        if(_current==null)return;
        var original=_messages.ExtentHeight;var was=_loaded.Count;
        bool searching=_resultTerm.Length>0;
        var page=searching?_store.FindEntries(_resultTerm,_current.Key,1000).OrderBy(e=>e.Time).ToList():_store.Entries(_current.Key,24,was);
        for(int i=0;i<page.Count;i++)
        {
            var entry=page[i];
            if (_active.TryGetValue(entry.Key, out var run)) page[i]=run.Entry;
            else if(entry.Busy)
            {
                entry.Results=entry.Results.Select(r=>r.InProgress?r with {Kind=ResultKind.Cancelled}:r).ToList();
                _store.Update(entry);
            }
        }
        _loaded.InsertRange(0,page);
        _rows.Clear();_feed.Children.Clear();
        if(searching)
        {
            _matchIndex=-1;
            var hint=V(Para("Совпадений  ·  "+page.Count+"  ·  "+_resultTerm,13,Peach),
                H(Btn(T("Предыдущее",12.5,Muted),()=>NavigateMatch(-1),30),
                  Btn(T("Следующее",12.5,Peach),()=>NavigateMatch(1),30),
                  Btn(T("Показать весь чат",12.5,Muted),()=>{_resultTerm="";ShowSelection();},30)));
            _feed.Children.Add(hint.M(t:15));
        }
        else if(_current.Count>_loaded.Count)_feed.Children.Add(Btn(T("Показать предыдущие запросы",13,Muted),LoadPage).Center().M(t:8));
        foreach(var entry in _loaded)AppendRow(entry,false);
        Dispatcher.InvokeAsync(()=>{
            if(searching){_messages.ScrollToHome();NavigateMatch(1);}
            else if(was==0)_messages.ScrollToEnd();
            else _messages.Jump(Math.Max(0,_messages.ExtentHeight-original));
        },DispatcherPriority.Loaded);
    }

    private void Submit()
    {
        if(_archive)return;
        SubmitPacket();
    }

    private void Send(Query query)
    {
        if(_archive || _closed)return;
        if(_resultTerm.Length>0){_resultTerm="";ShowSelection();}
        if(_current==null)NewChat();
        _=SendToChat(query,_current!,default,true);
    }
    private async Task SendToChat(Query query,Chat chat,CancellationToken cancel,bool clearInput)
    {
        if(_closed || chat.Archived || !_chats.Any(c=>c.Key==chat.Key))return;
        if(_active.Values.Any(w=>w.Entry.ChatKey==chat.Key && w.Entry.Query==query))
        {Notify("Такой запрос уже выполняется");return;}
        var providers=Site.All.Where(s=>_prefs.IsSelected(s)).ToList();
        var entry=new Lookup{Query=query,ChatKey=chat.Key,Results=providers.Select(s=>new Report(s,ResultKind.Waiting)).ToList()};
        _store.Add(chat,entry);
        _chats.Remove(chat);_chats.Insert(0,chat);
        bool selected=_current?.Key==chat.Key && !_watchView && !_eventsView;
        if(selected && clearInput){_input.Clear();_drafts.Remove(chat.Key);_filter.Clear();chat.Draft="";_store.Save(chat);}
        if(selected && chat.Count==1)
        {
            _body.Children.Clear();
            if(_composer.Parent is Panel holder)holder.Children.Remove(_composer);
            else if(_composer.Parent is Border bd)bd.Child=null;
            _composeHost.Child=_composer;_body.Put(_messages);
            Enter(_composer,16,210);
        }
        if(selected)
        {
            _loaded.Add(entry);AppendRow(entry,true);
            _title.Text=chat.Name;_title.ToolTip=chat.Name;
            _save.Visibility=Visibility.Visible;ScrollDown();FocusQuery();
        }
        RefreshList();
        _chatScroll.Jump(0);
        await StartQuery(entry,providers,cancel);
    }
    private void ScrollDown()=>Dispatcher.InvokeAsync(()=>_messages.ScrollToEnd(),DispatcherPriority.Loaded);

    private async Task StartQuery(Lookup entry, IEnumerable<Source> providers,CancellationToken cancel=default)
    {
        if(_closed || _active.ContainsKey(entry.Key) || !_chats.Any(c=>c.Key==entry.ChatKey))return;
        var sites=providers.ToArray();
        using var cts=CancellationTokenSource.CreateLinkedTokenSource(cancel);
        _active[entry.Key]=new(entry,cts);
        var prior=entry.Results.ToDictionary(r=>r.Site);
        if(prior.Values.Any(r=>r.HasFields))entry.Time=DateTimeOffset.Now;
        foreach(var site in sites)entry.Update(new Report(site,ResultKind.Waiting));
        RefreshEntry(entry);
        try
        {
            async Task Fetch(Source site)
            {
                Report result;
                try
                {
                    var src=ProfileSourceFor(site);
                    result=await src.LookupAsync(entry.Query,cts.Token,()=>{
                        entry.Update(new Report(site,ResultKind.Loading));
                        RefreshEntry(entry);
                    });
                }
                catch(OperationCanceledException){result=new(site,ResultKind.Cancelled);}
                catch(Exception){result=new(site,ResultKind.Unavailable);}
                if(_closed || !_chats.Any(c=>c.Key==entry.ChatKey))return;
                if(cts.IsCancellationRequested)result=new(site,ResultKind.Cancelled);
                if(site==Source.DiscordApi)
                {
                    if(result.Kind==ResultKind.Ready && result.Id!=null)CommitApiReport(result);
                    else
                    {
                        var person=_store.GetPerson(entry.Query.Id??"");
                        if(Query.IsId(person.Id)){person.RecordPartial(result);_store.SaveObservation(person,[]);}
                    }
                }
                if(!result.HasFields && prior.TryGetValue(site,out var saved) && saved.HasFields)
                {
                    result=saved;
                    Notify("Новых данных нет. Оставлен предыдущий ответ.",true);
                }
                entry.Update(result);
                _store.Update(entry);
                RefreshEntry(entry);
            }
            await Task.WhenAll(sites.Select(Fetch));
        }
        finally
        {
            _active.Remove(entry.Key);
            if(!_closed)RefreshEntry(entry);
        }
    }
    private void RefreshEntry(Lookup entry)
    {
        if(_closed || _watchView || _eventsView || _current?.Key!=entry.ChatKey || !_rows.TryGetValue(entry.Key,out var row))return;
        bool atEnd=_messages.ScrollableHeight-_messages.VerticalOffset<42;
        row.Child=Answer(entry);
        if(atEnd)ScrollDown();
    }
    private void StopAll()
    {
        if(_closed)return;
        FlushDraft();_draftTimer.Stop();_packetCancel?.Cancel();
        _closed=true;
        _watchTimer.Stop();_watchCancel?.Cancel();
        _media?.Dispose();
        _bot?.Dispose();
        CloseChangeNotifications();
        _link.Dispose();_toastTimer.Stop();
        foreach(var r in _active.Values.ToArray())r.Cancel.Cancel();
        foreach(var win in _sources.Values)win.Dispose();
        _store.Dispose();
    }

    private void Copy(string text)
    {
        try {Clipboard.SetDataObject(text,true);Notify("Скопировано в буфер обмена");}
        catch {Notify("Буфер обмена занят. Повторите ещё раз.",true);}
    }
    private void Paste()
    {
        try
        {
            var s=Clipboard.GetText().Trim();
            if(!Batch.TryParse(s,out _,out var error)){Error(string.IsNullOrEmpty(s)?"Буфер обмена пуст.":error);return;}
            _input.Text=s;_input.CaretIndex=s.Length;_input.Focus();
        }
        catch {Error("Не удалось прочитать буфер обмена.");}
    }
    private string FullText(Chat c)
    {
        var entries=_store.Entries(c.Key);
        var notes=entries.Select(e=>e.KnownId).OfType<string>().Distinct().Select(id=>_store.GetPerson(id)).Where(p=>p.Note.Length>0);
        return Transcript.All(c,entries)+string.Concat(notes.Select(p=>"\n\nЛичная заметка  ·  "+p.Id+"\n"+p.Note));
    }
    private void SaveChat(Chat chat)=>SaveText(chat.Name,FullText(chat));
    private void SaveText(string name,string content)
    {
        string safe=new string(name.Select(c=>Path.GetInvalidFileNameChars().Contains(c)?'_':c).ToArray()).Trim(' ','.');
        var dlg=new SaveFileDialog {AddExtension=true,OverwritePrompt=true,DefaultExt=".txt",Filter="Текстовый документ (*.txt)|*.txt",
            Title="Сохранить текст",FileName="DiscordViewer — "+safe+".txt"};
        if(dlg.ShowDialog(this)!=true)return;
        try {Transcript.Save(dlg.FileName,content);Notify("Файл TXT сохранён");}
        catch(Exception ex) when(ex is IOException or UnauthorizedAccessException){Notify("Не удалось записать файл. Выберите другую папку.",true);}
    }
}
