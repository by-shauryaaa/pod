using System;
using AgyPet.Native;

namespace AgyPet.State;

public class ApprovalItem
{
    public NativeApproval? Native { get; init; }
    public required string Id { get; init; }
    public required string ConversationId { get; init; }
    public required string Project { get; init; }
    public required string ProjectPath { get; init; }
    public required string Title { get; init; }
    public required string Tool { get; init; }
    public required string Detail { get; init; }
    public string TargetHash { get; init; } = string.Empty;
    public DateTime CreatedAt { get; init; } = DateTime.UtcNow;

    public bool IsGuardActive => (DateTime.UtcNow - CreatedAt).TotalMilliseconds < 500;
    public string? UnavailableReason => Native?.UnavailableReason;
    public string FallbackNoticeText => !string.IsNullOrEmpty(UnavailableReason)
        ? $"Can't answer from the pod: {UnavailableReason}"
        : "Waiting for approval in Antigravity";
}
