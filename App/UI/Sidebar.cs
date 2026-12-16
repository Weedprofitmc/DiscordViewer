using System.Windows;
using System.Windows.Controls;
using System.Windows.Controls.Primitives;
using System.Windows.Input;
using System.Windows.Media;
using static DiscordViewer.Ui;

namespace DiscordViewer;

internal sealed partial class ViewerWindow
{
    private void ConstructBar()
    {
        var brand=_sidebar.Put(Grid("* a").M(19,0,13));
        MakeHandle(brand);
        brand.Put(H(Graphic.Face(34),T("DiscordViewer",17,Text,true).M(9)));
        brand.Put(IconBtn(Glyph.Channels,"Скрыть панель чатов",ToggleSidebar,31,18,Soft),1);
        var add=Grid("a * a");
        add.Put(Graphic.Icon(Glyph.Add,Text,19,2));
        add.Put(T("Новый чат",14,Text,true).M(9),1);
        add.Put(T("Ctrl N",12,Soft),2);
        var create=Btn(add,NewChat,43,Well,Selected,9,13).Name("Новый чат");
        _sidebar.Put(create.M(14,9,14,10),0,1);

        var tabs=_sidebar.Put(Grid("a a * a").M(13,2,13,6),0,2);
        _chatsTab=tabs.Put(Btn("",()=>ChangeTab(false),32,Blank,Well,7,9).Name("Чаты"));
        _archiveTab=tabs.Put(Btn("",()=>ChangeTab(true),32,Blank,Well,7,9).M(3),1);
        _search=tabs.Put(IconBtn(Glyph.Search,"Поиск по чатам   Ctrl+K",()=>ToggleFilter(!_filterBox.IsVisible),30,17,Soft),3);
        var searchGrid=Grid("a * a");
        searchGrid.Put(Graphic.Icon(Glyph.Search,Soft,16).M(10,0,8));
        searchGrid.Put(WithHint(_filter,"Название или запрос"),1);
        searchGrid.Put(IconBtn(Glyph.Close,"Закрыть поиск",()=>ToggleFilter(false),24,13).M(4,0,5),2);
        _filter.TextChanged+=(_,_)=>{_limit=100;RefreshList();_chatScroll.Jump(0);};
        _filter.KeyDown+=(_,e)=>{
            if(e.Key!=Key.Enter)return;
            var first=Filtered().FirstOrDefault();
            if(first!=null){Select(first);_filterBox.Visibility=Visibility.Collapsed;}
            e.Handled=true;
        };
        _filterBox=Box(Well,8,searchGrid,Edge).M(14,2,14,6);
        _filterBox.Height=36;_filterBox.Visibility=Visibility.Collapsed;
        var navigation=V();
        navigation.Children.Add(Btn(H(Graphic.Icon(Glyph.Signal,Coral,17),T("Наблюдение",13.5,Text,true).M(9)).Left(),ShowWatch,37,Blank,Well,8,12).M(14,0,14,4).Name("Наблюдение"));
        _eventNav=Btn("",ShowEvents,36,Blank,Well,8,12).M(14,0,14,4).Name("Центр уведомлений");
        navigation.Children.Add(_eventNav);RefreshEventCount();
        navigation.Children.Add(Btn(H(Graphic.Icon(Glyph.Save,Soft,17),T("Резервные копии",13,Muted).M(9)).Left(),BackupMenu,32,Blank,Well,8,12).M(14,0,14,6).Name("Резервные копии"));
        navigation.Children.Add(_filterBox);
        _sidebar.Put(navigation,0,3);
        _chatItems.VerticalAlignment=VerticalAlignment.Top;
        _chatItems.Margin=new Thickness(10,1,7,14);
        _chatScroll.Content=_chatItems;
        _sidebar.Put(_chatScroll,0,4);
        var foot=_sidebar.Put(Grid("* a","1 74").M(14,0,14),0,5);
        foot.Put(LineH(),0,0,2);
        _status=foot.Put(Box(Blank).M(5,0,4),0,1);
        _status.Cursor=Cursors.Hand;_status.MouseLeftButtonUp+=(_,_)=>Settings();
        _status.Tip("Настройки Discord");
        foot.Put(IconBtn(Glyph.Gear,"Настройки   Ctrl+,",()=>Settings(),33,20),1,1);
        UpdateStatus(new(false));
    }
    private void UpdateStatus(ClientState status)
    {
        var client=Grid("a *");
        var badge=Grid();
        badge.Width=35;badge.Height=35;
        badge.Put(Box(Well,12,Graphic.Icon(Glyph.Discord,Muted,23).Center()));
        var dot=Box(Side,8,Dot(status.Error!=null?Coral:status.Running?Mint:Soft,8),pad:2);
        dot.VerticalAlignment=VerticalAlignment.Bottom;badge.Put(dot.Right().M(r:-1,b:-1));
        client.Put(badge);
        client.Put(V(T(status.Title,13.5,Text,true),T(status.Description,12,Soft).M(t:1)).M(10),1);
        _status.Child=client;
    }
    private void ToggleFilter(bool on)
    {
        if(on)
        {
            _folded=false; _drawer=_narrow; Reflow();
            _filterBox.Visibility=Visibility.Visible;
            _filter.Focus();_filter.SelectAll();
            Enter(_filterBox,-3);
        }
        else
        {
            _filter.Clear();
            _filterBox.Visibility=Visibility.Collapsed;
            FocusQuery();
        }
    }
    private void ChangeTab(bool archive)
    {
        _archive=archive;_filter.Clear();_limit=100;
        var first=_chats.FirstOrDefault(c=>c.Archived==archive);
        Select(_current?.Archived==archive?_current:first,false);
        _chatScroll.Jump(0);
    }
    private IEnumerable<Chat> Filtered()
    {
        string key=_filter.Text.Trim();
        var found=key.Length==0?null:_store.Search(key);
        return _chats.Where(c=>(key.Length>0 || c.Archived==_archive) && (key.Length==0 ||
            c.Name.Contains(key,StringComparison.OrdinalIgnoreCase) || c.Preview.Contains(key,StringComparison.OrdinalIgnoreCase) || found!.Contains(c.Key)))
            .OrderByDescending(c=>c.Pinned).ThenByDescending(c=>c.Modified);
    }
    private void RefreshList()
    {
        if(_chatsTab==null)return;
        _chatsTab.Body(T("Чаты",13,_archive?Soft:Text,true).Center());
        _archiveTab.Body(H(Graphic.Icon(Glyph.Archive,_archive?Text:Soft,15).M(r:6),T("Архив",13,_archive?Text:Soft,true)).Center());
        _chatsTab.Colors(!_archive?Well:Blank,Hover);
        _archiveTab.Colors(_archive?Well:Blank,Hover);
        _chatItems.Children.Clear();
        var chats=Filtered().Take(_limit+1).ToList();
        if(chats.Count==0)
        {
            var empty=_filter.Text.Length>0?"Совпадений нет":_archive?"Архив пуст":"Чаты появятся после поиска";
            _chatItems.Children.Add(T(empty,13,Soft).M(12,13,5,0));
        }
        foreach(var chat in chats.Take(_limit))
        {
            bool selected=chat==_current;
            var row=Grid("a * 30");
            row.Put(Graphic.Icon(Glyph.Chat,selected?Coral:Soft,17).M(2,0,10));
            string label=chat.Name;
            var name=T(label,13.75,selected?Text:Muted,selected);
            name.ToolTip=label;
            row.Put(name,1);
            SoftButton more=null!;
            more=IconBtn(Glyph.Dots,"Действия с чатом",()=>ChatMenu(more,chat),27,17,Muted);
            more.Opacity=selected?1:0;
            more.GotKeyboardFocus+=(_,_)=>more.Opacity=1;
            more.LostKeyboardFocus+=(_,_)=>more.Opacity=selected||row.IsMouseOver?1:0;
            row.Put(more,2);
            var choose=Btn(row,()=>Select(chat),41,selected?Hover:Blank,selected?Selected:Well,8,10).Name("Чат "+label);
            choose.MouseEnter+=(_,_)=>more.Opacity=1;
            choose.MouseLeave+=(_,_)=>more.Opacity=selected?1:0;
            choose.PreviewMouseRightButtonUp+=(_,e)=>{ChatMenu(choose,chat,true);e.Handled=true;};
            _chatItems.Children.Add(choose.M(0,1,0,1));
        }
        if(chats.Count>_limit)_chatItems.Children.Add(Btn(T("Ещё чаты",13,Muted),()=>{_limit+=100;RefreshList();}).Center());
    }
    private void ChatMenu(FrameworkElement anchor,Chat chat,bool pointer=false)
    {
        var actions=new List<(Glyph,string,Action,bool)> {
            (Glyph.Pin,chat.Pinned?"Открепить":"Закрепить",()=>{chat.Pinned=!chat.Pinned;_store.Save(chat);RefreshList();},false),
            (Glyph.Edit,"Переименовать",()=>Rename(chat),false),
            (chat.Archived?Glyph.Unarchive:Glyph.Archive,chat.Archived?"Восстановить":"В архив",()=>ToggleArchive(chat),false)
        };
        if(chat.Count>0)
        {
            actions.Add((Glyph.Copy,"Копировать чат",()=>Copy(FullText(chat)),false));
            actions.Add((Glyph.Save,"Сохранить в .txt",()=>SaveChat(chat),false));
            actions.Add((Glyph.Save,"Экспорт JSON",()=>SaveJson(chat),false));
            actions.Add((Glyph.Search,"Найти в чате",()=>{Select(chat);FindInChat();},false));
        }
        actions.Add((Glyph.Trash,"Удалить чат",()=>DeletePrompt(chat),true));
        MenuAt(anchor,actions,pointer);
    }
    private void MenuAt(FrameworkElement anchor,List<(Glyph Icon,string Label,Action Action,bool Danger)> actions,bool pointer=false)
    {
        ClosePopup();
        var col=V();
        var box=Box(Well,10,col,Edge,5);
        box.Width=216;
        foreach(var a in actions)
        {
            var font=a.Danger?Red:Text;
            if(a.Danger)col.Children.Add(LineH().M(7,4,7,4));
            var item=H(Graphic.Icon(a.Icon,a.Danger?Red:Muted,17),T(a.Label,13.5,font).M(10)).Left();
            var row=Btn(item,()=>{ClosePopup();a.Action();},35,Blank,Selected,6,10).Name(a.Label);
            col.Children.Add(row);
        }
        var popup=new Popup{PlacementTarget=anchor,Placement=pointer?PlacementMode.MousePoint:PlacementMode.Bottom,AllowsTransparency=true,
            StaysOpen=false,Child=box,VerticalOffset=3,HorizontalOffset=pointer?0:Math.Min(0,anchor.ActualWidth-216),
            PopupAnimation=Motion?PopupAnimation.Fade:PopupAnimation.None};
        _popup=popup;
        popup.Closed+=(_,_)=>{if(ReferenceEquals(_popup,popup)) _popup=null;};
        popup.IsOpen=true;
        KeyboardNavigation.SetTabNavigation(box,KeyboardNavigationMode.Cycle);
        box.PreviewKeyDown+=(_,e)=>{
            if(e.Key==Key.Escape){ClosePopup();anchor.Focus();e.Handled=true;}
            if(e.Key==Key.Down||e.Key==Key.Up)
            { (Keyboard.FocusedElement as UIElement)?.MoveFocus(new TraversalRequest(e.Key==Key.Down?FocusNavigationDirection.Next:FocusNavigationDirection.Previous));e.Handled=true; }
        };
        if(InputManager.Current.MostRecentInputDevice is KeyboardDevice)col.Children[0].Focus();
    }
    private void ClosePopup()
    {
        if(_popup is { } p){_popup=null;p.IsOpen=false;}
    }
}
