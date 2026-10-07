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
        try
        {
            stdinContent = await Console.In.ReadToEndAsync();
        }
        catch
        {
            // If reading stdin fails, fallback safely
        }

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

        if (subCommand == "approve")
        {
            await HandleApproveAsync(payload, project, projectPath, convId);
        }
        else if (subCommand == "done")
        {
            await HandleDoneAsync(payload, project, projectPath, convId);
        }
        else // status / preinvocation / posttooluse
        {
            await HandleStatusAsync(payload, project, projectPath, convId);
        }

        return 0;
    }

    private static async Task HandleStatusAsync(HookPayload? payload, string project, string projectPath, string convId)
    {
        var (title, detail) = SummarizeToolCall(payload?.ToolCall);

        var msg = new IpcMessage
        {
            Type = "status",
            Id = $"{convId}:{payload?.StepIdx ?? 0}",
            ConversationId = convId,
            Project = project,
            ProjectPath = projectPath,
            State = PetState.Working,
            Title = title,
            Text = detail,
            Tool = payload?.ToolCall?.Name ?? "",
            Detail = detail
        };

        await NamedPipeClient.SendFireAndForgetAsync(msg);
        Console.WriteLine("{\"decision\":\"allow\"}");
    }

    private static async Task HandleDoneAsync(HookPayload? payload, string project, string projectPath, string convId)
    {
        bool isError = !string.IsNullOrWhiteSpace(payload?.Error);
        string detail = isError ? payload?.Error! : (payload?.TerminationReason ?? "Task completed");

        var msg = new IpcMessage
        {
            Type = "done",
            Id = $"{convId}:{payload?.ExecutionNum ?? 0}",
            ConversationId = convId,
            Project = project,
            ProjectPath = projectPath,
            State = isError ? PetState.Error : PetState.Done,
            Title = isError ? "Task Error" : "Task Completed",
            Text = detail,
            Detail = detail
        };

        await NamedPipeClient.SendFireAndForgetAsync(msg);
        Console.WriteLine("{}");
    }

    private static async Task HandleApproveAsync(HookPayload? payload, string project, string projectPath, string convId)
    {
        var (title, detail) = SummarizeToolCall(payload?.ToolCall);
        string approvalId = $"{convId}:{payload?.StepIdx ?? 0}";

        var msg = new IpcMessage
        {
            Type = "approval",
            Id = approvalId,
            ConversationId = convId,
            Project = project,
            ProjectPath = projectPath,
            State = PetState.NeedsApproval,
            Title = string.IsNullOrWhiteSpace(title) ? "Approval Required" : $"{title}?",
            Text = detail,
            Tool = payload?.ToolCall?.Name ?? "unknown",
            Detail = detail
        };

        var decision = await NamedPipeClient.RequestApprovalAsync(msg);

        // Antigravity PreToolUse response JSON contract:
        // { "decision": "allow" | "deny" | "ask" | "force_ask", "reason": "..." }
        var outputObj = new
        {
            decision = decision.Decision,
            reason = decision.Reason ?? "Response from Pet overlay companion."
        };

        Console.WriteLine(JsonSerializer.Serialize(outputObj));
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

    private static (string title, string detail) SummarizeToolCall(ToolCallPayload? toolCall)
    {
        if (toolCall == null || string.IsNullOrWhiteSpace(toolCall.Name))
        {
            return ("Agent thinking...", "");
        }

        string tool = toolCall.Name.ToLowerInvariant();
        var args = toolCall.Args;

        if (tool.Contains("run_command"))
        {
            string cmd = GetArgString(args, "CommandLine");
            return ("Run Command", cmd);
        }

        if (tool.Contains("write_to_file"))
        {
            string file = GetArgString(args, "TargetFile");
            return ("Create / Write File", CompactPath(file));
        }

        if (tool.Contains("replace_file_content"))
        {
            string file = GetArgString(args, "TargetFile");
            return ("Edit File", CompactPath(file));
        }

        if (tool.Contains("view_file"))
        {
            string file = GetArgString(args, "AbsolutePath");
            return ("Reading File", CompactPath(file));
        }

        if (tool.Contains("search_web"))
        {
            string query = GetArgString(args, "query");
            return ("Web Search", query);
        }

        if (tool.Contains("read_url_content"))
        {
            string url = GetArgString(args, "Url");
            return ("Reading URL", url);
        }

        return (toolCall.Name, "");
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

    private static string CompactPath(string path)
    {
        if (string.IsNullOrWhiteSpace(path)) return "";
        try
        {
            return Path.GetFileName(path);
        }
        catch
        {
            return path;
        }
    }
}
