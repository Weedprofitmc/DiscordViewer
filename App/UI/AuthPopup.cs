using Microsoft.Web.WebView2.Core;
using System.Windows;
using System.Windows.Interop;
using System.Windows.Controls;
using static DiscordViewer.Ui;

namespace DiscordViewer;

/// <summary>A real child browsing context preserves window.opener and shares the opener's environment.</summary>
internal sealed class AuthPopup:DesktopWindow
{
    private readonly CoreWebView2Environment _environment;
    private readonly Source _site;
    private readonly Border _viewport;
    private readonly TextBlock _address;
    private CoreWebView2Controller? _controller;
    internal CoreWebView2 Browser=>_controller!.CoreWebView2;
    internal Action<Uri>? Returned;
    private bool _closed;
    internal AuthPopup(IntPtr parent,Source site,CoreWebView2Environment environment):base("Вход через Discord · "+site.Name(),990,780)
    {
        _site=site;_environment=environment;ShowInTaskbar=false;
        if(HwndSource.FromHwnd(parent)?.RootVisual is Window owner){Owner=owner;WindowStartupLocation=WindowStartupLocation.CenterOwner;}
        var page=Grid("*","39 43 *");
        Surface.Child=page;
        var title=page.Put(Grid("* a"));MakeHandle(title);
        title.Put(T("Вход через Discord",14,Text,true).M(16));
        title.Put(WindowKeys(),1);
        _address=T("Открываем окно авторизации…",13,Muted);
        page.Put(_address.M(17,0,17),0,1);
        _viewport=page.Put(Box(Side),0,2);
        SizeChanged+=(_,_)=>ResizePage();
        LocationChanged+=(_,_)=>_controller?.NotifyParentWindowPositionChanged();
        DpiChanged+=(_,_)=>Dispatcher.InvokeAsync(ResizePage);
        Closed+=(_,_)=>{_closed=true;_controller?.Close();_controller=null;};
    }
    internal async Task InitializeAsync()
    {
        var handle=new WindowInteropHelper(this).EnsureHandle();
        var controller=await _environment.CreateCoreWebView2ControllerAsync(handle);
        if(_closed){controller.Close();return;}
        _controller=controller;
        var web=controller.CoreWebView2;
        web.Settings.AreHostObjectsAllowed=false;web.Settings.IsWebMessageEnabled=false;
        web.Settings.IsPasswordAutosaveEnabled=false;web.Settings.IsGeneralAutofillEnabled=false;
        web.Settings.AreDevToolsEnabled=false;
        web.PermissionRequested+=(_,e)=>e.State=CoreWebView2PermissionState.Deny;
        web.DownloadStarting+=(_,e)=>e.Cancel=true;
        web.NewWindowRequested+=(_,e)=>{e.Handled=true;};
        web.NavigationStarting+=(_,e)=>{
            if(e.Uri=="about:blank")return;
            if(!Uri.TryCreate(e.Uri,UriKind.Absolute,out var uri) || (!_site.IsPage(uri) && !Site.IsDiscord(uri) && !SiteSession.IsAuthHost(_site,uri)))
            {e.Cancel=true;_address.Text="Этот адрес не относится к Discord или "+_site.Name();}
        };
        web.SourceChanged+=(_,_)=>{
            if(Uri.TryCreate(web.Source,UriKind.Absolute,out var uri) && uri.Scheme=="https")
            {
                _address.Text=uri.IdnHost;
                if(_site.IsPage(uri))Returned?.Invoke(uri);
            }
        };
        web.WindowCloseRequested+=(_,_)=>Close();
        Loaded+=(_,_)=>{ResizePage();controller.IsVisible=true;controller.MoveFocus(CoreWebView2MoveFocusReason.Programmatic);};
    }
    private void ResizePage()
    {
        if(_controller==null || !_viewport.IsVisible)return;
        var dpi=System.Windows.Media.VisualTreeHelper.GetDpi(this);
        var point=_viewport.TranslatePoint(new Point(),this);
        _controller.Bounds=new((int)(point.X*dpi.DpiScaleX),(int)(point.Y*dpi.DpiScaleY),
            Math.Max(1,(int)(_viewport.ActualWidth*dpi.DpiScaleX)),Math.Max(1,(int)(_viewport.ActualHeight*dpi.DpiScaleY)));
    }
}
