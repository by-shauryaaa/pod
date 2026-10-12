using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using System.Security.Cryptography;
using System.Text;
using System.Text.Json;
using System.Text.Json.Nodes;

namespace AgyPet.Native;

public sealed record NativeApproval(string ServerId, int WindowProcessId, string CascadeId,
    string TrajectoryId, int StepIndex, string Variant, string RequestJson, string TargetHash,
    string Title, string Detail, string Project, string ProjectPath, bool CanRespond,
    string? UnavailableReason = null)
{
    public string Id => $"{ServerId}:{CascadeId}:{TrajectoryId}:{StepIndex}:{TargetHash}";

    public JsonObject Response(bool allow) => new()
    {
        ["cascadeId"] = CascadeId,
        ["interaction"] = new JsonObject
        {
            ["trajectoryId"] = TrajectoryId,
            ["stepIndex"] = StepIndex,
            [Variant] = Variant switch
            {
                "permission" => new JsonObject { ["allow"] = allow, ["scope"] = "PERMISSION_SCOPE_ONCE" },
                _ => throw new InvalidOperationException("This native response variant has not been validated.")
            }
        }
    };

    public static string ComputeHash(string target) =>
        Convert.ToHexString(SHA256.HashData(Encoding.UTF8.GetBytes(target ?? "")));

    public static string FormatTitle(string description, string detail)
    {
        if (string.IsNullOrWhiteSpace(description))
        {
            string target = (detail ?? "").Trim();
            int spaceIdx = target.IndexOf(' ');
            string tool = spaceIdx > 0 ? target[..spaceIdx] : target;
            tool = Path.GetFileName(tool);
            return string.IsNullOrEmpty(tool) ? "Allow action?" : $"Allow {tool}?";
        }

        string desc = description.Trim();
        if (desc.Length >= 2 && char.IsUpper(desc[0]) && char.IsLower(desc[1]))
        {
            desc = char.ToLowerInvariant(desc[0]) + desc[1..];
        }

        desc = desc.TrimEnd('?');
        return $"Allow {desc}?";
    }

    public static IReadOnlyList<NativeApproval> Parse(JsonElement steps, string serverId, int windowPid,
        string cascadeId, string trajectoryId, string projectPath, bool permissionSupported, string? serverUnavailableReason = null, int offset = 0)
    {
        var pending = new List<NativeApproval>();
        if (steps.ValueKind != JsonValueKind.Array) return pending;
        int index = offset;
        foreach (var step in steps.EnumerateArray())
        {
            if (Text(step, "status") == "CORTEX_STEP_STATUS_WAITING" &&
                step.TryGetProperty("requestedInteraction", out var request) && request.ValueKind == JsonValueKind.Object)
            {
                string variant = new[] { "permission", "filePermission", "runCommand" }
                    .FirstOrDefault(v => request.TryGetProperty(v, out var value) && value.ValueKind == JsonValueKind.Object) ?? "";
                if (variant != "")
                {
                    var spec = request.GetProperty(variant);
                    string detail = "", description = "";
                    if (variant == "permission")
                    {
                        if (spec.TryGetProperty("resource", out var resource)) detail = Text(resource, "target");
                        description = Text(spec, "actionDescription");
                    }
                    else if (variant == "filePermission") detail = Text(spec, "absolutePathUri");
                    else if (step.TryGetProperty("runCommand", out var command))
                        detail = Text(command, "proposedCommandLine") is { Length: > 0 } proposed ? proposed : Text(command, "commandLine");
                    
                    string title = FormatTitle(description, detail);
                    string targetHash = ComputeHash(detail);

                    string? reason = null;
                    if (variant != "permission")
                    {
                        reason = $"Unsupported variant '{variant}'";
                    }
                    else if (string.IsNullOrWhiteSpace(detail))
                    {
                        reason = "Missing target action details";
                    }
                    else if (!permissionSupported)
                    {
                        reason = !string.IsNullOrWhiteSpace(serverUnavailableReason)
                            ? serverUnavailableReason
                            : "Antigravity binary unverified";
                    }

                    bool canRespond = (reason == null);

                    pending.Add(new NativeApproval(serverId, windowPid, cascadeId, trajectoryId, index,
                        variant, request.GetRawText(), targetHash, title, detail, 
                        Path.GetFileName(projectPath.TrimEnd('\\', '/')),
                        projectPath, canRespond, reason));
                }
            }
            index++;
        }
        return pending;
    }

    internal static string Text(JsonElement obj, string key) => obj.ValueKind == JsonValueKind.Object &&
        obj.TryGetProperty(key, out var value) && value.ValueKind == JsonValueKind.String ? value.GetString() ?? "" : "";
}
