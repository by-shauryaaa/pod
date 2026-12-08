using System;
using System.Collections.Generic;
using System.IO;
using System.Text.Json.Nodes;
using System.Threading.Tasks;
using AgyPet.Hook;
using AgyPet.Install;
using AgyPet.Models;

namespace AgyPet.Tests;

internal static class HookCliTests
{
    public static async Task RunAsync(Action<bool, string> check)
    {
        string tempDir = Path.Combine(Path.GetTempPath(), $"agpod-hooktest-{Guid.NewGuid():N}");
        Directory.CreateDirectory(tempDir);
        string cfgPath = Path.Combine(tempDir, "config.json");
        string logDir = Path.Combine(tempDir, "logs");

        var sent = new List<IpcMessage>();
        var prevSend = HookHandler.SendOverride;
        var prevLogDir = HookHandler.DecisionLogDirOverride;
        var prevCfg = HookConfigReader.ConfigPathOverride;

        try
        {
            File.WriteAllText(cfgPath, """{"EnableAntigravity":true,"EnableDecisionLogging":false}""");
            string beforeCfg = File.ReadAllText(cfgPath);

            HookConfigReader.ConfigPathOverride = cfgPath;
            HookHandler.DecisionLogDirOverride = logDir;
            HookHandler.SendOverride = msg => { sent.Add(msg); return Task.FromResult(true); };

            // 1. PreInvocation with UTF-8 non-English text and BOM
            sent.Clear();
            var outWriter = new StringWriter();
            int code = await HookHandler.RunAsync(
                ["hook", "pre-invocation"],
                new StringReader("\uFEFF{\"conversationId\":\"c1\",\"stepIdx\":3,\"workspacePaths\":[\"C:\\\\src\\\\日本語プロジェクト\"]}"),
                outWriter);
            check(code == 0 && outWriter.ToString().Trim() == "{}", "pre-invocation exits 0 and writes {}");
            check(sent.Count == 1 && sent[0].Type == "pre-invocation" && sent[0].Project == "日本語プロジェクト" && sent[0].Id == "c1:3", "pre-invocation handles BOM and non-English UTF-8");

            // 2. PostToolUse
            sent.Clear();
            outWriter = new StringWriter();
            code = await HookHandler.RunAsync(
                ["hook", "post-status"],
                new StringReader("{\"conversationId\":\"c1\",\"stepIdx\":4,\"toolCall\":{\"name\":\"edit_file\",\"args\":{\"Path\":\"foo.cs\"}}}"),
                outWriter);
            check(code == 0 && sent.Count == 1 && sent[0].Type == "post-tool" && sent[0].Tool == "edit_file" && sent[0].Detail == "foo.cs", "post-status extracts tool and detail");

            // 3. Stop (Done)
            sent.Clear();
            outWriter = new StringWriter();
            code = await HookHandler.RunAsync(
                ["hook", "done"],
                new StringReader("{\"conversationId\":\"c1\",\"executionNum\":2,\"terminationReason\":\"NO_TOOL_CALL\",\"fullyIdle\":true}"),
                outWriter);
            check(code == 0 && sent.Count == 1 && sent[0].Type == "done" && sent[0].State == PetState.Done && sent[0].Id == "c1:2", "done maps NO_TOOL_CALL to Done");

            // 4. Empty and malformed JSON fall back safely
            sent.Clear();
            outWriter = new StringWriter();
            code = await HookHandler.RunAsync(["hook", "pre-invocation"], new StringReader(""), outWriter);
            check(code == 0 && outWriter.ToString().Trim() == "{}" && sent.Count == 1, "Empty stdin succeeds safely");

            sent.Clear();
            outWriter = new StringWriter();
            code = await HookHandler.RunAsync(["hook", "post-status"], new StringReader("{broken"), outWriter);
            check(code == 0 && outWriter.ToString().Trim() == "{}" && sent.Count == 1, "Broken JSON succeeds safely");

            // 5. Config file is never modified by HookConfigReader
            check(File.ReadAllText(cfgPath) == beforeCfg, "HookConfigReader never rewrites config.json");

            // 6. EnableAntigravity = false exits immediately without sending IPC
            File.WriteAllText(cfgPath, """{"EnableAntigravity":false,"EnableDecisionLogging":true}""");
            sent.Clear();
            code = await HookHandler.RunAsync(["hook", "pre-invocation"], new StringReader("{}"), new StringWriter());
            check(code == 0 && sent.Count == 0, "Hook exits immediately when EnableAntigravity is false");

            // 7. Migration tests: rewrites legacy pet hooks, preserves unrelated hooks, never re-adds removed pet
            string hooksPath = Path.Combine(tempDir, "hooks.json");
            string spaceDir = Path.Combine(tempDir, "with space");
            Directory.CreateDirectory(spaceDir);
            string fakeHookCli = Path.Combine(spaceDir, "agPod-hook.exe");
            File.WriteAllText(fakeHookCli, "stub");

            File.WriteAllText(hooksPath, """
            {
              "other": { "PreToolUse": [{"command":"keep-me"}] },
              "pet": {
                "PreInvocation": [{"command": "C:\\app\\AgyPet.exe hook pre-invocation", "timeout": 5}],
                "PostToolUse": [{"matcher":"*","hooks":[{"command":"C:\\app\\AgyPet.exe hook post-status","timeout":5}]}],
                "Stop": [{"command": "C:\\app\\AgyPet.exe hook done", "timeout": 5}]
              }
            }
            """);

            HookInstaller.MigrateHooksIfNeeded(hooksPath, fakeHookCli, _ => true);
            var migrated = JsonNode.Parse(File.ReadAllText(hooksPath))!.AsObject();
            string preCmd = migrated["pet"]!["PreInvocation"]![0]!["command"]!.GetValue<string>();
            check(preCmd == $"\"{fakeHookCli}\" pre-invocation", "Migration quotes path with spaces and switches to agPod-hook.exe");
            check(migrated["other"]?["PreToolUse"]?[0]?["command"]?.GetValue<string>() == "keep-me", "Migration preserves unrelated hooks");
            check(File.Exists(hooksPath + ".before-hook-cli.bak"), "Migration creates backup file");

            // Removed pet entry must stay removed
            File.WriteAllText(hooksPath, """{"other":{"PreToolUse":[{"command":"keep-me"}]}}""");
            HookInstaller.MigrateHooksIfNeeded(hooksPath, fakeHookCli, _ => true);
            var afterNoPet = JsonNode.Parse(File.ReadAllText(hooksPath))!.AsObject();
            check(!afterNoPet.ContainsKey("pet"), "Migration never re-adds removed pet entry");
        }
        finally
        {
            HookHandler.SendOverride = prevSend;
            HookHandler.DecisionLogDirOverride = prevLogDir;
            HookConfigReader.ConfigPathOverride = prevCfg;
            if (Directory.Exists(tempDir)) Directory.Delete(tempDir, recursive: true);
        }

        Console.WriteLine("HookCli parity, BOM/UTF-8, config immutability and migration tests passed.");
    }
}
