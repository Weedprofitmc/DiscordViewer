using Microsoft.Web.WebView2.Core;
using System.IO;
namespace DiscordViewer;
internal static class WebEnvironmentPool
{
    private static readonly Dictionary<string,Task<CoreWebView2Environment>> Environments=new(StringComparer.OrdinalIgnoreCase);
    internal static async Task<CoreWebView2Environment> GetAsync(string folder)
    {
        folder=Path.GetFullPath(folder);
        Task<CoreWebView2Environment> task;
        lock(Environments)
        {
            if(!Environments.TryGetValue(folder,out task!))
                Environments[folder]=task=CoreWebView2Environment.CreateAsync(null,folder);
        }
        try{return await task;}
        catch{Forget(folder);throw;}
    }
    internal static void Forget(string folder)
    {
        lock(Environments)Environments.Remove(Path.GetFullPath(folder));
    }
}
