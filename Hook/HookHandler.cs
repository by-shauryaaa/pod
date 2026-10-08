using System;
using System.IO;
using System.Text.Json;
using System.Threading.Tasks;
using AgyPet.Ipc;
using AgyPet.Models;

namespace AgyPet.Hook;

public static class HookHandler
{
    public static async Task<int> RunAsync(string[] args)
    {
        string subCommand = args.Length > 1 ? args[1].ToLowerInvariant() : "status";

        string stdinContent = "";
        if (Console.IsInputRedirected)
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

        // 1. Log raw hook payload to %APPDATA%\AgyPet\payloads.jsonl
        LogPayload(subCommand, stdinContent);

        HookPayload? payload = null;
        if (!string.IsNullOrWhiteSpace(stdinContent))
        {
            try
            {
                payload = JsonSerializer.Deserialize<HookPayload>(stdinContent);
            }
            catch
            {
                // Parsing failed, payload remains null
            }
        }

        string project = ExtractProjectName(payload?.WorkspacePaths);
        string projectPath = payload?.WorkspacePaths != null && payload.WorkspacePaths.Length > 0 ? payload.WorkspacePaths[0] : "";
        string convId = payload?.ConversationId ?? Guid.NewGuid().ToString();

        switch (subCommand)
        {
            case "pre-invocation":
                await HandlePreInvocationAsync(payload, project, projectPath, convId);
                Console.WriteLine("{}");
                break;

            case "pre-status":
                await HandlePreStatusAsync(payload, project, projectPath, convId);
                // PreToolUse MUST return {"decision":"allow"}
                Console.WriteLine("{\"decision\":\"allow\"}");
                break;

            case "post-status":
                await HandlePostStatusAsync(payload, project, projectPath, convId);
                // PostToolUse MUST return strictly {}
                Console.WriteLine("{}");
                break;

            case "approve":
                await HandleApproveAsync(payload, project, projectPath, convId);
                break;

            case "done":
                await HandleDoneAsync(payload, project, projectPath, convId);
                // Stop hook returns {}
                Console.WriteLine("{}");
                break;

            default:
                // Legacy status fallback (safe for both PostToolUse and PreInvocation)
                await HandlePreStatusAsync(payload, project, projectPath, convId);
                Console.WriteLine("{}");
                break;
        }

        return 0;
    }

    private static void LogPayload(string subCommand, string rawJson)
    {
        try
        {
            string appData = Environment.GetFolderPath(Environment.SpecialFolder.ApplicationData);
            string dir = Path.Combine(appData, "AgyPet");
            if (!Directory.Exists(dir))
            {
                Directory.CreateDirectory(dir);
            }

            string logFile = Path.Combine(dir, "payloads.jsonl");
            var entry = new
            {
                timestamp = DateTime.UtcNow.ToString("o"),
                subcommand = subCommand,
                raw = string.IsNullOrWhiteSpace(rawJson) ? null : rawJson
            };

            string line = JsonSerializer.Serialize(entry) + Environment.NewLine;
            File.AppendAllText(logFile, line);
        }
        catch
        {
            // Logging is non-blocking
        }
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

        await NamedPipeClient.SendFireAndForgetAsync(msg);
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

        await NamedPipeClient.SendFireAndForgetAsync(msg);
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

        await NamedPipeClient.SendFireAndForgetAsync(msg);
    }

    private static async Task HandleApproveAsync(HookPayload? payload, string project, string projectPath, string convId)
    {
        // Approval Title: strictly derived from tool name, never toolSummary (security rule)
        string title = ExtractApprovalTitle(payload?.ToolCall);
        // Approval Detail: strictly literal args
        string detail = ExtractLiteralDetail(payload?.ToolCall);
        string approvalId = $"{convId}:{payload?.StepIdx ?? 0}";

        var msg = new IpcMessage
        {
            Type = "approval",
            Id = approvalId,
            ConversationId = convId,
            Project = project,
            ProjectPath = projectPath,
            State = PetState.NeedsApproval,
            Title = title,
            Tool = payload?.ToolCall?.Name ?? "unknown",
            Detail = detail
        };

        // If offline, NamedPipeClient will return {"decision":"ask"}
        var decision = await NamedPipeClient.RequestApprovalAsync(msg);

        var outputObj = new
        {
            decision = string.IsNullOrWhiteSpace(decision.Decision) ? "ask" : decision.Decision,
            reason = decision.Reason ?? "Response from Pet overlay companion."
        };

        Console.WriteLine(JsonSerializer.Serialize(outputObj));
    }

    private static async Task HandleDoneAsync(HookPayload? payload, string project, string projectPath, string convId)
    {
        bool hasError = !string.IsNullOrWhiteSpace(payload?.Error);
        string terminationReason = payload?.TerminationReason ?? "";
        bool fullyIdle = payload?.FullyIdle ?? true;

        PetState state;
        string title;
        string detail;

        if (hasError)
        {
            state = PetState.Error;
            title = "Task failed";
            detail = payload?.Error!;
        }
        else if (string.Equals(terminationReason, "model_stop", StringComparison.OrdinalIgnoreCase) && fullyIdle)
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

        await NamedPipeClient.SendFireAndForgetAsync(msg);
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

    /// <summary>
    /// Approval title: strictly derived from tool name, NEVER using toolSummary (security requirement).
    /// </summary>
    private static string ExtractApprovalTitle(ToolCallPayload? toolCall)
    {
        if (toolCall == null || string.IsNullOrWhiteSpace(toolCall.Name))
        {
            return "Allow this action?";
        }

        string name = toolCall.Name.ToLowerInvariant();
        if (name.Contains("run_command"))
        {
            return "Run command?";
        }
        if (name.Contains("write_to_file"))
        {
            return "Create file?";
        }
        if (name.Contains("replace_file_content"))
        {
            return "Edit file?";
        }
        if (name.Contains("delete") || name.Contains("remove"))
        {
            return "Delete file?";
        }

        return "Allow this action?";
    }

    private static string DeriveToolTitle(string toolName)
    {
        string name = toolName.ToLowerInvariant();
        if (name.Contains("run_command")) return "Run command";
        if (name.Contains("write_to_file")) return "Create file";
        if (name.Contains("replace_file_content")) return "Edit file";
        if (name.Contains("view_file")) return "Read file";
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
