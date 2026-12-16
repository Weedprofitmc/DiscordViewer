using System.IO;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Input;
using System.Windows.Media;
using System.Windows.Media.Imaging;
using Microsoft.Win32;
using static DiscordViewer.Ui;
namespace DiscordViewer;
internal sealed class MediaWindow:Window
{
    private readonly List<ProfileMedia> _items;
    private readonly Func<string,CancellationToken,Task<BitmapSource?>> _loader;
    private readonly ScrollViewer _viewport=new(){HorizontalScrollBarVisibility=ScrollBarVisibility.Auto,VerticalScrollBarVisibility=ScrollBarVisibility.Auto,Background=Side};
    private readonly Image _image=new(){Stretch=Stretch.Fill,HorizontalAlignment=HorizontalAlignment.Center,VerticalAlignment=VerticalAlignment.Center};
    private readonly TextBlock _caption=T("",14,Text,true),_detail=T("",12,Muted),_hint=Para("Загрузка…",14,Muted),_scaleLabel=T("",12.5,Muted);
    private readonly SoftButton _save,_previous,_next;
    private CancellationTokenSource? _load;
    private BitmapSource? _bitmap;
    private int _index;
    private double _scale=1;
    private bool _fit=true,_closed;
    private Point? _pan;
    private double _panX,_panY;
    internal MediaWindow(List<ProfileMedia> items,int index,Func<string,CancellationToken,Task<BitmapSource?>> loader,bool fullscreen=true)
    {
        if(items.Count==0)throw new ArgumentException("Нет изображений.");
        _items=items.ToList();_index=Math.Clamp(index,0,items.Count-1);_loader=loader;
        Title="DiscordViewer · Просмотр медиа";WindowStyle=WindowStyle.None;ResizeMode=ResizeMode.NoResize;
        Background=Side;Foreground=Text;FontFamily=Ui.Font;Width=1100;Height=740;MinWidth=640;MinHeight=400;
        var page=Grid("*","a * a");Content=page;
        var header=Grid("* a");header.Background=Main;
        header.Put(V(_caption,_detail.M(t:3)).M(22,12,12,12));
        header.Put(IconBtn(Glyph.Close,"Закрыть · Esc",Close,42,18).M(r:12),1);
        page.Put(header);
        var stage=Grid();
        _viewport.Content=_image;stage.Put(_viewport);
        stage.Put(_hint.Center());_hint.VerticalAlignment=VerticalAlignment.Center;
        page.Put(stage,0,1);
        var tools=new WrapPanel{HorizontalAlignment=HorizontalAlignment.Center,Margin=new(12,9,12,9)};
        _previous=IconBtn(Glyph.Back,"Предыдущее · ←",()=>Move(-1),36);
        _next=IconBtn(Glyph.Go,"Следующее · →",()=>Move(1),36);
        tools.Children.Add(_previous.M(r:4));tools.Children.Add(_next.M(r:18));
        tools.Children.Add(Btn(T("−",19,Text),()=>Zoom(.8),36,Well,Hover).Name("Уменьшить").M(r:4));
        tools.Children.Add(_scaleLabel.M(l:8,r:8));
        tools.Children.Add(Btn(T("+",19,Text),()=>Zoom(1.25),36,Well,Hover).Name("Увеличить").M(r:12));
        tools.Children.Add(Btn(T("Вписать",13,Text),Fit,36,Well,Hover).M(r:6));
        tools.Children.Add(Btn(T("100%",13,Text),()=>SetScale(1),36,Well,Hover).M(r:14));
        tools.Children.Add(Btn(T("Оригинал",13,Peach),()=>DesktopWindow.OpenLink(_items[_index].Url),36).M(r:6));
        _save=Btn(T("Сохранить PNG",13,Text),Save,36,Well,Hover);tools.Children.Add(_save);
        var foot=Box(Main,0,tools);page.Put(foot,0,2);
        _previous.IsEnabled=_next.IsEnabled=items.Count>1;
        _viewport.SizeChanged+=(_,_)=>{if(_fit && _bitmap!=null)Fit();};
        _viewport.PreviewMouseWheel+=(_,e)=>{e.Handled=true;Zoom(e.Delta>0?1.15:1/1.15);};
        _image.MouseLeftButtonDown+=(_,e)=>{
            if(e.ClickCount==2){e.Handled=true;if(_fit)SetScale(1);else Fit();return;}
            _pan=e.GetPosition(_viewport);_panX=_viewport.HorizontalOffset;_panY=_viewport.VerticalOffset;
            _image.CaptureMouse();_image.Cursor=Cursors.SizeAll;e.Handled=true;
        };
        _image.MouseMove+=(_,e)=>{
            if(_pan is not {} start || e.LeftButton!=MouseButtonState.Pressed)return;
            var point=e.GetPosition(_viewport);
            _viewport.ScrollToHorizontalOffset(_panX+start.X-point.X);
            _viewport.ScrollToVerticalOffset(_panY+start.Y-point.Y);
        };
        _image.MouseLeftButtonUp+=(_,_)=>_image.ReleaseMouseCapture();
        _image.LostMouseCapture+=(_,_)=>{_pan=null;_image.Cursor=Cursors.Arrow;};
        PreviewKeyDown+=(_,e)=>{
            if(e.Key==Key.Escape)Close();
            else if(e.Key==Key.Left)Move(-1);
            else if(e.Key==Key.Right)Move(1);
            else if(e.Key is Key.Add or Key.OemPlus)Zoom(1.25);
            else if(e.Key is Key.Subtract or Key.OemMinus)Zoom(.8);
            else if(e.Key==Key.F)Fit();
            else if(e.Key==Key.D0)SetScale(1);
            else if(e.Key==Key.S && Keyboard.Modifiers.HasFlag(ModifierKeys.Control))Save();
            else return;
            e.Handled=true;
        };
        Loaded+=(_,_)=>{if(fullscreen)WindowState=WindowState.Maximized;Focus();_=LoadImage();};
        Closed+=(_,_)=>{_closed=true;_load?.Cancel();_load?.Dispose();_image.Source=null;_bitmap=null;};
    }
    private void Move(int direction)
    {
        if(_items.Count<2)return;
        _index=(_index+direction+_items.Count)%_items.Count;
        _=LoadImage();
    }
    private async Task LoadImage()
    {
        _load?.Cancel();_load?.Dispose();var current=new CancellationTokenSource();_load=current;
        var token=current.Token;var item=_items[_index];
        _image.Source=null;_bitmap=null;_save.IsEnabled=false;_scaleLabel.Text="";
        _hint.Text="Загрузка…";_hint.Visibility=Visibility.Visible;
        _caption.Text=item.Kind+" · "+item.Site.Name()+" · "+(_index+1)+" / "+_items.Count;
        _detail.Text="Получено "+item.Observed.ToLocalTime().ToString("dd.MM.yyyy HH:mm:ss")+
            (item.DateLabel!=null?" · В источнике: "+item.DateLabel:"");
        try
        {
            var bitmap=await _loader(item.Url,token);
            if(_closed || token.IsCancellationRequested || !ReferenceEquals(_load,current))return;
            if(bitmap==null){_hint.Text="Изображение недоступно. Можно открыть оригинал или перейти к следующему.";return;}
            _bitmap=bitmap;_image.Source=bitmap;_hint.Visibility=Visibility.Collapsed;_save.IsEnabled=true;Fit();
        }
        catch(OperationCanceledException){}
        catch(Exception e) when(e is IOException or NotSupportedException or InvalidOperationException)
        {if(!_closed && !token.IsCancellationRequested)_hint.Text="Не удалось показать изображение. Откройте оригинал или выберите другое.";}
    }
    private void Fit()
    {
        if(_bitmap==null)return;
        double width=Math.Max(100,_viewport.ActualWidth-32),height=Math.Max(100,_viewport.ActualHeight-32);
        ApplyScale(Math.Clamp(Math.Min(width/_bitmap.PixelWidth,height/_bitmap.PixelHeight),.02,8));
        _fit=true;_viewport.ScrollToHorizontalOffset(0);_viewport.ScrollToVerticalOffset(0);
    }
    private void Zoom(double factor){if(_bitmap!=null)SetScale(Math.Clamp(_scale*factor,.02,8));}
    private void SetScale(double value)
    {
        if(_bitmap==null)return;
        double x=(_viewport.HorizontalOffset+_viewport.ViewportWidth/2)/Math.Max(1,_image.Width);
        double y=(_viewport.VerticalOffset+_viewport.ViewportHeight/2)/Math.Max(1,_image.Height);
        _fit=false;ApplyScale(value);
        Dispatcher.InvokeAsync(()=>{
            if(_closed)return;
            _viewport.ScrollToHorizontalOffset(x*_image.Width-_viewport.ViewportWidth/2);
            _viewport.ScrollToVerticalOffset(y*_image.Height-_viewport.ViewportHeight/2);
        });
    }
    private void ApplyScale(double value)
    {
        _scale=value;_image.Width=_bitmap!.PixelWidth*value;_image.Height=_bitmap.PixelHeight*value;
        _scaleLabel.Text=Math.Round(value*100)+"%";
    }
    private void Save()
    {
        if(_bitmap==null)return;
        var item=_items[_index];
        var dialog=new SaveFileDialog{Filter="PNG (*.png)|*.png",DefaultExt=".png",AddExtension=true,OverwritePrompt=true,
            FileName="DiscordViewer-"+item.Kind+"-"+item.Observed.ToString("yyyyMMdd-HHmmss")+".png"};
        if(dialog.ShowDialog(this)!=true)return;
        try
        {
            var encoder=new PngBitmapEncoder();encoder.Frames.Add(BitmapFrame.Create(_bitmap));
            using var output=File.Create(dialog.FileName);encoder.Save(output);
            _detail.Text="PNG сохранён. Размер "+_bitmap.PixelWidth+" × "+_bitmap.PixelHeight+" px";
        }
        catch(Exception e) when(e is IOException or UnauthorizedAccessException or NotSupportedException)
        {_detail.Text="Не удалось сохранить PNG. Проверьте путь и свободное место.";}
    }
}
internal sealed partial class ViewerWindow
{
    private void OpenMedia(List<ProfileMedia> media,int index)
    {
        if(media.Count==0)return;
        var window=new MediaWindow(media,index,(url,token)=>Images.GetAsync(url,token,4096)){
            Owner=this,WindowStartupLocation=WindowStartupLocation.CenterOwner,ShowInTaskbar=false};
        window.Show();
    }
}
