using System;
using System.IO;
using System.IO.Pipes;
using System.Text;
using System.Text.Json;
using System.Threading;
using System.Threading.Tasks;
using AgyPet.Models;
using AgyPet.State;

namespace AgyPet.Ipc;

public class NamedPipeServer : IDisposable
{
    private readonly CancellationTokenSource _cts = new();
    private Task? _listenerTask;

    public void Start()
    {
        _listenerTask = Task.Run(ListenLoopAsync);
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
                    PipeOptions.Asynchronous);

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

    private async Task HandleClientAsync(NamedPipeServerStream stream, CancellationToken ct)
    {
        await using (stream)
        {
            try
            {
                using var reader = new StreamReader(stream, Encoding.UTF8, leaveOpen: true);
                var line = await reader.ReadLineAsync(ct);
                if (string.IsNullOrWhiteSpace(line)) return;

                var msg = JsonSerializer.Deserialize<IpcMessage>(line);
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
                else if (msg.Type == "approval")
                {
                    var approvalItem = new ApprovalItem
                    {
                        Id = msg.Id,
                        ConversationId = msg.ConversationId,
                        Project = msg.Project,
                        ProjectPath = msg.ProjectPath,
                        Title = string.IsNullOrWhiteSpace(msg.Title) ? "Approval Required" : msg.Title,
                        Tool = msg.Tool,
                        Detail = msg.Detail
                    };

                    PetStateManager.Instance.EnqueueApproval(approvalItem);

                    // Await user decision with timeout
                    using var timeoutCts = new CancellationTokenSource(TimeSpan.FromMinutes(10));
                    using var linkedCts = CancellationTokenSource.CreateLinkedTokenSource(ct, timeoutCts.Token);

                    ApprovalDecision decision;
                    try
                    {
                        decision = await approvalItem.CompletionSource.Task.WaitAsync(linkedCts.Token);
                    }
                    catch (OperationCanceledException)
                    {
                        // Fallback to "ask" so standard IDE dialog handles it
                        decision = new ApprovalDecision
                        {
                            Id = msg.Id,
                            Decision = "ask",
                            Reason = "Timeout waiting for Pet confirmation."
                        };
                        PetStateManager.Instance.ResolveApproval(msg.Id, "ask");
                    }

                    await using var writer = new StreamWriter(stream, Encoding.UTF8, leaveOpen: true);
                    var respJson = JsonSerializer.Serialize(decision);
                    await writer.WriteLineAsync(respJson);
                    await writer.FlushAsync();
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
