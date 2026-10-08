using System;
using System.IO;
using System.IO.Pipes;
using System.Text;
using System.Text.Json;
using System.Threading;
using System.Threading.Tasks;
using AgyPet.Models;

namespace AgyPet.Ipc;

public static class NamedPipeClient
{
    public static async Task<bool> SendFireAndForgetAsync(IpcMessage msg, int timeoutMs = 150)
    {
        try
        {
            using var cts = new CancellationTokenSource(timeoutMs);
            await using var client = new NamedPipeClientStream(".", NamedPipeConfig.PipeName, PipeDirection.Out, PipeOptions.Asynchronous);
            await client.ConnectAsync(timeoutMs, cts.Token);
            await using var writer = new StreamWriter(client, Encoding.UTF8, leaveOpen: true);
            var json = JsonSerializer.Serialize(msg);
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

    public static async Task<ApprovalDecision> RequestApprovalAsync(IpcMessage msg, int connectTimeoutMs = 250, int waitTimeoutMinutes = 10)
    {
        try
        {
            using var connectCts = new CancellationTokenSource(connectTimeoutMs);
            await using var client = new NamedPipeClientStream(".", NamedPipeConfig.PipeName, PipeDirection.InOut, PipeOptions.Asynchronous);
            await client.ConnectAsync(connectTimeoutMs, connectCts.Token);

            await using var writer = new StreamWriter(client, Encoding.UTF8, leaveOpen: true);
            var json = JsonSerializer.Serialize(msg);
            await writer.WriteLineAsync(json);
            await writer.FlushAsync();

            using var waitCts = new CancellationTokenSource(TimeSpan.FromMinutes(waitTimeoutMinutes));
            using var reader = new StreamReader(client, Encoding.UTF8, leaveOpen: true);
            var responseLine = await reader.ReadLineAsync(waitCts.Token);

            if (!string.IsNullOrWhiteSpace(responseLine))
            {
                var decision = JsonSerializer.Deserialize<ApprovalDecision>(responseLine);
                if (decision != null) return decision;
            }
        }
        catch
        {
            // Fallback to "ask" so standard IDE dialog handles it smoothly
        }

        return new ApprovalDecision
        {
            Id = msg.Id,
            Decision = "ask",
            Reason = "Pet companion offline or not responding, falling back to IDE prompt."
        };
    }
}
