using System.Buffers.Binary;
using System.IO;
using System.IO.Pipes;
using System.Runtime.InteropServices;
using System.Text.Json;

namespace DiscordViewer;

internal sealed record ClientState(bool Running, string? Name = null, string? Error = null)
{
    internal string Title => Name == null ? "Discord" : "@" + Name;
    internal string Description => Error ?? (Name != null ? "Подключено" : Running ? "Клиент запущен" : "Клиент закрыт");
}

/// <summary>Local HANDSHAKE / READY only. No account automation, OAuth scopes or voice access.</summary>
internal sealed class DiscordLink : IDisposable
{
    private CancellationTokenSource? _run;
    internal ClientState Current {get; private set;} = new(false);
    internal event Action<ClientState>? Changed;
    [DllImport("kernel32.dll", EntryPoint = "WaitNamedPipeW", CharSet = CharSet.Unicode, SetLastError = true)]
    private static extern bool WaitNamedPipe(string path, uint timeout);

    private static string? LocalPipe()
    {
        for(int i=0; i<10; i++)
        {
            string name = "discord-ipc-" + i;
            if (WaitNamedPipe(@"\\.\pipe\" + name, 5)) return name;
        }
        return null;
    }

    private void Show(ClientState s, CancellationToken token)
    {
        if (token.IsCancellationRequested || s == Current) return;
        Current = s;
        Changed?.Invoke(Current);
    }

    internal void Start(string clientId)
    {
        Dispose();
        _run = new();
        _ = MonitorAsync(clientId, _run.Token);
    }

    private async Task MonitorAsync(string clientId, CancellationToken stop)
    {
        try
        {
            while (!stop.IsCancellationRequested)
            {
                var name = await Task.Run(LocalPipe, stop);
                if (name == null || !Query.IsId(clientId)) Show(new(name != null), stop);
                else
                {
                    try
                    {
                        using var channel = new NamedPipeClientStream(".",name,PipeDirection.InOut,PipeOptions.Asynchronous,
                            System.Security.Principal.TokenImpersonationLevel.Identification);
                        using var initial = CancellationTokenSource.CreateLinkedTokenSource(stop);
                        initial.CancelAfter(TimeSpan.FromSeconds(6));
                        await channel.ConnectAsync(1000, initial.Token);
                        await WriteAsync(channel, 0, JsonSerializer.SerializeToUtf8Bytes(new { v = 1, client_id = clientId }), initial.Token);
                        bool ready = false;
                        while (!stop.IsCancellationRequested)
                        {
                            var (op, content) = await FrameAsync(channel, ready ? stop : initial.Token);
                            if (op == 3) { await WriteAsync(channel,4,content,stop); continue; }
                            if (op == 2) throw new InvalidDataException();
                            if (op != 1) continue;
                            var account = ReadAccount(content);
                            if (account == null) continue;
                            ready = true;
                            Show(new(true,account), stop);
                        }
                    }
                    catch (Exception e) when (e is IOException or TimeoutException or OperationCanceledException or UnauthorizedAccessException or JsonException or InvalidDataException)
                    {
                        Show(new(true,null,e is InvalidDataException ? "Проверьте Application ID" : "Нет соединения"), stop);
                    }
                }
                await Task.Delay(TimeSpan.FromSeconds(Current.Error == null ? 6 : 25),stop);
            }
        }
        catch (OperationCanceledException) { }
    }

    internal static string? ReadAccount(byte[] data)
    {
        using var doc = JsonDocument.Parse(data, new JsonDocumentOptions { MaxDepth = 16 });
        var root = doc.RootElement;
        if (root.ValueKind != JsonValueKind.Object || !root.TryGetProperty("evt",out var evt)) return null;
        if (evt.ValueKind != JsonValueKind.String) return null;
        if (evt.GetString() == "ERROR") throw new InvalidDataException();
        if (evt.GetString() is not ("READY" or "CURRENT_USER_UPDATE") ||
            !root.TryGetProperty("data", out var body) || body.ValueKind != JsonValueKind.Object) return null;
        if (body.TryGetProperty("user",out var user)) body = user;
        if (body.ValueKind != JsonValueKind.Object || !body.TryGetProperty("username",out var username) || username.ValueKind != JsonValueKind.String) return null;
        var name = username.GetString();
        return name is {Length: > 0 and <= 48} && !name.Any(char.IsControl) ? name : null;
    }

    internal static async Task<(int, byte[])> FrameAsync(Stream stream, CancellationToken token)
    {
        byte[] head = new byte[8];
        await stream.ReadExactlyAsync(head, token);
        int opcode = BinaryPrimitives.ReadInt32LittleEndian(head);
        int length = BinaryPrimitives.ReadInt32LittleEndian(head.AsSpan(4));
        if (length is < 0 or > 131072) throw new InvalidDataException();
        byte[] data = new byte[length];
        await stream.ReadExactlyAsync(data, token);
        return (opcode,data);
    }

    internal static async Task WriteAsync(Stream stream, int opcode, byte[] data, CancellationToken token)
    {
        var frame = new byte[8 + data.Length];
        BinaryPrimitives.WriteInt32LittleEndian(frame,opcode);
        BinaryPrimitives.WriteInt32LittleEndian(frame.AsSpan(4),data.Length);
        data.CopyTo(frame,8);
        await stream.WriteAsync(frame,token);
        await stream.FlushAsync(token);
    }

    public void Dispose()
    {
        _run?.Cancel();
        _run?.Dispose();
        _run = null;
    }
}
