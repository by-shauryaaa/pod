using System;
using System.IO;
using System.Text.Json;

namespace AgyPet.Hook;

internal readonly record struct HookFlags(bool EnableAntigravity, bool EnableDecisionLogging);

internal static class HookConfigReader
{
    internal static string? ConfigPathOverride { get; set; }

    public static HookFlags ReadFlags()
    {
        try
        {
            string? path = ResolveConfigPath();
            if (path == null || !File.Exists(path))
            {
                return new HookFlags(EnableAntigravity: true, EnableDecisionLogging: true);
            }

            using var doc = JsonDocument.Parse(File.ReadAllText(path));
            var root = doc.RootElement;
            bool enableAg = !root.TryGetProperty("EnableAntigravity", out var ag) || ag.ValueKind != JsonValueKind.False;
            bool enableLog = !root.TryGetProperty("EnableDecisionLogging", out var log) || log.ValueKind != JsonValueKind.False;
            return new HookFlags(enableAg, enableLog);
        }
        catch
        {
            return new HookFlags(EnableAntigravity: true, EnableDecisionLogging: true);
        }
    }

    private static string? ResolveConfigPath()
    {
        if (ConfigPathOverride != null) return ConfigPathOverride;
        string appData = Environment.GetFolderPath(Environment.SpecialFolder.ApplicationData);
        string primary = Path.Combine(appData, "agPod", "config.json");
        if (File.Exists(primary)) return primary;
        string legacy = Path.Combine(appData, "AgyPet", "config.json");
        return File.Exists(legacy) ? legacy : null;
    }
}
