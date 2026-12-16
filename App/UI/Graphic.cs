using System.Windows;
using System.Windows.Controls;
using System.Windows.Media;
using System.Windows.Media.Imaging;
using System.Windows.Shapes;
using System.Windows.Threading;
using ShapePath = System.Windows.Shapes.Path;

namespace DiscordViewer;

internal enum Glyph
{
    Add, New, Chat, Search, Channels, Dots, Close, Minimize, Maximize, Restore, Archive, Unarchive,
    Trash, Edit, Clipboard, Copy, Save, Send, External, Go, Back, Check, Clock, Stop, Gear, Help,
    Crosshair, Signal, Plug, Rotate, Layer, Alert, Shield, Select, Home, Expand, Pin, Discord, At, Key, Menu
}

internal static class Graphic
{
    private static readonly Dictionary<Glyph,Geometry> Cache=[];
    private static string Points(Glyph what) => what switch
    {
        Glyph.Add => "M5 12H19 M12 5V19",
        Glyph.New => "M12 4H6Q3 4 3 7V18Q3 21 6 21H17Q20 21 20 18V12 M10 14L11 10L18 3Q19 2 20 3L21 4Q22 5 21 6L14 13Z",
        Glyph.Chat => "M3 8Q3 4 7 4H17Q21 4 21 8V13.5Q21 17.5 17 17.5H10L5 21V17.1Q3 16 3 13Z",
        Glyph.Search => "M17 10.5A6.75 6.75 0 1 1 3.5 10.5A6.75 6.75 0 1 1 17 10.5 M15.7 15.6L21 21",
        Glyph.Channels => "M4 5H20Q21 5 21 7V17Q21 19 19 19H5Q3 19 3 17V7Q3 5 4 5ZM9 5V19 M5.5 8.5H6.5 M5.5 11.5H6.5",
        Glyph.Dots => "M4 12A1.65 1.65 0 1 0 7.3 12A1.65 1.65 0 1 0 4 12 M10.35 12A1.65 1.65 0 1 0 13.65 12A1.65 1.65 0 1 0 10.35 12M16.7 12A1.65 1.65 0 1 0 20 12A1.65 1.65 0 1 0 16.7 12",
        Glyph.Close => "M5 5L19 19M19 5L5 19",
        Glyph.Minimize => "M4 12H20",
        Glyph.Maximize => "M5 5H19V19H5Z",
        Glyph.Restore => "M4 9H15V20H4Z M8 6V4H20V16H18",
        Glyph.Archive => "M3 4.5H21V9H3ZM5 9V18A2 2 0 0 0 7 20H17A2 2 0 0 0 19 18V9 M10 13H14",
        Glyph.Unarchive => "M3 4H21V8H3ZM5 8V18A2 2 0 0 0 7 20H17A2 2 0 0 0 19 18V8 M12 17V11.5 M9 14.5L12 11.5L15 14.5",
        Glyph.Trash => "M3 6H21 M9 6V4Q9 3 10 3H14Q15 3 15 4V6 M6 6L7 19Q7 21 9 21H15Q17 21 17 19L18 6 M10 10V17 M14 10V17",
        Glyph.Edit => "M4 16L16.5 3.5Q17.5 2.5 18.5 3.5L20.5 5.5Q21.5 6.5 20.5 7.5L8 20L3 21ZM14 6L18 10",
        Glyph.Clipboard => "M8 5H6Q4 5 4 7V19Q4 21 6 21H18Q20 21 20 19V7Q20 5 18 5H16 M8 4Q8 3 9 3H15Q16 3 16 4V7H8Z M8 12H16 M8 16H13",
        Glyph.Copy => "M9 8H18Q21 8 21 11V18Q21 21 18 21H11Q8 21 8 18V10Q8 8 9 8ZM15 5V4Q15 3 13 3H6Q3 3 3 6V13Q3 15 5 15",
        Glyph.Save => "M12 3V15M7 10L12 15L17 10 M4 15V18Q4 20 6 20H18Q20 20 20 18V15",
        Glyph.Send => "M12 20V4M5 11L12 4L19 11",
        Glyph.External => "M10 5H6Q4 5 4 7V18Q4 20 6 20H17Q19 20 19 18V14 M13 4H20V11 M10 14L20 4",
        Glyph.Go => "M9 5L16 12L9 19",
        Glyph.Back => "M20 12H4 M10 6L4 12L10 18",
        Glyph.Check => "M4 12L9.5 17.5L20 6.5",
        Glyph.Clock => "M21 12A9 9 0 1 1 3 12A9 9 0 0 1 21 12ZM12 7V12L15 14",
        Glyph.Stop => "M6 5H18Q19 5 19 6V18Q19 19 18 19H6Q5 19 5 18V6Q5 5 6 5Z",
        Glyph.Gear => "M10 3H14L14.8 5.3L16.8 6.4L19.2 6L21 9.2L19.4 11V13L21 14.8L19.2 18L16.8 17.6L14.8 18.7L14 21H10L9.2 18.7L7.2 17.6L4.8 18L3 14.8L4.6 13V11L3 9.2L4.8 6L7.2 6.4L9.2 5.3ZM15.2 12A3.2 3.2 0 1 0 8.8 12A3.2 3.2 0 1 0 15.2 12",
        Glyph.Help => "M21 12A9 9 0 1 1 3 12A9 9 0 0 1 21 12ZM9.3 9A2.8 2.8 0 1 1 13.7 11.3Q12 12.4 12 13.6 M12 16.5V16.6",
        Glyph.Crosshair => "M20 12A8 8 0 1 1 4 12A8 8 0 0 1 20 12ZM12 1V6 M12 18V23 M1 12H6M18 12H23 M14.3 12A2.3 2.3 0 1 1 9.7 12A2.3 2.3 0 0 1 14.3 12Z",
        Glyph.Signal => "M14.5 12A2.5 2.5 0 1 1 9.5 12A2.5 2.5 0 0 1 14.5 12 M7 7A7 7 0 0 0 7 17 M17 7A7 7 0 0 1 17 17 M4 4A11 11 0 0 0 4 20M20 4A11 11 0 0 1 20 20",
        Glyph.Plug => "M7 3V8M17 3V8M5 8H19V11Q19 17 13 17H11Q5 17 5 11ZM12 17V21",
        Glyph.Rotate => "M20.5 10Q19 4 12 4A8 8 0 1 0 19.5 16M20.5 4V10H14.5",
        Glyph.Layer => "M3 8L12 3L21 8L12 13Z M3 12L12 17L21 12 M3 16L12 21L21 16",
        Glyph.Alert => "M12 4L22 20H2ZM12 10V13M12 16.5V16.6",
        Glyph.Shield => "M12 2L20 5V11Q20 18 12 22Q4 18 4 11V5Z M8 12L11 15L16 9",
        Glyph.Select => "M6 10L12 16L18 10",
        Glyph.Home => "M3 11L12 3L21 11M5 9V20H10V14H14V20H19V9",
        Glyph.Expand => "M3 9V4H8M16 4H21V9M3 15V20H8M16 20H21V15",
        Glyph.Pin => "M8 4H16M9 5V10L6 14H18L15 10V5M12 14V21",
        Glyph.Discord => "M7 8.5H17Q20 8.5 21 13L22 17Q21 21 18 19L15 16H9L6 19Q3 21 2 17L3 13Q4 8.5 7 8.5Z M6 12.5H10 M8 10.5V14.5 M15.5 13.7L15.6 13.7M18 11.5L18.1 11.5M12 8.5V5.5Q12 4 14 4",
        Glyph.At => "M16 12A4 4 0 1 1 8 12A4 4 0 0 1 16 12 M16 8V14Q16 17 19 16Q21 15 21 12A9 9 0 1 0 16 20",
        Glyph.Key => "M21 8A5 5 0 1 1 11 8A5 5 0 0 1 21 8ZM12 12L4 20M5 19L3 17M8 16L6 14",
        _ => "M4 6H20M4 12H20M4 18H20"
    };

    internal static Viewbox Icon(Glyph g, Brush color, double size=18, double weight=1.75)
    {
        if (!Cache.TryGetValue(g, out var geo))
        {
            geo=Geometry.Parse(Points(g));
            geo.Freeze();
            Cache[g]=geo;
        }
        var bold = g is Glyph.Dots or Glyph.Stop;
        var path = new ShapePath { Data=geo, Stroke=bold?null:color, Fill=bold?color:null, StrokeThickness=weight,
            StrokeStartLineCap=PenLineCap.Round,StrokeEndLineCap=PenLineCap.Round,StrokeLineJoin=PenLineJoin.Round,
            SnapsToDevicePixels=false, UseLayoutRounding=false };
        var body = new Grid {Width=24,Height=24,Children={path},UseLayoutRounding=false};
        return new Viewbox {Width=size,Height=size,Child=body,VerticalAlignment=VerticalAlignment.Center,IsHitTestVisible=false,
            RenderTransformOrigin=new Point(.5,.5),UseLayoutRounding=false };
    }

    private static BitmapSource? _face;
    internal static Image Face(double size=32)
    {
        var image=new Image{ Width=size,Height=size*32/36,Source=_face??=PixelArt.Face(), Stretch=Stretch.Fill,
            VerticalAlignment=VerticalAlignment.Center,SnapsToDevicePixels=true };
        RenderOptions.SetBitmapScalingMode(image,BitmapScalingMode.NearestNeighbor);
        return image;
    }
}

internal sealed class Mascot : Image
{
    private static readonly Dictionary<int,BitmapSource> Frames=[];
    private readonly DispatcherTimer _timer = new() { Interval=TimeSpan.FromMilliseconds(145) };
    private int _frame;
    internal Mascot()
    {
        Width=270; Height=145; Stretch=Stretch.Fill; IsHitTestVisible=false;
        RenderOptions.SetBitmapScalingMode(this, BitmapScalingMode.NearestNeighbor);
        ShowFrame();
        _timer.Tick+=(_,_)=> { if (Ui.Motion && IsVisible && Window.GetWindow(this)?.WindowState!=WindowState.Minimized) { _frame=(_frame+1)%48; ShowFrame(); } };
        Loaded+=(_,_)=>_timer.Start();
        Unloaded+=(_,_)=>_timer.Stop();
    }
    private void ShowFrame()
    {
        if (!Frames.TryGetValue(_frame,out var frame)) Frames[_frame]=frame=PixelArt.Scene(_frame);
        Source=frame;
    }
}
