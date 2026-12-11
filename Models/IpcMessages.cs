using System;
using System.Text.Json;
using System.Text.Json.Serialization;

namespace AgyPet.Models;

public enum PetState
{
    Ready,
    Working,
    NeedsApproval,
    Done,
    Error,
    QuotaReached
}

public class IpcMessage
{
    [JsonPropertyName("type")]
    public string Type { get; set; } = string.Empty; // "status", "approval", "done"

    [JsonPropertyName("id")]
    public string Id { get; set; } = string.Empty;

    [JsonPropertyName("conv")]
    public string ConversationId { get; set; } = string.Empty;

    [JsonPropertyName("project")]
    public string Project { get; set; } = string.Empty;

    [JsonPropertyName("projectPath")]
    public string ProjectPath { get; set; } = string.Empty;

    [JsonPropertyName("state")]
    public PetState State { get; set; } = PetState.Ready;

    [JsonPropertyName("title")]
    public string Title { get; set; } = string.Empty;

    [JsonPropertyName("text")]
    public string Text { get; set; } = string.Empty;

    [JsonPropertyName("tool")]
    public string Tool { get; set; } = string.Empty;

    [JsonPropertyName("detail")]
    public string Detail { get; set; } = string.Empty;

    [JsonPropertyName("editCount")]
    public int EditCount { get; set; } = -1;

    [JsonPropertyName("chatName")]
    public string ChatName { get; set; } = string.Empty;
}

public class ApprovalDecision
{
    [JsonPropertyName("id")]
    public string Id { get; set; } = string.Empty;

    [JsonPropertyName("decision")]
    public string Decision { get; set; } = "ask"; // "allow", "deny", "ask"

    [JsonPropertyName("reason")]
    public string? Reason { get; set; }
}

public class ToolCallPayload
{
    [JsonPropertyName("name")]
    public string Name { get; set; } = string.Empty;

    [JsonPropertyName("args")]
    public JsonElement Args { get; set; }
}

public class HookPayload
{
    [JsonPropertyName("conversationId")]
    public string ConversationId { get; set; } = string.Empty;

    [JsonPropertyName("workspacePaths")]
    public string[]? WorkspacePaths { get; set; }

    [JsonPropertyName("transcriptPath")]
    public string? TranscriptPath { get; set; }

    [JsonPropertyName("artifactDirectoryPath")]
    public string? ArtifactDirectoryPath { get; set; }

    [JsonPropertyName("modelName")]
    public string? ModelName { get; set; }

    [JsonPropertyName("stepIdx")]
    public int? StepIdx { get; set; }

    [JsonPropertyName("toolCall")]
    public ToolCallPayload? ToolCall { get; set; }

    [JsonPropertyName("executionNum")]
    public int? ExecutionNum { get; set; }

    [JsonPropertyName("terminationReason")]
    public string? TerminationReason { get; set; }

    [JsonPropertyName("error")]
    public string? Error { get; set; }

    [JsonPropertyName("fullyIdle")]
    public bool? FullyIdle { get; set; }

    [JsonPropertyName("toolResponse")]
    public JsonElement? ToolResponse { get; set; }
}
