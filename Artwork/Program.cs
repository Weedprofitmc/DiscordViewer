using DiscordViewer;
using System.IO;
using System.Windows.Media;
using System.Windows.Media.Imaging;

static byte[] Png(BitmapSource sprite,int size = 0)
{
    if (size>0)
    {
        int pad = size / 18;
        var pixels = new uint[sprite.PixelWidth*sprite.PixelHeight];
        sprite.CopyPixels(pixels, sprite.PixelWidth*4,0);
        var dest = new uint[size*size];
        for(int y=pad;y<size-pad;y++)
            for(int x=0;x<size;x++)
                dest[size*y+x]=pixels[(int)((y-pad+.5)*sprite.PixelHeight/(size-pad*2))*sprite.PixelWidth+(int)((x+.5)*sprite.PixelWidth/size)];
        sprite = BitmapSource.Create(size,size,96,96,PixelFormats.Bgra32,null,dest,size*4);
    }
    var png=new PngBitmapEncoder();
    png.Frames.Add(BitmapFrame.Create(sprite));
    using var ms=new MemoryStream();
    png.Save(ms);
    return ms.ToArray();
}
var sizes = new int[] {16,20,24,32,36,40,48,64,96,128,256};
var imgs=sizes.Select(n=>Png(PixelArt.Face(),n)).ToArray();
Directory.CreateDirectory("App");
using var writer = new BinaryWriter(File.Create("App/Viewer.ico"));
writer.Write((ushort)0); writer.Write((ushort)1); writer.Write((ushort)sizes.Length);
int offset=6+sizes.Length*16;
for(int i=0;i<sizes.Length;i++)
{
    int n=sizes[i];
    writer.Write((byte)n); writer.Write((byte)n);
    writer.Write((ushort)0);
    writer.Write((ushort)1);writer.Write((ushort)32);
    writer.Write(imgs[i].Length);writer.Write(offset);
    offset+=imgs[i].Length;
}
foreach(var img in imgs) writer.Write(img);
