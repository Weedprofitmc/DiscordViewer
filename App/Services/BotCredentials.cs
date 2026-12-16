using System.IO;
using System.Security.Cryptography;
using System.Text;
namespace DiscordViewer;
internal sealed class BotCredentials(string folder)
{
    private readonly string _file=Path.Combine(folder,"bot-token.dat");
    private static readonly byte[] Entropy=Encoding.UTF8.GetBytes("DiscordViewer / bot credential / v1");
    internal string? Read()
    {
        if(!File.Exists(_file))return null;
        byte[] raw=ProtectedData.Unprotect(File.ReadAllBytes(_file),Entropy,DataProtectionScope.CurrentUser);
        try{return Encoding.UTF8.GetString(raw);}finally{CryptographicOperations.ZeroMemory(raw);}
    }
    internal void Save(string token)
    {
        byte[] raw=Encoding.UTF8.GetBytes(token);
        try
        {
            Directory.CreateDirectory(Path.GetDirectoryName(_file)!);
            string temp=_file+"."+Guid.NewGuid().ToString("N")+".tmp";
            try{File.WriteAllBytes(temp,ProtectedData.Protect(raw,Entropy,DataProtectionScope.CurrentUser));File.Move(temp,_file,true);}
            finally{if(File.Exists(temp))File.Delete(temp);}
        }
        finally{CryptographicOperations.ZeroMemory(raw);}
    }
    internal void Remove(){if(File.Exists(_file))File.Delete(_file);}
}
