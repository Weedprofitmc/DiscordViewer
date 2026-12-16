using System.Windows;
using System.Windows.Automation;
using System.Windows.Controls;
using System.Windows.Controls.Primitives;
using System.Windows.Input;
using System.Windows.Media;
using System.Windows.Media.Animation;
using System.Windows.Shapes;

namespace DiscordViewer;

internal static class Ui
{
    internal static readonly SolidColorBrush Side=B(0x121317), Main=B(0x191A1F), Well=B(0x222328), Hover=B(0x2B2C32),
        Selected=B(0x2E2F36),Line=B(0x303137), Edge=B(0x414249), Text=B(0xF5F4F2), Muted=B(0xB4B5BE), Soft=B(0x9698A5),
        Coral=B(0xFF9276), Peach=B(0xFFAB91), Dark=B(0x281C1C), Mint=B(0x86D2AE), Red=B(0xFF807F),
        Tracker=B(0x9EAEFF), Sensor=B(0x71D0C2), Blank=Brushes.Transparent;
    internal static readonly FontFamily Font=new("Segoe UI");
    internal static SolidColorBrush SourceColor(Source source)=>source switch{Source.Tracker=>Tracker,Source.Sensor=>Sensor,_=>B(0xB7B0FF)};
    internal static Glyph SourceIcon(Source source)=>source switch{Source.Tracker=>Glyph.Crosshair,Source.Sensor=>Glyph.Signal,_=>Glyph.Discord};
    internal static bool Animations=true;
    internal static bool Motion => Animations && SystemParameters.ClientAreaAnimation;
    internal static SolidColorBrush B(uint rgb)
    {
        var b=new SolidColorBrush(Color.FromRgb((byte)(rgb>>16),(byte)(rgb>>8),(byte)rgb));
        b.Freeze();
        return b;
    }
    internal static Grid Grid(string cols="*",string rows="*")
    {
        var g=new Grid();
        static GridLength Size(string p) => p=="*" ? new(1,GridUnitType.Star) : p=="a" ? GridLength.Auto : new(double.Parse(p,System.Globalization.CultureInfo.InvariantCulture));
        foreach(var c in cols.Split(' ',StringSplitOptions.RemoveEmptyEntries)) g.ColumnDefinitions.Add(new ColumnDefinition{Width=Size(c)});
        foreach(var r in rows.Split(' ',StringSplitOptions.RemoveEmptyEntries)) g.RowDefinitions.Add(new RowDefinition{Height=Size(r)});
        return g;
    }
    internal static T Put<T>(this Grid panel,T child,int col=0,int row=0,int colSpan=1,int rowSpan=1) where T:UIElement
    {
        System.Windows.Controls.Grid.SetColumn(child,col);
        System.Windows.Controls.Grid.SetRow(child,row);
        if(colSpan!=1) System.Windows.Controls.Grid.SetColumnSpan(child,colSpan);
        if(rowSpan!=1) System.Windows.Controls.Grid.SetRowSpan(child,rowSpan);
        panel.Children.Add(child);
        return child;
    }
    internal static T M<T>(this T c, double l=0,double t=0,double r=0,double b=0) where T:FrameworkElement
    {
        c.Margin=new(l,t,r,b);return c;
    }
    internal static T Left<T>(this T c) where T:FrameworkElement {c.HorizontalAlignment=HorizontalAlignment.Left;return c;}
    internal static T Center<T>(this T c) where T:FrameworkElement {c.HorizontalAlignment=HorizontalAlignment.Center;return c;}
    internal static T Right<T>(this T c) where T:FrameworkElement {c.HorizontalAlignment=HorizontalAlignment.Right;return c;}
    internal static T Name<T>(this T c,string name) where T:FrameworkElement {AutomationProperties.SetName(c,name);return c;}
    internal static T Tip<T>(this T c,string s) where T:FrameworkElement
    {
        c.ToolTip = new ToolTip { Content=s,FontFamily=Font, FontSize=12, Background=Side,Foreground=Text, BorderBrush=Edge,Padding=new Thickness(10,6,10,7) };
        ToolTipService.SetInitialShowDelay(c,440);
        c.Name(s);
        return c;
    }
    internal static StackPanel H(params UIElement[] elements)
    {
        var p=new StackPanel{ Orientation=Orientation.Horizontal,VerticalAlignment=VerticalAlignment.Center };
        foreach(var c in elements) p.Children.Add(c);
        return p;
    }
    internal static StackPanel V(params UIElement[] elements)
    {
        var p=new StackPanel{ Orientation=Orientation.Vertical,VerticalAlignment=VerticalAlignment.Center };
        foreach(var c in elements) p.Children.Add(c);
        return p;
    }
    internal static TextBlock T(string content, double size=14, Brush? brush=null, bool bold=false,bool wrap=false) =>
        new() { Text=content,Foreground=brush??Text,FontFamily=Font,FontSize=size,FontWeight=bold?FontWeights.SemiBold:FontWeights.Normal,
            VerticalAlignment=VerticalAlignment.Center,TextTrimming=wrap?TextTrimming.None:TextTrimming.CharacterEllipsis,
            TextWrapping=wrap?TextWrapping.Wrap:TextWrapping.NoWrap };
    internal static TextBlock Para(string content,double size=14,Brush? color=null)
    {
        var t=T(content,size,color??Muted,false,true);
        t.LineHeight=Math.Round(size*1.52); return t;
    }
    internal static Border Box(Brush brush,double radius=0,UIElement? child=null,Brush? stroke=null,double pad=0) =>
        new(){Background=brush,CornerRadius=new(radius),Child=child,BorderBrush=stroke??Blank,
             BorderThickness=stroke==null?new(0):new(1),Padding=new(pad)};
    internal static Border LineH() => new(){Background=Line,Height=1};
    internal static Ellipse Dot(Brush color,double size=7) => new(){Width=size,Height=size,Fill=color,VerticalAlignment=VerticalAlignment.Center};
    internal static SoftButton Btn(object content,Action click,double height=36, Brush? bg=null,Brush? hover=null,
        double radius=8,double pad=10)
        => new(content,click,height,bg as SolidColorBrush ?? Blank,hover as SolidColorBrush ?? Hover,radius,pad);
    internal static SoftButton IconBtn(Glyph g,string tip,Action click,double box=34,double size=18,Brush? color=null)
    {
        var b=Btn(Graphic.Icon(g,color??Muted,size),click,box,pad:0);
        b.Width=box;
        return b.Tip(tip);
    }
    internal static SoftButton LabelBtn(string text,Action click,Glyph? icon=null,bool primary=false, double h=36,bool danger=false)
    {
        var color = primary ? Dark : danger ? Red : Text;
        var title=T(text,13.5,color,true);
        UIElement content=icon.HasValue ? H(Graphic.Icon(icon.Value,color,17).M(r:8),title):title;
        return Btn(content,click,h,primary?Coral:Selected,primary?Peach:Edge,8,14).Name(text);
    }
    internal static TextBox Entry(string name,double size=14,int limit=512)
    {
        var host=new FrameworkElementFactory(typeof(ScrollViewer));
        host.Name="PART_ContentHost";
        return new TextBox{ FontFamily=Font,FontSize=size,Padding=new(0),Background=Blank,Foreground=Text,BorderThickness=new(0),
            Template=new ControlTemplate(typeof(TextBox)){VisualTree=host}, VerticalContentAlignment=VerticalAlignment.Center,
            CaretBrush=Coral, SelectionBrush=RoseBrush(),SelectionOpacity=.65,MaxLength=limit,
            FontWeight=FontWeights.Normal,FocusVisualStyle=null,MinWidth=20,Cursor=Cursors.IBeam,ContextMenu=null }.Name(name);
        static Brush RoseBrush()=>B(0xA95444);
    }
    internal static Grid WithHint(TextBox input,string placeholder,Brush? brush=null)
    {
        var area=Grid();
        var hint=T(placeholder,input.FontSize,brush??Soft);
        hint.IsHitTestVisible=false;
        hint.Visibility=input.Text.Length>0?Visibility.Collapsed:Visibility.Visible;
        input.TextChanged+=(_,_)=>hint.Visibility=input.Text.Length>0?Visibility.Collapsed:Visibility.Visible;
        area.Put(hint);area.Put(input);
        return area;
    }
    internal static Border Field(TextBox input,string hint,double h=42)
    {
        var field=Box(Side,8,WithHint(input,hint),Edge);
        field.Padding=new(12,0,12,0);field.Height=h;
        input.GotKeyboardFocus+=(_,_)=>field.BorderBrush=Coral;
        input.LostKeyboardFocus+=(_,_)=>field.BorderBrush=Edge;
        return field;
    }
    internal static void Enter(FrameworkElement element,double offset=8,int ms=170)
    {
        if(!Motion) return;
        var transform=new TranslateTransform();
        element.RenderTransform=transform;
        var duration=TimeSpan.FromMilliseconds(ms);
        var ease = new CubicEase{EasingMode=EasingMode.EaseOut};
        transform.BeginAnimation(TranslateTransform.YProperty,new DoubleAnimation(offset,0,duration){EasingFunction=ease,FillBehavior=FillBehavior.Stop});
        element.BeginAnimation(UIElement.OpacityProperty,new DoubleAnimation(.12,1,duration){EasingFunction=ease,FillBehavior=FillBehavior.Stop});
    }
    internal static void Pulse(FrameworkElement item)
    {
        if(!Motion)return;
        item.BeginAnimation(UIElement.OpacityProperty,new DoubleAnimation(.38,1,TimeSpan.FromMilliseconds(640))
        {AutoReverse=true,RepeatBehavior=RepeatBehavior.Forever});
    }
    internal static void Spin(FrameworkElement item)
    {
        if(!Motion)return;
        var turn=new RotateTransform();
        item.RenderTransform=turn;item.RenderTransformOrigin=new(.5,.5);
        turn.BeginAnimation(RotateTransform.AngleProperty,new DoubleAnimation(0,360,TimeSpan.FromSeconds(1.1))
        {RepeatBehavior=RepeatBehavior.Forever});
    }
    internal static void InstallResources(Application app)
    {
        // A narrow scroll thumb with native keyboard and drag behavior.
        var style=new Style(typeof(ScrollBar));
        var track=new FrameworkElementFactory(typeof(ThumbTrack)){Name="PART_Track"};
        track.SetValue(Track.OrientationProperty,Orientation.Vertical);
        track.SetValue(Track.IsDirectionReversedProperty,true);
        style.Setters.Add(new Setter(Control.TemplateProperty,new ControlTemplate(typeof(ScrollBar)){VisualTree=track}));
        style.Setters.Add(new Setter(FrameworkElement.WidthProperty,9.0));
        style.Setters.Add(new Setter(FrameworkElement.MarginProperty,new Thickness(0,4,0,4)));
        app.Resources[typeof(ScrollBar)]=style;
    }
}

public sealed class ThumbTrack:Track
{
    public ThumbTrack()
    {
        var thumbBorder=new FrameworkElementFactory(typeof(Border));
        thumbBorder.SetValue(Border.BackgroundProperty,Ui.B(0x53545F));
        thumbBorder.SetValue(Border.CornerRadiusProperty,new CornerRadius(3));
        thumbBorder.SetValue(FrameworkElement.MarginProperty,new Thickness(1,0,3,0));
        Thumb=new Thumb{MinHeight=22,Template=new ControlTemplate(typeof(Thumb)){VisualTree=thumbBorder}};
        static RepeatButton Step(RoutedCommand cmd)
        {
            var hit=new FrameworkElementFactory(typeof(Border));
            hit.SetValue(Border.BackgroundProperty,Ui.Blank);
            return new RepeatButton{Command=cmd,Focusable=false,Template=new ControlTemplate(typeof(RepeatButton)){VisualTree=hit}};
        }
        DecreaseRepeatButton=Step(ScrollBar.PageUpCommand);
        IncreaseRepeatButton=Step(ScrollBar.PageDownCommand);
    }
}

internal sealed class SoftButton:Button
{
    private readonly SolidColorBrush _paint;
    private SolidColorBrush _normal;
    private SolidColorBrush _over;
    private readonly Border _outline;
    internal SoftButton(object obj, Action action, double height, SolidColorBrush bg,SolidColorBrush over,double radius,double pad)
    {
        _normal=bg; _over=over; _paint=bg.Clone();
        var border=new FrameworkElementFactory(typeof(Border));
        border.SetValue(Border.BackgroundProperty,new TemplateBindingExtension(BackgroundProperty));
        var presenter=new FrameworkElementFactory(typeof(ContentPresenter));
        presenter.SetValue(ContentPresenter.ContentSourceProperty,"Content");
        border.AppendChild(presenter);
        Template=new ControlTemplate(typeof(Button)){VisualTree=border};
        Background=Ui.Blank;Foreground=Ui.Text;
        if(height>0)Height=height;
        FocusVisualStyle=null;Cursor=Cursors.Hand;
        _outline=Ui.Box(_paint,radius,obj as UIElement ?? Ui.T(obj.ToString()??""),Ui.Blank);
        _outline.Padding=new(Math.Max(0,pad-1),0,Math.Max(0,pad-1),0);
        if(_outline.Child is FrameworkElement element && element.HorizontalAlignment==HorizontalAlignment.Stretch && element is not Grid)
            element.HorizontalAlignment=HorizontalAlignment.Center;
        Content=_outline;
        Click+=(_,e)=>{if(e.OriginalSource==this){e.Handled=true;action();}};
        MouseEnter+=(_,_)=>Paint();MouseLeave+=(_,_)=>Paint();
        IsEnabledChanged+=(_,_)=>Opacity=IsEnabled?1:.5;
        GotKeyboardFocus+=(_,_)=>{if(KeyboardNavigation.GetIsTabStop(this) && InputManager.Current.MostRecentInputDevice is KeyboardDevice) _outline.BorderBrush=Ui.Coral;};
        LostKeyboardFocus+=(_,_)=>_outline.BorderBrush=Ui.Blank;
        IsEnabledChanged+=(_,_)=>Paint();
    }
    internal void Colors(SolidColorBrush bg,SolidColorBrush hover)
    {
        _normal=bg;_over=hover;Paint();
    }
    internal void Body(UIElement body) => _outline.Child=body;
    internal void Frame(Brush brush) => _outline.BorderBrush=brush;
    private void Paint()
    {
        var to=IsMouseOver && IsEnabled?_over.Color:_normal.Color;
        if (!Ui.Motion || !IsLoaded) { _paint.BeginAnimation(SolidColorBrush.ColorProperty,null); _paint.Color=to; return; }
        if(_paint.Color == to) return;
        var from=_paint.Color;
        if(from.A==0) from=Color.FromArgb(0,to.R,to.G,to.B);
        if(to.A==0) to=Color.FromArgb(0,from.R,from.G,from.B);
        _paint.Color=to;
        _paint.BeginAnimation(SolidColorBrush.ColorProperty,new ColorAnimation(from,to,TimeSpan.FromMilliseconds(115)){FillBehavior=FillBehavior.Stop});
    }
    protected override void OnPreviewMouseLeftButtonDown(MouseButtonEventArgs e)
    {
        base.OnPreviewMouseLeftButtonDown(e);
        if(Ui.Motion) _outline.Opacity=.73;
    }
    protected override void OnLostMouseCapture(MouseEventArgs e)
    {
        base.OnLostMouseCapture(e);
        _outline.Opacity=1;
    }
    protected override void OnPreviewMouseLeftButtonUp(MouseButtonEventArgs e)
    {
        _outline.Opacity=1;
        base.OnPreviewMouseLeftButtonUp(e);
    }
}

internal sealed class FlowScroll:ScrollViewer
{
    private static readonly DependencyProperty PositionProperty=DependencyProperty.Register("Position",typeof(double),typeof(FlowScroll),
        new PropertyMetadata(0d,(s,e)=>((FlowScroll)s).ScrollToVerticalOffset((double)e.NewValue)));
    private double _target;
    private long _stamp;
    internal FlowScroll()
    {
        VerticalScrollBarVisibility=ScrollBarVisibility.Auto;HorizontalScrollBarVisibility=ScrollBarVisibility.Disabled;
        PanningMode=PanningMode.VerticalOnly;Focusable=false;CanContentScroll=false;
    }
    internal void Jump(double y)
    {
        _stamp=0;
        BeginAnimation(PositionProperty,null);
        ScrollToVerticalOffset(y);
    }
    protected override void OnMouseWheel(MouseWheelEventArgs e)
    {
        if(!Ui.Motion) {base.OnMouseWheel(e);return;}
        var now=Environment.TickCount64;
        _target=Math.Clamp((now-_stamp<180?_target:VerticalOffset)-e.Delta*.63,0,ScrollableHeight);
        _stamp=now;
        BeginAnimation(PositionProperty,new DoubleAnimation(VerticalOffset,_target,TimeSpan.FromMilliseconds(165)){
            EasingFunction=new CubicEase{EasingMode=EasingMode.EaseOut}});
        e.Handled=true;
    }
}
