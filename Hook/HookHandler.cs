using System;
using System.IO;
using System.Text.Json;
using System.Text.Json.Serialization;
using System.Threading.Tasks;
using AgyPet.Ipc;
using AgyPet.Models;

namespace AgyPet.Hook;

internal sealed class HookDecisionLogEntry
{
    [JsonPropertyName("timestamp")]
    public string Timestamp { get; set; } = "";

    [JsonPropertyName("subcommand")]
    public string Subcommand { get; set; } = "";

    [JsonPropertyName("phase")]
    public string Phase { get; set; } = "";

    [JsonPropertyName("conversationId")]
    public string? ConversationId { get; set; }

    [JsonPropertyName("stepIdx")]
    public int? StepIdx { get; set; }

    [JsonPropertyName("tool")]
    public string? Tool { get; set; }

    [JsonPropertyName("commandHash")]
    public string CommandHash { get; set; } = "";

    [JsonPropertyName("decision")]
    public string Decision { get; set; } = "none";
}

[JsonSerializable(typeof(HookPayload))]
[JsonSerializable(typeof(IpcMessage))]
[JsonSerializable(typeof(HookDecisionLogEntry))]
internal partial class HookJsonContext : JsonSerializerContext
{
}

public static class HookHandler
{
    internal static Func<IpcMessage, Task<bool>>? SendOverride { get; set; }
    internal static string? DecisionLogDirOverride { get; set; }

    public static async Task<int> RunAsync(string[] args, TextReader? inputOverride = null, TextWriter? outputOverride = null)
    {
        var flags = HookConfigReader.ReadFlags();
        if (!flags.EnableAntigravity)
        {
            return 0;
        }

        string subCommand = args.Length > 1 ? args[1].ToLowerInvariant() : "status";

        string stdinContent = "";
        if (inputOverride != null)
        {
            stdinContent = await inputOverride.ReadToEndAsync();
        }
        else if (Console.IsInputRedirected)
        {
            try
            {
                using var cts = new System.Threading.CancellationTokenSource(TimeSpan.FromSeconds(2));
                stdinContent = await Console.In.ReadToEndAsync(cts.Token);
            }
            catch
            {
                // If reading stdin fails or times out, fallback safely
            }
        }

        // Minimal decision log (no raw full arguments, secrets or transcript bodies)
        HookPayload? payload = null;
        string trimmedStdin = stdinContent.Trim().TrimStart('\uFEFF');
        if (!string.IsNullOrWhiteSpace(trimmedStdin))
        {
            try
            {
                payload = JsonSerializer.Deserialize(trimmedStdin, HookJsonContext.Default.HookPayload);
            }
            catch
            {
                // Parsing failed, payload remains null
            }
        }

        string project = ExtractProjectName(payload?.WorkspacePaths);
        string projectPath = payload?.WorkspacePaths != null && payload.WorkspacePaths.Length > 0 ? payload.WorkspacePaths[0] : "";
        string convId = payload?.ConversationId ?? Guid.NewGuid().ToString();
        string output = "{}";
        LogMinimalDecision(flags.EnableDecisionLogging, subCommand, payload, output, "invoked");

        switch (subCommand)
        {
            case "pre-invocation":
                await HandlePreInvocationAsync(payload, project, projectPath, convId);
                break;

            case "pre-status":
                await HandlePreStatusAsync(payload, project, projectPath, convId);
                break;

            case "post-status":
                await HandlePostStatusAsync(payload, project, projectPath, convId);
                break;

            case "approve":
                await HandlePreStatusAsync(payload, project, projectPath, convId);
                break;

            case "done":
                await HandleDoneAsync(payload, project, projectPath, convId);
                break;

            default:
                await HandlePreStatusAsync(payload, project, projectPath, convId);
                break;
        }

        LogMinimalDecision(flags.EnableDecisionLogging, subCommand, payload, output, "completed");
        await (outputOverride ?? Console.Out).WriteLineAsync(output);
        return 0;
    }

    private static Task SendMessageAsync(IpcMessage msg) =>
        SendOverride != null ? SendOverride(msg) : NamedPipeClient.SendFireAndForgetAsync(msg);

    private static void LogMinimalDecision(bool enableLogging, string subCommand, HookPayload? payload, string output, string phase)
    {
        try
        {
            if (!enableLogging) return;

            string dir = DecisionLogDirOverride ?? Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.ApplicationData), "AgyPet");
            Directory.CreateDirectory(dir);

            string commandHash = "";
            string rawTarget = ExtractLiteralDetail(payload?.ToolCall);
            if (!string.IsNullOrEmpty(rawTarget))
            {
                commandHash = Convert.ToHexString(System.Security.Cryptography.SHA256.HashData(System.Text.Encoding.UTF8.GetBytes(rawTarget)))[..16];
            }

            using var result = JsonDocument.Parse(output);
            var entry = new HookDecisionLogEntry
            {
                Timestamp = DateTime.UtcNow.ToString("o"),
                Subcommand = subCommand,
                Phase = phase,
                ConversationId = payload?.ConversationId,
                StepIdx = payload?.StepIdx,
                Tool = payload?.ToolCall?.Name,
                CommandHash = commandHash,
                Decision = result.RootElement.TryGetProperty("decision", out var decision) ? decision.GetString() ?? "none" : "none"
            };

            using var mutex = new System.Threading.Mutex(false, @"Local\AgyPet_HookDecisionLog");
            bool acquired;
            try { acquired = mutex.WaitOne(TimeSpan.FromSeconds(1)); }
            catch (System.Threading.AbandonedMutexException) { acquired = true; }
            if (!acquired) return;
            try 
            { 
                string logPath = Path.Combine(dir, "hooks.jsonl");
                File.AppendAllText(logPath, JsonSerializer.Serialize(entry, HookJsonContext.Default.HookDecisionLogEntry) + Environment.NewLine); 
            }
            finally { mutex.ReleaseMutex(); }
        }
        catch { /* Diagnostics must not change hook decisions or stdout. */ }
    }

    private static async Task HandlePreInvocationAsync(HookPayload? payload, string project, string projectPath, string convId)
    {
        var msg = new IpcMessage
        {
            Type = "pre-invocation",
            Id = $"{convId}:{payload?.StepIdx ?? 0}",
            ConversationId = convId,
            Project = project,
            ProjectPath = projectPath,
            State = PetState.Ready,
            Title = "Ready",
            Detail = ""
        };

        await SendMessageAsync(msg);
    }

    private static async Task HandlePreStatusAsync(HookPayload? payload, string project, string projectPath, string convId)
    {
        string title = ExtractWorkingTitle(payload?.ToolCall);
        string detail = ExtractLiteralDetail(payload?.ToolCall);

        var msg = new IpcMessage
        {
            Type = "status",
            Id = $"{convId}:{payload?.StepIdx ?? 0}",
            ConversationId = convId,
            Project = project,
            ProjectPath = projectPath,
            State = PetState.Working,
            Title = title,
            Tool = payload?.ToolCall?.Name ?? "",
            Detail = detail
        };

        await SendMessageAsync(msg);
    }

    private static async Task HandlePostStatusAsync(HookPayload? payload, string project, string projectPath, string convId)
    {
        string toolName = payload?.ToolCall?.Name ?? "";
        bool hasError = !string.IsNullOrWhiteSpace(payload?.Error);
        string detail = ExtractLiteralDetail(payload?.ToolCall);

        var msg = new IpcMessage
        {
            Type = "post-tool",
            Id = $"{convId}:{payload?.StepIdx ?? 0}",
            ConversationId = convId,
            Project = project,
            ProjectPath = projectPath,
            Tool = toolName,
            Detail = detail,
            Text = payload?.Error ?? ""
        };

        await SendMessageAsync(msg);
    }

    private static async Task HandleDoneAsync(HookPayload? payload, string project, string projectPath, string convId)
    {
        bool hasError = !string.IsNullOrWhiteSpace(payload?.Error);
        string terminationReason = payload?.TerminationReason ?? "";
        bool fullyIdle = payload?.FullyIdle ?? true;

        PetState state;
        string title;
        string detail;

        if (hasError || IsErrorTermination(terminationReason))
        {
            state = PetState.Error;
            title = "Task failed";
            detail = hasError ? payload!.Error! : "Execution error";
        }
        else if (IsNormalCompletion(terminationReason) && fullyIdle)
        {
            state = PetState.Done;
            title = "Task finished";
            detail = "Completed";
        }
        else if (!fullyIdle)
        {
            // Background tasks still running -> stay in working
            state = PetState.Working;
            title = "Working...";
            detail = "Background tasks in progress";
        }
        else
        {
            // User cancelled or other termination -> reset to Ready
            state = PetState.Ready;
            title = "Ready";
            detail = "";
        }

        var msg = new IpcMessage
        {
            Type = "done",
            Id = $"{convId}:{payload?.ExecutionNum ?? 0}",
            ConversationId = convId,
            Project = project,
            ProjectPath = projectPath,
            State = state,
            Title = title,
            Detail = detail
        };

        await SendMessageAsync(msg);
    }

    private static string ExtractProjectName(string[]? workspacePaths)
    {
        if (workspacePaths != null && workspacePaths.Length > 0 && !string.IsNullOrWhiteSpace(workspacePaths[0]))
        {
            try
            {
                var cleanPath = workspacePaths[0].TrimEnd(Path.DirectorySeparatorChar, Path.AltDirectorySeparatorChar);
                var dirName = Path.GetFileName(cleanPath);
                if (!string.IsNullOrWhiteSpace(dirName))
                {
                    if (workspacePaths.Length > 1)
                    {
                        return $"{dirName} (+{workspacePaths.Length - 1})";
                    }
                    return dirName;
                }
            }
            catch
            {
                // ignored
            }
        }

        try
        {
            return Path.GetFileName(Directory.GetCurrentDirectory());
        }
        catch
        {
            return "workspace";
        }
    }

    /// <summary>
    /// Working title: uses toolSummary from args if present, falls back to derived title.
    /// </summary>
    private static string ExtractWorkingTitle(ToolCallPayload? toolCall)
    {
        if (toolCall == null || string.IsNullOrWhiteSpace(toolCall.Name))
        {
            return "Working...";
        }

        // 1. Try toolSummary from args
        string toolSummary = GetArgString(toolCall.Args, "toolSummary");
        if (!string.IsNullOrWhiteSpace(toolSummary))
        {
            return toolSummary;
        }

        // 2. Fallback to derived title
        return DeriveToolTitle(toolCall.Name);
    }

    private static bool IsNormalCompletion(string terminationReason) =>
        string.Equals(terminationReason, "NO_TOOL_CALL", StringComparison.OrdinalIgnoreCase) ||
        string.Equals(terminationReason, "EXECUTOR_TERMINATION_REASON_NO_TOOL_CALL", StringComparison.OrdinalIgnoreCase) ||
        string.Equals(terminationReason, "model_stop", StringComparison.OrdinalIgnoreCase);

    private static bool IsErrorTermination(string terminationReason) =>
        string.Equals(terminationReason, "ERROR", StringComparison.OrdinalIgnoreCase) ||
        string.Equals(terminationReason, "EXECUTOR_TERMINATION_REASON_ERROR", StringComparison.OrdinalIgnoreCase);

    private static string DeriveToolTitle(string toolName)
    {
        string name = toolName.ToLowerInvariant();
        if (name.Contains("run_command")) return "Run command";
        if (name.Contains("write_to_file") || name == "write_file") return "Create file";
        if (name.Contains("replace_file_content") || name == "edit_file") return "Edit file";
        if (name.Contains("view_file") || name == "read_file") return "Read file";
        if (name.Contains("grep_search")) return "Search code";
        if (name.Contains("list_dir")) return "List directory";
        if (name.Contains("find_by_name")) return "Find files";
        if (name.Contains("search_web")) return "Web search";
        if (name.Contains("read_url_content")) return "Read URL";
        if (name.Contains("schedule")) return "Schedule task";
        if (name.Contains("manage_task")) return "Manage task";
        if (name.Contains("invoke_subagent")) return "Invoking subagent";

        return toolName;
    }

    /// <summary>
    /// Literal detail: strictly extracted from args, never using model text.
    /// </summary>
    private static string ExtractLiteralDetail(ToolCallPayload? toolCall)
    {
        if (toolCall == null) return "";

        string name = toolCall.Name.ToLowerInvariant();
        var args = toolCall.Args;

        if (name.Contains("run_command"))
        {
            return GetArgString(args, "CommandLine");
        }
        if (name.Contains("write_to_file") || name.Contains("replace_file_content"))
        {
            return GetArgString(args, "TargetFile");
        }
        if (name.Contains("view_file"))
        {
            return GetArgString(args, "AbsolutePath");
        }
        if (name is "read_file" or "edit_file" or "write_file")
        {
            return GetArgString(args, "Path");
        }
        if (name.Contains("grep_search"))
        {
            return GetArgString(args, "Query");
        }
        if (name.Contains("list_dir"))
        {
            return GetArgString(args, "DirectoryPath");
        }
        if (name.Contains("search_web"))
        {
            return GetArgString(args, "query");
        }
        if (name.Contains("read_url_content"))
        {
            return GetArgString(args, "Url");
        }

        // Generic fallback: first non-empty string arg property or truncated raw JSON
        if (args.ValueKind == JsonValueKind.Object)
        {
            foreach (var prop in args.EnumerateObject())
            {
                if (prop.Value.ValueKind == JsonValueKind.String &&
                    !prop.NameEquals("toolSummary") && !prop.NameEquals("toolAction"))
                {
                    string val = prop.Value.GetString() ?? "";
                    if (!string.IsNullOrWhiteSpace(val)) return val;
                }
            }
            string raw = args.GetRawText();
            return raw.Length > 80 ? raw[..80] + "..." : raw;
        }

        return "";
    }

    private static string GetArgString(JsonElement args, string propertyName)
    {
        if (args.ValueKind == JsonValueKind.Object)
        {
            foreach (var prop in args.EnumerateObject())
            {
                if (prop.NameEquals(propertyName) || string.Equals(prop.Name, propertyName, StringComparison.OrdinalIgnoreCase))
                {
                    return prop.Value.GetString() ?? "";
                }
            }
        }
        return "";
    }
}
