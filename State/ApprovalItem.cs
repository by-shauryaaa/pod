using System;
using System.Threading.Tasks;
using AgyPet.Models;

namespace AgyPet.State;

public class ApprovalItem
{
    public required string Id { get; init; }
    public required string ConversationId { get; init; }
    public required string Project { get; init; }
    public required string ProjectPath { get; init; }
    public required string Title { get; init; }
    public required string Tool { get; init; }
    public required string Detail { get; init; }
    public DateTime CreatedAt { get; init; } = DateTime.UtcNow;

    public TaskCompletionSource<ApprovalDecision> CompletionSource { get; } =
        new(TaskCreationOptions.RunContinuationsAsynchronously);
}
