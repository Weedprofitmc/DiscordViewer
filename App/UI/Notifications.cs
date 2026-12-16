using System.Windows;
using System.Windows.Controls;
using System.Windows.Media.Animation;
using System.Windows.Threading;
using static DiscordViewer.Ui;

namespace DiscordViewer;
internal sealed partial class ViewerWindow
{
    private readonly List<Window> _changeNotifications=[];
    private readonly Queue<(string Id,List<PersonChange> Changes)> _pendingNotifications=[];
    private FrameworkElement NotificationControls(Person person)
    {
        var items=new WrapPanel();
        void Button(string caption,bool enabled,Action<Person> update,bool master=false)
        {
            var b=Btn(H(Graphic.Icon(enabled?Glyph.Check:Glyph.Close,enabled?Mint:Soft,13).M(r:6),
                T(caption,12.5,enabled?Text:Soft)),()=>{
                    var current=_store.GetPerson(person.Id);update(current);_store.Save(current);
                    if(_watchView)RenderWatch();
                },30,enabled?Selected:Blank,Hover,7,9).M(r:6,b:3);
            items.Children.Add(b.Name(caption+(enabled?" · включено":" · выключено")));
            if(!master)b.IsEnabled=person.Notifications;
        }
        Button("Уведомления",person.Notifications,p=>p.Notifications=!p.Notifications,true);
        Button("Статус",person.NotifyStatus,p=>{p.NotifyStatus=!p.NotifyStatus;});
        Button("Юзернейм",person.NotifyName,p=>{p.NotifyName=!p.NotifyName;});
        Button("Имя",person.NotifyDisplayName,p=>p.NotifyDisplayName=!p.NotifyDisplayName);
        Button("Тег",person.NotifyTag,p=>p.NotifyTag=!p.NotifyTag);
        Button("Аватар",person.NotifyAvatar,p=>p.NotifyAvatar=!p.NotifyAvatar);
        Button("Баннер",person.NotifyBanner,p=>p.NotifyBanner=!p.NotifyBanner);
        Button("О себе",person.NotifyAbout,p=>p.NotifyAbout=!p.NotifyAbout);
        Button("Знакомые",person.NotifyAcquaintances,p=>p.NotifyAcquaintances=!p.NotifyAcquaintances);
        // Event choices remain visible while the master switch is off.
        return items;
    }
    private void ShowChangeNotification(Person person,List<PersonChange> changes)
    {
        if(_closed || !person.Notifications || !person.Watching || person.Paused || _prefs.Quiet)return;
        if(_changeNotifications.Count>0)
        {
            if(_pendingNotifications.Count<100)_pendingNotifications.Enqueue((person.Id,changes));
            return;
        }
        if(_prefs.NotificationSound)System.Media.SystemSounds.Asterisk.Play();
        string title=person.Name.Length>0?person.Name:person.Id;
        var body=V();
        var header=Grid("* a");
        header.Put(T(title,15,Text,true));
        var window=new Window{Width=375,SizeToContent=SizeToContent.Height,WindowStyle=WindowStyle.None,ResizeMode=ResizeMode.NoResize,
            ShowActivated=false,ShowInTaskbar=false,Topmost=true,Background=Main,Foreground=Text,FontFamily=Ui.Font,Title="DiscordViewer · Изменение профиля"};
        header.Put(IconBtn(Glyph.Close,"Закрыть уведомление",window.Close,28,15),1);
        body.Children.Add(H(Graphic.Face(27).M(r:9),T("DiscordViewer",12,Muted)).M(b:6));
        body.Children.Add(header);
        foreach(var change in changes.Take(4))
        {
            body.Children.Add(Para(change.Site.Name()+" · "+change.Field,12,Soft).M(t:6));
            body.Children.Add(Para(change.Field is "Аватар" or "Баннер" or "Знакомые"?"Источник сообщил об изменении. Подробности в истории наблюдений.":change.Before+" → "+change.After,13.5,Peach).M(t:2));
        }
        body.Children.Add(Btn(T("Открыть события",12.5,Text,true),()=>{
            window.Close();
            if(WindowState==WindowState.Minimized)WindowState=WindowState.Normal;
            Activate();
            if(_overlay.Visibility==Visibility.Visible)CloseDialog();
            ShowEvents();
        },31,Selected,Hover).Left().M(t:10));
        window.Content=Box(Well,0,body,Edge,17);
        var timer=new DispatcherTimer{Interval=TimeSpan.FromSeconds(9)};
        timer.Tick+=(_,_)=>window.Close();
        window.Closed+=(_,_)=>{
            timer.Stop();_changeNotifications.Remove(window);
            if(!_closed)Dispatcher.InvokeAsync(NextNotification);
        };
        window.Loaded+=(_,_)=>{
            var area=SystemParameters.WorkArea;
            window.Left=Math.Max(area.Left,area.Right-window.ActualWidth-18);
            window.Top=Math.Max(area.Top,area.Bottom-window.ActualHeight-18);
            Enter((FrameworkElement)window.Content,8);
            timer.Start();
        };
        _changeNotifications.Add(window);
        window.Show();
    }
    private void CloseChangeNotifications()
    {
        _pendingNotifications.Clear();
        foreach(var notification in _changeNotifications.ToArray())notification.Close();
    }
    private void NextNotification()
    {
        while(!_closed && _changeNotifications.Count==0 && _pendingNotifications.TryDequeue(out var next))
        {
            var person=_store.GetPerson(next.Id);
            if(person.Notifications && person.Watching)
            {
                var allowed=next.Changes.Where(c=>ChangeDetection.Enabled(person,c.Field)).ToList();
                if(allowed.Count>0)ShowChangeNotification(person,allowed);
            }
        }
    }
    private void PlayStartup()
    {
        if(_closed || !Motion)return;
        var logo=V(new Mascot().Center(),T("DiscordViewer",26,Text,true).Center().M(t:16),
            T("Профили, заметки и наблюдение",13,Muted).Center().M(t:7));
        var cover=Box(Main,0,logo);
        _layer.Put(cover);
        var transform=new System.Windows.Media.ScaleTransform(.94,.94);
        logo.RenderTransform=transform;logo.RenderTransformOrigin=new(.5,.5);
        var ease=new CubicEase{EasingMode=EasingMode.EaseOut};
        transform.BeginAnimation(System.Windows.Media.ScaleTransform.ScaleXProperty,new DoubleAnimation(.94,1,TimeSpan.FromMilliseconds(560)){EasingFunction=ease});
        transform.BeginAnimation(System.Windows.Media.ScaleTransform.ScaleYProperty,new DoubleAnimation(.94,1,TimeSpan.FromMilliseconds(560)){EasingFunction=ease});
        Enter(logo,12,460);
        var fade=new DoubleAnimation(1,0,TimeSpan.FromMilliseconds(240)){BeginTime=TimeSpan.FromMilliseconds(760),FillBehavior=FillBehavior.Stop};
        void Remove(){cover.BeginAnimation(OpacityProperty,null);_layer.Children.Remove(cover);if(!_closed)FocusQuery();}
        fade.Completed+=(_,_)=>Remove();
        cover.PreviewMouseDown+=(_,e)=>{e.Handled=true;Remove();};
        cover.BeginAnimation(OpacityProperty,fade);
    }
}
