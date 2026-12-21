using System;
using System.Diagnostics;
using System.IO;
using System.Text.Json;
using System.Text.Json.Nodes;

namespace AgyPet.Install;

public static class HookInstaller
{
    public static void RemoveLegacyApprovalGate()
    {
        try
        {
            string path = GetHooksJsonPath();
            if (!File.Exists(path)) return;
            var root = JsonNode.Parse(File.ReadAllText(path))?.AsObject();
            if (root?["pet"] is not JsonObject pet || !pet.ContainsKey("PreToolUse")) return;
            if (!File.Exists(path + ".before-native-approval.bak"))
                File.Copy(path, path + ".before-native-approval.bak", overwrite: false);
            pet.Remove("PreToolUse");
            File.WriteAllText(path, root.ToJsonString(new JsonSerializerOptions { WriteIndented = true }));
        }
        catch { /* Registration can also be refreshed explicitly with install. */ }
    }
    public static string GetHooksJsonPath() => Path.Combine(AgyPet.Utils.AntigravityProbe.Home, ".gemini", "config", "hooks.json");

    public const string NotInstalledMessage = "Antigravity isn't installed on this PC, so there's nothing to connect to.";

    public static string GetAppExecutablePath()
    {
        string? exe = Environment.ProcessPath;
        if (string.IsNullOrWhiteSpace(exe))
        {
            string newExe = Path.Combine(AppContext.BaseDirectory, "agPod.exe");
            if (File.Exists(newExe)) return newExe;
            exe = Path.Combine(AppContext.BaseDirectory, "AgyPet.exe");
        }
        return exe;
    }

    public static bool IsInstalled()
    {
        string path = GetHooksJsonPath();
        if (!File.Exists(path)) return false;

        try
        {
            string content = File.ReadAllText(path);
            var root = JsonNode.Parse(content)?.AsObject();
            return root != null && root.ContainsKey("pet");
        }
        catch
        {
            return false;
        }
    }

    public static (bool success, string message) Install()
    {
        // Antigravity's hooks live in its own folder; never create it for people who don't use Antigravity.
        if (!AgyPet.Utils.AntigravityProbe.IsInstalled()) return (false, NotInstalledMessage);
        try
        {
            string path = GetHooksJsonPath();
            string dir = Path.GetDirectoryName(path)!;
            if (!Directory.Exists(dir))
            {
                Directory.CreateDirectory(dir);
            }

            string localAppData = Environment.GetFolderPath(Environment.SpecialFolder.LocalApplicationData);
            string targetDir = Path.Combine(localAppData, "agPod");
            if (!Directory.Exists(targetDir))
            {
                Directory.CreateDirectory(targetDir);
            }

            // Copy only shipped files to the permanent LocalAppData directory when installing from outside it.
            string sourceDir = Path.GetFullPath(AppContext.BaseDirectory).TrimEnd(Path.DirectorySeparatorChar, Path.AltDirectorySeparatorChar);
            string fullTargetDir = Path.GetFullPath(targetDir).TrimEnd(Path.DirectorySeparatorChar, Path.AltDirectorySeparatorChar);
            if (!string.Equals(sourceDir, fullTargetDir, StringComparison.OrdinalIgnoreCase))
            {
                foreach (string name in new[] { "agPod.exe", "AgyPet.exe", "agPod-hook.exe", "THIRD-PARTY-LICENSES" })
                {
                    string src = Path.Combine(sourceDir, name);
                    if (!File.Exists(src)) continue;
                    string dest = Path.Combine(targetDir, name);
                    try { File.Copy(src, dest, overwrite: true); } catch { }
                }
            }

            string targetExe = Path.Combine(targetDir, "agPod.exe");
            if (!File.Exists(targetExe))
            {
                string legacyExe = Path.Combine(targetDir, "AgyPet.exe");
                if (File.Exists(legacyExe)) targetExe = legacyExe;
            }
            string exePath = File.Exists(targetExe) ? targetExe : GetAppExecutablePath();
            string hookCliPath = Path.Combine(targetDir, "agPod-hook.exe");
            bool useHookCli = File.Exists(hookCliPath) && CanRunHookCli(hookCliPath);

            JsonObject root;
            if (File.Exists(path))
            {
                string existingContent = File.ReadAllText(path);
                root = JsonNode.Parse(existingContent)?.AsObject() ?? new JsonObject();
            }
            else
            {
                root = new JsonObject();
            }

            root["pet"] = BuildPetHookObject(exePath, useHookCli ? hookCliPath : null);
            // Observe lifecycle only. PreToolUse runs before native permission evaluation
            // and must never become an independent approval gate or permission override.

            var options = new JsonSerializerOptions 
            { 
                WriteIndented = true,
                Encoder = System.Text.Encodings.Web.JavaScriptEncoder.UnsafeRelaxedJsonEscaping
            };
            File.WriteAllText(path, root.ToJsonString(options));

            return (true, $"Successfully registered global hooks in: {path}");
        }
        catch (Exception ex)
        {
            return (false, $"Error installing global hooks: {ex.Message}");
        }
    }

    internal static JsonObject BuildPetHookObject(string appExePath, string? hookCliPath)
    {
        string cmdPrefix;
        if (!string.IsNullOrWhiteSpace(hookCliPath))
        {
            cmdPrefix = hookCliPath.Contains(' ') ? $"\"{hookCliPath}\"" : hookCliPath;
        }
        else
        {
            string appPrefix = appExePath.Contains(' ') ? $"\"{appExePath}\"" : appExePath;
            cmdPrefix = $"{appPrefix} hook";
        }

        return new JsonObject
        {
            ["PreInvocation"] = new JsonArray
            {
                new JsonObject
                {
                    ["command"] = $"{cmdPrefix} pre-invocation",
                    ["timeout"] = 5
                }
            },
            ["PostToolUse"] = new JsonArray
            {
                new JsonObject
                {
                    ["matcher"] = "*",
                    ["hooks"] = new JsonArray
                    {
                        new JsonObject
                        {
                            ["command"] = $"{cmdPrefix} post-status",
                            ["timeout"] = 5
                        }
                    }
                }
            },
            ["Stop"] = new JsonArray
            {
                new JsonObject
                {
                    ["command"] = $"{cmdPrefix} done",
                    ["timeout"] = 5
                }
            }
        };
    }

    internal static bool CanRunHookCli(string hookCliPath)
    {
        try
        {
            var psi = new ProcessStartInfo(hookCliPath, "--check")
            {
                UseShellExecute = false,
                CreateNoWindow = true,
                RedirectStandardInput = true,
                RedirectStandardOutput = true,
                RedirectStandardError = true
            };
            using var p = Process.Start(psi);
            if (p == null) return false;
            p.StandardInput.Close();
            if (!p.WaitForExit(3000)) { try { p.Kill(); } catch { } return false; }
            return p.ExitCode == 0;
        }
        catch
        {
            return false;
        }
    }

    public static void MigrateHooksIfNeeded(string? hooksPathOverride = null, string? hookCliPathOverride = null, Func<string, bool>? canRunOverride = null)
    {
        try
        {
            string path = hooksPathOverride ?? GetHooksJsonPath();
            if (!File.Exists(path)) return;

            string hookCliPath = hookCliPathOverride ?? Path.Combine(AppContext.BaseDirectory, "agPod-hook.exe");
            if (!File.Exists(hookCliPath)) return;

            var root = JsonNode.Parse(File.ReadAllText(path))?.AsObject();
            if (root?["pet"] is not JsonObject pet) return;

            string rawPet = pet.ToJsonString();
            bool usesLegacyHook = rawPet.Contains(" hook pre-invocation", StringComparison.OrdinalIgnoreCase)
                || rawPet.Contains(" hook post-status", StringComparison.OrdinalIgnoreCase)
                || rawPet.Contains(" hook done", StringComparison.OrdinalIgnoreCase);
            if (!usesLegacyHook) return;

            if (!(canRunOverride?.Invoke(hookCliPath) ?? CanRunHookCli(hookCliPath))) return;

            string backupPath = path + ".before-hook-cli.bak";
            if (!File.Exists(backupPath))
            {
                File.Copy(path, backupPath, overwrite: false);
            }

            root["pet"] = BuildPetHookObject(GetAppExecutablePath(), hookCliPath);
            var options = new JsonSerializerOptions
            {
                WriteIndented = true,
                Encoder = System.Text.Encodings.Web.JavaScriptEncoder.UnsafeRelaxedJsonEscaping
            };
            File.WriteAllText(path, root.ToJsonString(options));
        }
        catch { /* Migration must never prevent GUI startup. */ }
    }

    public static (bool success, string message) Uninstall()
    {
        try
        {
            string path = GetHooksJsonPath();
            if (!File.Exists(path))
            {
                return (true, "Hooks file does not exist, nothing to remove.");
            }

            string existingContent = File.ReadAllText(path);
            var root = JsonNode.Parse(existingContent)?.AsObject();
            if (root != null && root.ContainsKey("pet"))
            {
                root.Remove("pet");
                var options = new JsonSerializerOptions { WriteIndented = true };
                File.WriteAllText(path, root.ToJsonString(options));
                return (true, $"Removed 'pet' entry from: {path}");
            }

            return (true, "'pet' entry not found in hooks.json.");
        }
        catch (Exception ex)
        {
            return (false, $"Error uninstalling hooks: {ex.Message}");
        }
    }

    public static (string statusText, bool isOk) GetDetailedStatus(DateTime? lastEventTime)
    {
        string path = GetHooksJsonPath();
        if (!File.Exists(path))
        {
            return ("Not installed", false);
        }

        try
        {
            string existingContent = File.ReadAllText(path);
            var root = JsonNode.Parse(existingContent)?.AsObject();
            if (root == null || !root.ContainsKey("pet") || root["pet"] is not JsonObject pet)
            {
                return ("Not installed", false);
            }

            bool hasPre = pet.ContainsKey("PreInvocation");
            bool hasPost = pet.ContainsKey("PostToolUse");
            bool hasStop = pet.ContainsKey("Stop");

            if (!hasPre || !hasPost || !hasStop)
            {
                return ("hooks.json modified or conflicting", false);
            }

            if (lastEventTime.HasValue)
            {
                var span = DateTime.UtcNow - lastEventTime.Value;
                if (span.TotalHours < 1)
                {
                    string ago = span.TotalMinutes < 1 ? "just now" : $"{(int)span.TotalMinutes}m ago";
                    return ($"Installed and receiving events (last received {ago})", true);
                }
            }

            return ("Installed but no recent events", true);
        }
        catch
        {
            return ("hooks.json modified or conflicting", false);
        }
    }
}
