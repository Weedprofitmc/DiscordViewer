using System.Diagnostics;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Input;
using System.Windows.Interop;
using System.Windows.Media;
using System.Windows.Shell;
using static DiscordViewer.Ui;

namespace DiscordViewer;

internal class DesktopWindow : Window
{
    protected readonly Border Surface;
    private SoftButton? _zoom;
    internal DesktopWindow(string title,double width,double height)
    {
        Title=title;
        var screen=SystemParameters.WorkArea;
        Width=Math.Min(width,screen.Width-28);
        Height=Math.Min(height,screen.Height-28);
        MinWidth=Math.Min(670,Width); MinHeight=Math.Min(460,Height);
        WindowStartupLocation=WindowStartupLocation.CenterScreen;
        WindowStyle=WindowStyle.None;
        ResizeMode=ResizeMode.CanResize;
        FontFamily=Ui.Font;
        FontSize=14;
        Foreground=Text;
        Background=Main;
        UseLayoutRounding=true;
        SnapsToDevicePixels=true;
        TextOptions.SetTextFormattingMode(this,TextFormattingMode.Display);
        TextOptions.SetTextRenderingMode(this,TextRenderingMode.ClearType);
        WindowChrome.SetWindowChrome(this,new WindowChrome { CaptionHeight=0,CornerRadius=new(0),
            GlassFrameThickness=new(0), UseAeroCaptionButtons=false,ResizeBorderThickness=new(6) });
        Surface=Box(Main,0,null,Edge);
        Content=Surface;
        StateChanged+=(_,_) =>
        {
            bool max=WindowState==WindowState.Maximized;
            Surface.BorderThickness=new Thickness(max?0:1);
            Surface.Padding=max ? new Thickness(SystemParameters.WindowResizeBorderThickness.Left+4,
                SystemParameters.WindowResizeBorderThickness.Top+4,SystemParameters.WindowResizeBorderThickness.Right+4,
                SystemParameters.WindowResizeBorderThickness.Bottom+4) : new Thickness(0);
            _zoom?.Body(Graphic.Icon(max?Glyph.Restore:Glyph.Maximize,Muted,15));
        };
    }

    protected StackPanel WindowKeys()
    {
        void Toggle() => WindowState=WindowState==WindowState.Maximized ? WindowState.Normal:WindowState.Maximized;
        SoftButton KeyButton(Glyph icon,string tip,Action action,bool close=false)
        {
            var key=Btn(Graphic.Icon(icon,Muted,15),action,36,Blank,close?B(0xB6383C):Hover,0,0).Tip(tip);
            key.Width=43;key.Focusable=false;
            return key;
        }
        var buttons=H(KeyButton(Glyph.Minimize,"Свернуть",()=>WindowState=WindowState.Minimized),
           _zoom=KeyButton(Glyph.Maximize,"Развернуть или восстановить",Toggle),
           KeyButton(Glyph.Close,"Закрыть",Close,true));
        buttons.VerticalAlignment=VerticalAlignment.Top;
        return buttons.Right();
    }
    protected void MakeHandle(Panel panel)
    {
        panel.Background??=Blank;
        panel.MouseLeftButtonDown+=(_,e)=>
        {
            if(e.Handled || e.ButtonState!=MouseButtonState.Pressed)return;
            DependencyObject? item=e.OriginalSource as DependencyObject;
            while(item!=null && item!=panel)
            {
                if(item is Button or TextBox or ScrollViewer)return;
                item=item is Visual ? VisualTreeHelper.GetParent(item):LogicalTreeHelper.GetParent(item);
            }
            e.Handled=true;
            if(e.ClickCount==2)
            {
                WindowState=WindowState==WindowState.Normal?WindowState.Maximized:WindowState.Normal;
                return;
            }
            try
            {
                if(WindowState==WindowState.Maximized)
                {
                    var p=e.GetPosition(this);
                    var pos=PointToScreen(p);
                    var factor=VisualTreeHelper.GetDpi(this);
                    double progress=p.X/ActualWidth;
                    WindowState=WindowState.Normal;
                    Left=pos.X/factor.DpiScaleX-RestoreBounds.Width*progress;
                    Top=Math.Max(0,pos.Y/factor.DpiScaleY-Math.Min(30,p.Y));
                }
                DragMove();
            }
            catch(InvalidOperationException) { }
        };
    }
    internal static bool OpenLink(string url)
    {
        try
        {
            if(!Uri.TryCreate(url,UriKind.Absolute,out var uri) || uri.Scheme!="https" || !uri.IsDefaultPort ||
                !string.IsNullOrEmpty(uri.UserInfo)) return false;
            if(!Site.Both.Any(s=>s.IsPage(uri)) && !Site.IsDiscord(uri) && !MediaIdentity.Allowed(uri) &&
                uri.IdnHost is not ("support.discord.com" or "developer.microsoft.com" or "docs.discord.com"))return false;
            Process.Start(new ProcessStartInfo(uri.AbsoluteUri){ UseShellExecute=true });
            return true;
        }
        catch {return false;}
    }
}

internal sealed class SourceWindow:DesktopWindow, IDisposable
{
    internal SiteSession Session {get;}
    private readonly TextBlock _host;
    private readonly TextBlock _hint;
    private readonly Border _bounds;
    private readonly SoftButton _done;
    private readonly Source _source;
    private bool _shutdown;
    private Action? _after;
    private string? _requestedId;
    private bool _returning;
    private bool _opening;
    internal SourceWindow(Window owner,Source source,string path):base(source.Name()+"   •   DiscordViewer",1200,820)
    {
        _source=source;
        Owner=owner;
        WindowStartupLocation=WindowStartupLocation.CenterOwner;
        ShowInTaskbar=false;
        var page=Grid("*","39 57 * 37");
        Surface.Child=page;
        var title=page.Put(Grid("* a"));
        MakeHandle(title);
        title.Put(H(Graphic.Icon(source==Source.Tracker?Glyph.Crosshair:Glyph.Signal,source==Source.Tracker?Tracker:Sensor,19),
            T(source.Name(),14,Text,true).M(9),T(" /  DiscordViewer",13,Soft).M(5)).M(16));
        title.Put(WindowKeys(),1);
        var nav=page.Put(Grid("a * a a a").M(12,1,16,6),0,1);
        nav.Put(H(IconBtn(Glyph.Back,"Назад",()=>Session!.Back()),IconBtn(Glyph.Rotate,"Обновить страницу",()=>Session!.Refresh()),
            IconBtn(Glyph.Home,"Главная страница",()=>Session!.Home())));
        _host=T(source.Host(),14,Text);
        var address=Box(Side,8,H(Graphic.Icon(Glyph.Shield,Mint,17),_host.M(8)).Left().M(12,0,8));
        address.Height=36;nav.Put(address.M(10,0,6),1);
        nav.Put(IconBtn(Glyph.External,"Открыть профиль в обычном браузере",()=>OpenLink(source.Profile(_requestedId))).M(r:12),2);
        if(source==Source.Sensor)nav.Put(LabelBtn("Войти",()=>Session!.SignIn(),Glyph.Key).M(r:10),3);
        _done=nav.Put(LabelBtn("Вернуться в чат",()=>Finish(true),primary:true),4);
        _hint=T("",12,Muted);
        _bounds=page.Put(Box(Side,0,T("Открываем сайт…",15,Muted).Center()),0,2);
        var footer=page.Put(Grid("* a"),0,3);
        footer.Put(_hint.M(18,0,12));
        footer.Put(Btn(T("Диагностика входа",12,Muted),()=>{
            try{Clipboard.SetDataObject(Session!.Diagnostic,true);_hint.Text="Диагностика скопирована. Пароли, коды и cookie в неё не входят.";}catch{_hint.Text="Буфер обмена занят.";}
        },29).M(r:12),1);
        var handle=new WindowInteropHelper(this).EnsureHandle();
        Session=new SiteSession(source,handle,path);
        Session.OriginChanged=host=>_host.Text=host;
        Session.Notice=msg=>_hint.Text=msg;
        SizeChanged+=(_,_)=>ResizeSite();
        LocationChanged+=(_,_)=>Session.Moved();
        _bounds.SizeChanged+=(_,_)=>ResizeSite();
        DpiChanged+=(_,_)=>Dispatcher.InvokeAsync(ResizeSite);
        Closing+=(_,e)=>{if(!_shutdown) {e.Cancel=true;Finish(false);}};
        PreviewKeyDown+=(_,e)=>{if(e.Key==Key.Escape) {e.Handled=true;Finish(false);}};
    }
    private void ResizeSite()
    {
        if(!IsVisible || _bounds.ActualWidth<1 || _bounds.ActualHeight<1)return;
        var dpi=VisualTreeHelper.GetDpi(this);
        var offset=_bounds.TranslatePoint(new Point(),this);
        Session.Resize(new System.Drawing.Rectangle((int)Math.Round(offset.X*dpi.DpiScaleX),(int)Math.Round(offset.Y*dpi.DpiScaleY),
            (int)Math.Round(_bounds.ActualWidth*dpi.DpiScaleX),(int)Math.Round(_bounds.ActualHeight*dpi.DpiScaleY)));
    }

    internal async void ShowSite(string? id,Action? retry,bool keep=false)
    {
        if(_opening)return;
        _requestedId=id;_after=retry;
        _host.Text=_source.Host();
        _done.Body(T(retry==null?"Готово":"Вернуться и обновить",13,Dark,true).Center());
        _done.Name(retry==null?"Готово":"Вернуться и обновить");
        _hint.Text="Вход выполняется на сайте через Discord. У каждого сервиса своя сессия.";
        _opening=true;
        try
        {
            if(!IsVisible) { Owner.IsEnabled=false;Show(); }
            Activate();UpdateLayout();ResizeSite();
            await Session.PresentAsync(id,keep);
            ResizeSite();
        }
        catch(Exception)
        {
            _hint.Text="Не удалось загрузить WebView2. Откройте страницу в браузере кнопкой со стрелкой.";
        }
        finally { _opening=false; }
    }
    private async void Finish(bool retry)
    {
        if(_returning || !IsVisible)return;
        if(retry && Session.AuthInProgress)
        {
            _hint.Text="Вход ещё не завершён. Дождитесь возврата на Sensor или Tracker. Для выхода нажмите Esc.";
            return;
        }
        _returning=true;
        try
        {
            if(retry && _after!=null && _source==Source.Sensor)
            {
                _done.IsEnabled=false;_hint.Text="Проверяем, подтвердил ли Sensor вход…";
                var state=await Session.VerifySessionAsync();
                if(_shutdown || !IsVisible)return;
                if(state.Access==SourceAccess.LoginRequired)
                {
                    _hint.Text="Sensor не подтвердил сеанс. Нажмите «Войти» или скопируйте диагностику входа.";
                    return;
                }
            }
            var cb=_after; _after=null;
            Session.Hide();
            Owner.IsEnabled=true;Hide();Owner.Activate();
            if(retry && cb!=null) _=Dispatcher.InvokeAsync(cb);
        }
        finally{_returning=false;_done.IsEnabled=true;}
    }
    public void Dispose()
    {
        if(_shutdown)return;
        _shutdown=true;
        Session.Dispose();
        Close();
    }
}
