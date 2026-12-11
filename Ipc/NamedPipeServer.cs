using System;
using System.IO;
using System.IO.Pipes;
using System.Text;
using System.Text.Json;
using System.Threading;
using System.Threading.Tasks;
using AgyPet.Hook;
using AgyPet.Models;
using AgyPet.State;

namespace AgyPet.Ipc;

public class NamedPipeServer : IDisposable
{
    private readonly CancellationTokenSource _cts = new();

    public void Start()
    {
        _ = Task.Run(ListenLoopAsync);
    }

    private async Task ListenLoopAsync()
    {
        while (!_cts.Token.IsCancellationRequested)
        {
            try
            {
                var pipeServer = new NamedPipeServerStream(
                    NamedPipeConfig.PipeName,
                    PipeDirection.InOut,
                    NamedPipeServerStream.MaxAllowedServerInstances,
                    PipeTransmissionMode.Byte,
                    PipeOptions.Asynchronous | PipeOptions.CurrentUserOnly);

                await pipeServer.WaitForConnectionAsync(_cts.Token);
                _ = Task.Run(() => HandleClientAsync(pipeServer, _cts.Token));
            }
            catch (OperationCanceledException)
            {
                break;
            }
            catch (Exception)
            {
                // Wait briefly before retrying listener on unexpected error
                await Task.Delay(200, _cts.Token);
            }
        }
    }

    private const int MaxMessageSizeBytes = 65536; // 64 KB limit

    private async Task HandleClientAsync(NamedPipeServerStream stream, CancellationToken ct)
    {
        await using (stream)
        {
            try
            {
                using var reader = new StreamReader(stream, Encoding.UTF8, leaveOpen: true);
                var line = await reader.ReadLineAsync(ct);
                if (string.IsNullOrWhiteSpace(line) || Encoding.UTF8.GetByteCount(line) > MaxMessageSizeBytes) return;

                var msg = JsonSerializer.Deserialize(line, HookJsonContext.Default.IpcMessage);
                if (msg == null) return;

                if (msg.Type == "pre-invocation")
                {
                    PetStateManager.Instance.OnPreInvocation(msg);
                }
                else if (msg.Type == "status")
                {
                    PetStateManager.Instance.OnStatusMessage(msg);
                }
                else if (msg.Type == "post-tool")
                {
                    PetStateManager.Instance.OnPostTool(msg);
                }
                else if (msg.Type == "done")
                {
                    PetStateManager.Instance.OnDoneMessage(msg);
                }
                else if (msg.Type == "open-settings" || msg.Type == "settings")
                {
                    System.Windows.Application.Current?.Dispatcher?.BeginInvoke(() =>
                    {
                        var mw = MainWindow.Instance ?? System.Windows.Application.Current.Windows.OfType<MainWindow>().FirstOrDefault();
                        mw?.OpenSettingsWindow();
                    });
                }
                else if (msg.Type == "approval")
                {
                    // Legacy hook clients must not create overlay approvals. Native
                    // interactions are the sole source of pending approval UI.
                    var decision = new ApprovalDecision { Id = msg.Id, Decision = "ask",
                        Reason = "Approval is handled by Antigravity's native permission system." };

                    await using var writer = new StreamWriter(stream, Encoding.UTF8, leaveOpen: true);
                    var respJson = JsonSerializer.Serialize(decision);
                    await writer.WriteLineAsync(respJson);
                    await writer.FlushAsync(ct);
                }
            }
            catch
            {
                // Client disconnected or pipe broken
            }
        }
    }

    public void Dispose()
    {
        _cts.Cancel();
        _cts.Dispose();
    }
}
