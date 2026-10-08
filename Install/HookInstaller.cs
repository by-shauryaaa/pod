using System;
using System.Diagnostics;
using System.IO;
using System.Text.Json;
using System.Text.Json.Nodes;

namespace AgyPet.Install;

public static class HookInstaller
{
    public static string GetHooksJsonPath()
    {
        string userProfile = Environment.GetFolderPath(Environment.SpecialFolder.UserProfile);
        return Path.Combine(userProfile, ".gemini", "config", "hooks.json");
    }

    public static string GetAppExecutablePath()
    {
        string? exe = Environment.ProcessPath;
        if (string.IsNullOrWhiteSpace(exe))
        {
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
        try
        {
            string path = GetHooksJsonPath();
            string dir = Path.GetDirectoryName(path)!;
            if (!Directory.Exists(dir))
            {
                Directory.CreateDirectory(dir);
            }

            string localAppData = Environment.GetFolderPath(Environment.SpecialFolder.LocalApplicationData);
            string targetDir = Path.Combine(localAppData, "AgyPet");
            if (!Directory.Exists(targetDir))
            {
                Directory.CreateDirectory(targetDir);
            }

            // Copy published files to permanent LocalAppData directory
            string sourceDir = AppContext.BaseDirectory;
            foreach (var file in Directory.GetFiles(sourceDir))
            {
                string dest = Path.Combine(targetDir, Path.GetFileName(file));
                try { File.Copy(file, dest, overwrite: true); } catch { }
            }

            string targetExe = Path.Combine(targetDir, "AgyPet.exe");
            string exePath = File.Exists(targetExe) ? targetExe : GetAppExecutablePath();
            string cmdPrefix = exePath.Contains(' ') ? $"\"{exePath}\"" : exePath;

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

            var petHook = new JsonObject
            {
                ["PreInvocation"] = new JsonArray
                {
                    new JsonObject
                    {
                        ["command"] = $"{cmdPrefix} hook pre-invocation",
                        ["timeout"] = 5
                    }
                },
                ["PreToolUse"] = new JsonArray
                {
                    new JsonObject
                    {
                        ["matcher"] = "run_command|write_to_file|replace_file_content",
                        ["hooks"] = new JsonArray
                        {
                            new JsonObject
                            {
                                ["command"] = $"{cmdPrefix} hook approve",
                                ["timeout"] = 600
                            }
                        }
                    },
                    new JsonObject
                    {
                        ["matcher"] = "view_file|search_web|read_url_content|manage_task|schedule|invoke_subagent",
                        ["hooks"] = new JsonArray
                        {
                            new JsonObject
                            {
                                ["command"] = $"{cmdPrefix} hook pre-status",
                                ["timeout"] = 5
                            }
                        }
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
                                ["command"] = $"{cmdPrefix} hook post-status",
                                ["timeout"] = 5
                            }
                        }
                    }
                },
                ["Stop"] = new JsonArray
                {
                    new JsonObject
                    {
                        ["command"] = $"{cmdPrefix} hook done",
                        ["timeout"] = 5
                    }
                }
            };

            root["pet"] = petHook;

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
}
