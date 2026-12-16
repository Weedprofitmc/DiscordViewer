using System.Windows.Media;
using System.Windows.Media.Imaging;

namespace DiscordViewer;

/// <summary>Original sprite. Integer coordinates keep the silhouette sharp on the native pixel grid.</summary>
internal sealed class PixelArt(int width, int height)
{
    private readonly uint[] pixels = new uint[width * height];
    private const uint Ink=0xFF0B0B11, Deep=0xFF191923, Coal=0xFF262630, Fur=0xFF393948, Shine=0xFF585569;
    private const uint Cream=0xFFFFE5BF, Pink=0xFFFF826B, Rose=0xFFBE5654, Brick=0xFF733C43, Peony=0xFFFFB68C;
    private const uint Sand=0xFFD8BCA2, Wood=0xFF977872, Slate=0xFF685A60, Mint=0xFF7FDDC2;

    void R(uint col, int x, int y, int w=1, int h=1)
    {
        for(int b=Math.Max(0,y);b<Math.Min(height,y+h);b++)
            for(int a=Math.Max(0,x);a<Math.Min(width,x+w);a++) pixels[b*width+a]=col;
    }
    void Box(uint col,int x,int y,int w,int h,int corner=1)
    {
        for(int i=0;i<h;i++)
        {
            int k=Math.Max(0,corner-Math.Min(i,h-1-i));
            R(col,x+k,y+i,w-k*2);
        }
    }
    void Path(uint col,int w,params (int x,int y)[] points)
    {
        for (int i=1;i<points.Length;i++)
        {
            (int x,int y)=points[i-1];
            var end=points[i];
            int a=Math.Abs(end.x-x),b=-Math.Abs(end.y-y),dx=x<end.x?1:-1,dy=y<end.y?1:-1,err=a+b;
            while(true)
            {
                R(col,x-w/2,y-w/2,w,w);
                if (x==end.x && y==end.y) break;
                int e=err*2;
                if(e>=b){err+=b; x+=dx;}
                if(e<=a){err+=a; y+=dy;}
            }
        }
    }
    void Spark(int x,int y,uint color,int n=2)
    {
        R(color,x-n,y,1+2*n);R(color,x,y-n,1,1+2*n);
        if(n>2) R(color,x-1,y-1,3,3);
        if(n>1) R(Cream,x,y);
    }

    private void Head(int x,int y,bool blink,int gaze)
    {
        // Headphone band and two pointed ears.
        Box(Ink,x+2,y,30,22,7); Box(Pink,x+3,y+1,28,21,6);
        Box(Brick,x+4,y+3,26,19,6);Box(Deep,x+5,y+4,24,17,6);
        R(Peony,x+10,y+1,11);
        for(int i=0;i<11;i++)
        {
            R(Ink,x+5-i/5,y+2+i,2+i+i/5);
            R(Ink,x+27-i,y+2+i,2+i+i/5);
        }
        for(int i=0;i<9;i++)
        {
            R(Fur,x+6-i/5,y+3+i,1+i+i/5);
            R(Fur,x+27-i,y+3+i,1+i+i/5);
        }
        for(int i=0;i<5;i++)
        {
            R(Rose,x+7,y+6+i,1+i);
            R(Rose,x+26-i,y+6+i,1+i);
        }
        Box(Ink,x+3,y+8,28,21,5);
        Box(Fur,x+4,y+9,26,19,5);
        Box(Coal,x+5,y+11,25,17,5);
        Box(Deep,x+6,y+14,24,13,4);
        R(Shine,x+13,y+9,8); R(Fur,x+14,y+11,2,2); R(Fur,x+18,y+11,2,3);
        R(Fur,x+22,y+11,2,2);
        // Right headphone behind the cheek.
        Box(Ink,x+29,y+12,5,12,2);Box(Rose,x+30,y+13,3,10);
        R(Pink,x+31,y+14,1,6);
        for(int e=0;e<2;e++)
        {
            int ex=x+11+e*11;
            if(blink)
            {
                R(Cream,ex,y+19,5); R(Sand,ex+1,y+18,3);
            }
            else
            {
                Box(Cream,ex,y+15,6,7,1);
                R(Peony,ex+1,y+21,4);
                int ix=ex+2+gaze;
                R(Ink,ix,y+16,2,5);
                R(0xFFFFFFFF,ix,y+16);
            }
            R(Brick,ex,y+23,3);
        }
        R(Pink,x+18,y+21,2); R(Sand,x+17,y+23,1); R(Sand,x+20,y+23);
        R(Shine,x+9,y+22,2); R(Shine,x+28,y+22,3);
        R(Fur,x+26,y+24,4);
        // Left ear cup.
        Box(Ink,x,y+12,9,13,2);Box(Brick,x+1,y+13,7,11,2);
        Box(Pink,x+1,y+13,6,10,2);R(Peony,x+2,y+14,2); R(Rose,x+2,y+21,4);
        R(Peony,x+1,y+15,1,4); R(Brick,x+3,y+16,2,4);R(Peony,x+3,y+16,2,2);
    }

    private void Monitor(bool light)
    {
        Box(Ink,61,17,36,29,2);Box(Slate,62,18,34,27,2);
        R(Wood,63,18,31,2);R(Wood,94,20,2,22);
        Box(Sand,61,17,30,27,2);R(Cream,63,17,26);R(Cream,61,19,1,22);
        Box(Wood,63,19,26,20,2); Box(Ink,64,20,24,18,2);
        Box(0xFF233036,65,21,22,16,2);
        for(int i=0;i<7;i++) R(0xFF28373B,66,22+i*2,20);
        R(Shine,67,22,4);R(Shine,66,23,1,3);
        // Pixel magnifying glass in the CRT.
        Box(Pink,71,23,9,9,2);Box(0xFF2D343B,73,25,5,5,1);
        R(Peony,73,23,5);R(Cream,74,25,2); R(Peony,71,25,1,3);
        Path(Pink,2,(79,31),(83,35));R(Peony,80,31);R(Rose,82,35);
        R(Wood,64,41,9);R(Slate,64,40,9);
        R(Slate,81,40,3,2);R(Fur,86,40,2,2);R(light?Mint:0xFF4F917F,86,40,2);
        for(int i=0;i<3;i++) R(Slate,91+i*2,22,1,6);
        R(Deep,62,44,31);R(Slate,69,45,17,3);R(Wood,70,45,15);
        Box(Ink,65,47,25,4);R(Wood,66,48,22,2);R(Sand,67,48,19);
    }

    internal static BitmapSource Scene(int frame)
    {
        var p = new PixelArt(108,58);
        bool blink = frame is 9 or 39;
        int tail = (frame % 12) switch { 0 or 1 or 11=>-1, 5 or 6 or 7=>1, _=>0 };
        p.R(Deep,4,50,100,2); p.R(Slate,9,49,89); p.R(Wood,18,49,62);
        p.R(0xFF36303A,13,52,84);p.R(0xFF36303A,22,54,10);p.R(0xFF36303A,76,54,13);
        p.Spark(13,20,frame%12<6?Pink:Peony,frame%12<6?2:1);
        p.Spark(87,8,Sand,frame%16<8?1:2);
        p.Spark(101,35,Brick,1);p.R(Brick,18,11,2,2);p.R(Shine,96,13);
        p.R(Shine,8,26);p.R(Wood,70,10,2);p.R(Shine,67,6);
        // The cat sits to the left of the display.
        p.Path(Ink,7,(32,46),(17,46),(13,42),(13,37),(10+tail,34),(8+tail,34));
        p.Path(Fur,5,(32,46),(17,46),(13,42),(13,37),(10+tail,34),(8+tail,34));
        p.Path(Coal,3,(32,47),(17,47),(13,43),(13,37),(10+tail,35),(8+tail,35));
        p.R(Shine,8+tail,32,3);p.R(Deep,11,38,5,2);p.R(Deep,15,44,2,4);
        p.Box(Ink,22,31,31,19,5);p.Box(Fur,23,32,29,17,5);
        p.Box(Coal,25,33,27,16,4);p.Box(Deep,31,32,21,16,4);
        p.R(Shine,23,39,1,5);p.R(Deep,24,39,4,2);p.R(Deep,24,43,3);
        p.Box(Shine,37,35,10,13,3);p.Box(Sand,39,36,8,10,2);
        p.Head(22,5,blink,frame is >=25 and <31 ? -1 : 1);
        p.Path(Ink,2,(26,28),(26,36),(29,39),(33,39),(37,35));
        p.Path(Rose,1,(25,28),(25,36),(28,39),(32,39),(36,35));
        p.Box(Ink,35,34,6,4);p.R(Pink,36,35,4,2);
        p.Monitor(frame%8!=0);
        // Keys and paws in front.
        p.Box(Ink,40,44,28,7);p.Box(Wood,41,45,25,5);p.R(Sand,42,45,23,3);
        for(int i=0;i<6;i++) p.R(Slate,44+i*4,46,3);
        p.R(Cream,42,48,23);
        p.Box(Ink,30,43,12,8,3);p.Box(Fur,31,44,10,6,2);
        p.R(Shine,34,44,4);p.R(Deep,34,48,1,2);p.R(Deep,37,48,1,2);
        int paw = frame%12==2 ? -1 : 0;
        p.Box(Ink,47,41+paw,10,7,2);p.Box(Fur,48,42+paw,8,5,2);p.R(Shine,49,42+paw,5);
        p.R(Deep,51,45+paw,1,2);p.R(Deep,54,45+paw,1,2);
        return p.Bitmap();
    }

    internal static BitmapSource Face()
    {
        var p = new PixelArt(36,32);
        p.Head(1,1,false,0);
        return p.Bitmap();
    }

    private BitmapSource Bitmap()
    {
        var src = BitmapSource.Create(width,height,96,96,PixelFormats.Bgra32,null,pixels,width*4);
        src.Freeze();
        return src;
    }
}
