using System.IO;
using System.Net;
using System.Net.Http;
using System.Security.Cryptography;
using System.Text;
using System.Windows.Media.Imaging;
namespace DiscordViewer;
internal sealed class MediaCache:IDisposable
{
    internal const long Limit=64L*1024*1024;
    private readonly string _folder;
    private readonly SemaphoreSlim _queue=new(3);
    private readonly HttpClient _http=new(new HttpClientHandler{AllowAutoRedirect=false}){Timeout=TimeSpan.FromSeconds(10)};
    internal MediaCache(string folder){_folder=Path.GetFullPath(folder);Directory.CreateDirectory(_folder);}
    internal long Size=>Directory.EnumerateFiles(_folder,"*.cache").Select(p=>new FileInfo(p).Length).Sum();
    internal void Clear()
    {
        foreach(var path in Directory.EnumerateFiles(_folder,"*.cache"))try{File.Delete(path);}catch(IOException){}
    }
    private void Trim()
    {
        var files=new DirectoryInfo(_folder).GetFiles("*.cache").OrderBy(f=>f.LastWriteTimeUtc).ToList();
        long total=files.Sum(f=>f.Length);
        foreach(var f in files)
        {
            if(total<=Limit)break;
            try{f.Delete();total-=f.Length;}catch(IOException){}
        }
    }
    internal async Task<BitmapSource?> GetAsync(string value,CancellationToken cancel,int decodeWidth=800)
    {
        var uri=MediaIdentity.Preview(value);
        if(uri==null)return null;
        await _queue.WaitAsync(cancel);
        try
        {
            var key=Convert.ToHexString(SHA256.HashData(Encoding.UTF8.GetBytes(value)));
            var file=Path.Combine(_folder,key+".cache");
            byte[]? bytes=null;
            if(File.Exists(file))
                try{bytes=ProtectedData.Unprotect(await File.ReadAllBytesAsync(file,cancel),null,DataProtectionScope.CurrentUser);}
                catch(Exception e) when(e is IOException or CryptographicException){try{File.Delete(file);}catch(IOException){}}
            if(bytes==null)
            {
                for(int redirects=0;redirects<4;redirects++)
                {
                    if(!MediaIdentity.Allowed(uri))return null;
                    using var response=await _http.GetAsync(uri,HttpCompletionOption.ResponseHeadersRead,cancel);
                    if((int)response.StatusCode is >=300 and <400 && response.Headers.Location is {} next)
                    {uri=next.IsAbsoluteUri?next:new Uri(uri,next);continue;}
                    if(!response.IsSuccessStatusCode || response.Content.Headers.ContentType?.MediaType?.StartsWith("image/",StringComparison.Ordinal)!=true ||
                        response.Content.Headers.ContentLength>6*1024*1024)return null;
                    using var stream=await response.Content.ReadAsStreamAsync(cancel);
                    using var memory=new MemoryStream();
                    byte[] buffer=new byte[32768];
                    int read;
                    while((read=await stream.ReadAsync(buffer,cancel))>0)
                    {
                        if(memory.Length+read>6*1024*1024)return null;
                        memory.Write(buffer,0,read);
                    }
                    bytes=memory.ToArray();break;
                }
                if(bytes==null)return null;
            }
            var image=await Task.Run(()=>Decode(bytes,Math.Clamp(decodeWidth,64,4096)),cancel);
            if(image==null)return null;
            if(!File.Exists(file))
            {
                var encrypted=ProtectedData.Protect(bytes,null,DataProtectionScope.CurrentUser);
                await File.WriteAllBytesAsync(file,encrypted,cancel);Trim();
            }
            return image;
        }
        catch(Exception e) when(e is IOException or HttpRequestException or TaskCanceledException or NotSupportedException or UnauthorizedAccessException or FormatException or ObjectDisposedException or System.Runtime.InteropServices.COMException)
        {return null;}
        finally{_queue.Release();}
    }
    private static BitmapSource? Decode(byte[] bytes,int width)
    {
        using var input=new MemoryStream(bytes,false);
        var decoder=BitmapDecoder.Create(input,BitmapCreateOptions.DelayCreation,BitmapCacheOption.None);
        if(decoder.Frames.Count==0)return null;
        var frame=decoder.Frames[0];
        if(frame.PixelWidth>8192 || frame.PixelHeight>8192 || (long)frame.PixelWidth*frame.PixelHeight>20_000_000)return null;
        input.Position=0;
        var image=new BitmapImage();
        image.BeginInit();image.StreamSource=input;image.CacheOption=BitmapCacheOption.OnLoad;image.DecodePixelWidth=Math.Min(width,frame.PixelWidth);image.EndInit();
        image.Freeze();return image;
    }
    public void Dispose()=>_http.Dispose();
}
