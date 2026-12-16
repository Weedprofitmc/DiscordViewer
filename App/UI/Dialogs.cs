using System.Windows;
using System.Windows.Controls;
using System.Windows.Input;
using System.Windows.Media;
using static DiscordViewer.Ui;

namespace DiscordViewer;

internal sealed partial class ViewerWindow
{
    private void Prompt(string title,UIElement body,Action? accept,string primary="Готово",string? cancel="Отмена",
        FrameworkElement? focus=null,bool danger=false,double width=465)
    {
        if(_overlay.Visibility==Visibility.Visible)CloseDialog();
        ClosePopup();
        _toastTimer.Stop();_toast.Visibility=Visibility.Collapsed;
        _previousFocus=Keyboard.FocusedElement;
        _layout.IsEnabled=false;
        _accept=accept??CloseDialog;
        _dismiss=null;
        var page=Grid("*","a * a");
        page.MaxHeight=Math.Max(300,ActualHeight-88);
        var head=page.Put(Grid("* a"));
        head.Put(T(title,20,Text,true));
        head.Put(IconBtn(Glyph.Close,"Закрыть",CloseDialog,32,17).M(9,0,-6),1);
        var scroll=page.Put(new FlowScroll{Content=body,VerticalContentAlignment=VerticalAlignment.Top},0,1).M(0,16,0,18);
        var buttons=page.Put(H().Right(),0,2);
        if(cancel!=null)buttons.Children.Add(Btn(T(cancel,13.5,Muted,true),CloseDialog,37,Blank,Hover,8,14).Name(cancel).M(r:8));
        var submit=LabelBtn(primary,()=>_accept?.Invoke(),primary:true,h:37);
        if(danger)submit.Colors(Red,B(0xFFA099));
        buttons.Children.Add(submit);
        var panel=Box(Well,16,page,Edge,23);
        panel.Width=width;panel.MaxWidth=Math.Max(280,ActualWidth-40);panel.VerticalAlignment=VerticalAlignment.Center;
        SizeChangedEventHandler adapt=(_,_)=>{
            panel.MaxWidth=Math.Max(280,ActualWidth-40);
            page.MaxHeight=Math.Max(260,ActualHeight-88);
        };
        SizeChanged+=adapt;
        panel.Unloaded+=(_,_)=>SizeChanged-=adapt;
        KeyboardNavigation.SetTabNavigation(panel,KeyboardNavigationMode.Cycle);
        _overlay.Child=panel;
        _overlay.Visibility=Visibility.Visible;
        Enter(panel,9);
        Dispatcher.InvokeAsync(()=>{if(panel.IsLoaded){(focus??(danger?buttons.Children[0] as FrameworkElement:submit))?.Focus();}});
    }
    private void CloseDialog()
    {
        if(_overlay.Visibility!=Visibility.Visible)return;
        _overlay.Visibility=Visibility.Collapsed;
        _overlay.Child=null;
        _layout.IsEnabled=true;_accept=null;
        var d=_dismiss;_dismiss=null;d?.Invoke();
        if(_previousFocus is UIElement { IsVisible:true } f)f.Focus();
        else FocusQuery();
        _previousFocus=null;
    }
    private void DeletePrompt(Chat chat)
    {
        Prompt("Удалить чат?",Para($"Чат «{chat.Name}» и все его запросы будут удалены с этого компьютера. Сохранённые файлы .txt останутся."),
          ()=>{CloseDialog();RemoveChat(chat);},"Удалить",danger:true);
    }
    private void Rename(Chat chat)
    {
        var box=Entry("Название чата",15,72);
        box.Text=chat.Name;box.SelectAll();
        var error=T("Введите название чата",13,Red).M(t:5);error.Visibility=Visibility.Collapsed;
        Prompt("Переименовать чат",V(Field(box,"Название чата"),error),()=>{
            var value=box.Text.Trim();
            if(value.Length==0 || value.Any(char.IsControl)){error.Visibility=Visibility.Visible;box.Focus();return;}
            chat.Name=value;chat.Renamed=true;_store.Save(chat);
            if(chat==_current){_title.Text=chat.Name;_title.ToolTip=chat.Name;}
            CloseDialog();
            RefreshList();
        },"Сохранить",focus:box);
    }
    private void Help()
    {
        var body=V();
        string[] instructions=[
            "В Discord откройте настройки пользователя. В разделе «Расширенные» или «Для разработчиков» включите режим разработчика.",
            "Нажмите правой кнопкой на аватар участника и выберите «Копировать ID пользователя».",
            "Вставьте ID в чат и нажмите Enter. Также можно отправить @имя, ссылку на профиль или упоминание."
        ];
        for(int i=0;i<instructions.Length;i++)
        {
            var line=Grid("30 *");
            line.Put(T((i+1).ToString("00"),13,Coral,true).M(t:1)).VerticalAlignment=VerticalAlignment.Top;
            line.Put(Para(instructions[i],14,Text),1);
            body.Children.Add(line.M(b:14));
        }
        body.Children.Add(Para("Одинаковые имена могут вести на разные аккаунты. Числовой ID позволяет выбрать точный профиль.",13,Muted).M(t:2));
        body.Children.Add(Btn(H(T("Инструкция Discord",13,Peach,true),Graphic.Icon(Glyph.External,Peach,14).M(7)),
           ()=>OpenLink("https://support.discord.com/hc/ru/articles/206346498"),32,pad:6).Left().M(-6,8));
        Prompt("Как скопировать ID",body,null,"Понятно",null,width:490);
    }
    private void PasteProfile(Lookup entry,Report source)
    {
        var input=Entry("Текст профиля",14,24000);
        input.AcceptsReturn=true;input.AcceptsTab=false;
        input.VerticalContentAlignment=VerticalAlignment.Top;
        input.TextWrapping=TextWrapping.Wrap;
        input.VerticalScrollBarVisibility=ScrollBarVisibility.Auto;
        input.Padding=new(0,6,0,6);
        var form=Box(Side,8,input,Edge,10);form.Height=165;
        var error=Para("",13,Red).M(t:8);error.Visibility=Visibility.Collapsed;
        var body=V(Para("Скопируйте видимые поля профиля с сайта вместе со строкой Discord ID. Сохранятся только распознанные поля, с пометкой о ручном вводе.").M(b:12),form,error);
        Prompt(source.Site.Name()+"  /  Вставить профиль",body,()=>{
            var report=Profiles.FromPasted(source.Site,entry.Query,source.Id,input.Text);
            if(report is not {Kind:ResultKind.Manual})
            {
                error.Text=report?.Kind==ResultKind.Mismatch?"Убедитесь, что ID или имя в тексте совпадает с запросом.":"Не нашёл поля профиля. Добавьте Discord ID и строку с именем или статистикой.";
                error.Visibility=Visibility.Visible;return;
            }
            entry.Update(report);_store.Update(entry);
            RefreshEntry(entry);CloseDialog();Notify("Поля добавлены в ответ");
        },"Добавить",focus:input,width:515);
    }
    private void Settings(bool sitesOnly=false)
    {
        var body=V();
        if(!sitesOnly)body.Children.Add(T("Источники",15,Text,true).M(b:6));
        body.Children.Add(Para("Для доступа к профилям войдите через Discord на каждом сайте. Запрос уходит только в выбранные под полем ввода сервисы.",13.5).M(b:12));
        foreach(var s in Site.Both)
        {
            var row=Grid("a * a");
            row.Put(Graphic.Icon(s==Source.Tracker?Glyph.Crosshair:Glyph.Signal,s==Source.Tracker?Tracker:Sensor,21).M(2,0,11));
            row.Put(V(T(s.Name(),14,Text,true),T(_sources.TryGetValue(s,out var stateWindow)?stateWindow.Session.State.Label:"Вход ещё не проверен",12.5,Soft).M(t:2)),1);
            row.Put(Btn(H(T("Открыть",13,Text,true),Graphic.Icon(Glyph.Go,Muted,14).M(6)),
                ()=>{CloseDialog();SourceFor(s).ShowSite(null,null);},34,Selected,Edge).Name("Открыть "+s.Name()),2);
            body.Children.Add(row.M(0,7,0,9));
        }
        var botRow=Grid("a * a");
        botRow.Put(Graphic.Icon(Glyph.Discord,SourceColor(Source.DiscordApi),21).M(2,0,11));
        botRow.Put(V(T("Discord API",14,Text,true),T(_bot?.ConnectionLabel??"Бот не подключён",12.5,Soft).M(t:2)),1);
        botRow.Put(LabelBtn("Настроить",BotSettings,h:34),2);body.Children.Add(botRow.M(t:7,b:9));
        body.Children.Add(Btn(T("Очистить сеансы сайтов",13,Muted),()=>{CloseDialog();ClearSessionsPrompt();},30,Blank,Hover,6,6).Left().M(-5,5));
        if(sitesOnly){Prompt("Источники",body,null,cancel:null,width:480);return;}
        body.Children.Add(LineH().M(0,16,0,17));
        body.Children.Add(T("Клиент Discord",15,Text,true));
        body.Children.Add(Para("Поиск работает без настройки клиента. Чтобы видеть здесь свой аккаунт, можно указать публичный Application ID своего приложения Discord.",13.5).M(t:6,b:10));
        var id=Entry("Application ID",14,20);id.Text=_prefs.ClientId;
        body.Children.Add(Field(id,"Application ID (необязательно)",39));
        var invalid=Para("Введите числовой Application ID или оставьте поле пустым.",13,Red).M(t:7);
        invalid.Visibility=Visibility.Collapsed;body.Children.Add(invalid);
        body.Children.Add(Btn(H(T("Discord Developer Portal",13,Peach),Graphic.Icon(Glyph.External,Peach,14).M(6)),
            ()=>OpenLink("https://discord.com/developers/applications"),30,pad:6).Left().M(-6,5));
        body.Children.Add(LineH().M(0,12,0,15));
        bool motion=_prefs.Motion;
        var motionRow=Grid("* a");
        motionRow.Put(T("Анимация интерфейса",14,Text,true));
        SoftButton toggle=null!;
        void Display()
        {
            var track=Grid("a * a");
            track.Width=32;
            track.Put(Dot(motion?Dark:Muted,14),motion?2:0);
            toggle.Body(track.Center());
            toggle.Colors(motion?Coral:Edge,motion?Peach:Soft);
            toggle.Name(motion?"Выключить анимацию":"Включить анимацию");
        }
        toggle=Btn("",()=>{motion=!motion;Display();},24,Edge,Hover,13,5);
        Display();motionRow.Put(toggle,1);body.Children.Add(motionRow);
        body.Children.Add(LineH().M(0,16,0,15));
        body.Children.Add(T("Кеш изображений",15,Text,true));
        var cacheSize=T((Images.Size/1048576d).ToString("0.0")+" МБ из 64 МБ",13,Muted).M(t:6);
        body.Children.Add(cacheSize);
        body.Children.Add(Btn(T("Очистить кеш",13,Peach),()=>{
            try{Images.Clear();cacheSize.Text=(Images.Size/1048576d).ToString("0.0")+" МБ из 64 МБ";}
            catch(System.IO.IOException){cacheSize.Text="Не удалось очистить кеш. Повторите позже.";}
        },30).Left().M(t:5));
        body.Children.Add(Para("Чаты хранятся на этом компьютере в профиле Windows. Файлы .txt и JSON сохраняются без шифрования.",12.5,Soft).M(t:14));
        body.Children.Add(Btn(T("Лицензии компонентов Discord API",12.5,Soft),()=>{
            using var stream=typeof(ViewerWindow).Assembly.GetManifestResourceStream("DiscordViewer.ThirdPartyNotices");
            using var reader=new System.IO.StreamReader(stream!);
            Prompt("Лицензии компонентов",Para(reader.ReadToEnd(),12,Muted),null,cancel:null,width:650);
        },30).Left().M(t:6));
        Prompt("Настройки",body,()=>{
            var value=id.Text.Trim();
            if(value.Length>0 && (!Query.IsId(value) || Query.DateOf(value)==null))
            {invalid.Visibility=Visibility.Visible;id.Focus();return;}
            bool restart=_prefs.ClientId!=value;
            _prefs.ClientId=value;_prefs.Motion=motion;
            _store.Save(_prefs);Animations=motion;CloseDialog();
            if(restart && !_preview)_link.Start(value);
            Notify("Настройки сохранены");
        },"Сохранить",width:495);
    }
    private void ClearSessionsPrompt()
    {
        Prompt("Очистить сеансы сайтов?",Para("Оба сайта будут закрыты в DiscordViewer. При следующем обращении нужно будет войти снова. Чаты и данные обычного браузера сохранятся."),
          async ()=>{
            CloseDialog();
            if(_active.Count!=0){Notify("Сначала завершите поиск",true);return;}
            try
            {
                // Both controllers use the same WebView2 profile.
                await SourceFor(Source.Tracker).Session.ClearAsync();
                foreach(var window in _sources.Values)window.Dispose();
                _sources.Clear();
                Notify("Сеансы сайтов очищены");
            }
            catch{Notify("Не удалось очистить сеансы. Повторите позже.",true);}
          },"Очистить",danger:true);
    }
}
