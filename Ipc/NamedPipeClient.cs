using System;
using System.IO;
using System.IO.Pipes;
using System.Text;
using System.Text.Json;
using System.Threading;
using System.Threading.Tasks;
using AgyPet.Hook;
using AgyPet.Models;

namespace AgyPet.Ipc;

public static class NamedPipeClient
{
    public static async Task<bool> SendFireAndForgetAsync(IpcMessage msg, int timeoutMs = 150)
    {
        try
        {
            using var cts = new CancellationTokenSource(timeoutMs);
            await using var client = new NamedPipeClientStream(".", NamedPipeConfig.PipeName, PipeDirection.Out, PipeOptions.Asynchronous | PipeOptions.CurrentUserOnly);
            await client.ConnectAsync(timeoutMs, cts.Token);
            await using var writer = new StreamWriter(client, Encoding.UTF8, leaveOpen: true);
            var json = JsonSerializer.Serialize(msg, HookJsonContext.Default.IpcMessage);
            await writer.WriteLineAsync(json);
            await writer.FlushAsync(cts.Token);
            return true;
        }
        catch
        {
            // Server not running or timed out; safe fire-and-forget
            return false;
        }
    }

}
