using System.Diagnostics;
using System.IO;
using System.Windows;
using AgyPet.Boost;
using AgyPet.Config;
using AgyPet.Modules.Calendar;
using AgyPet.Modules.Scrobbler.LastFm;
using AgyPet.Security;

namespace AgyPet.Utils;

// What pod keeps on this PC, for Settings → Privacy & data: clearing the cache and logs, and erasing everything.
public static class AppDataStore
{
    private static string Roaming => Environment.GetFolderPath(Environment.SpecialFolder.ApplicationData);
    private static string Local => Environment.GetFolderPath(Environment.SpecialFolder.LocalApplicationData);

    // Tests point these at a temporary folder.
    public static string RoamingDir { get; set; } = Path.Combine(Roaming, "agPod");
    public static string LegacyDir { get; set; } = Path.Combine(Roaming, "AgyPet");
    public static string LocalDir { get; set; } = Path.Combine(Local, "agPod");

    // Logs and caches that can go at any time: crash reports, the native-approval and decision logs,
    // and the saved Calendar events (fetched again on the next sync).
    public static IEnumerable<string> CacheAndLogFiles()
    {
        var files = new List<string>
        {
            Path.Combine(RoamingDir, "crash.log"),
            Path.Combine(RoamingDir, "dispatcher_crash.log"),
            Path.Combine(LegacyDir, "native-approvals.log"),
            Path.Combine(LegacyDir, "hooks.jsonl")
        };
        if (Directory.Exists(RoamingDir)) files.AddRange(SafeFiles(RoamingDir, "crash-*.log"));
        string calendarCache = Path.Combine(LocalDir, "calendar");
        if (Directory.Exists(calendarCache)) files.AddRange(SafeFiles(calendarCache));
        return files.Distinct(StringComparer.OrdinalIgnoreCase).Where(File.Exists);
    }

    public static long CacheAndLogSize() => CacheAndLogFiles().Sum(f => { try { return new FileInfo(f).Length; } catch (IOException) { return 0L; } });

    // Returns how many files couldn't be deleted (in use).
    public static int ClearCacheAndLogs()
    {
        int failed = 0;
        foreach (string file in CacheAndLogFiles().ToList())
        {
            try { File.Delete(file); }
            catch (Exception ex) when (ex is IOException or UnauthorizedAccessException) { failed++; }
        }
        return failed;
    }

    // Signs out of Google and Last.fm, deletes settings, cache, logs and the speech model. Antigravity hooks and startup stay as they are.
    public static async Task EraseEverythingAsync(ISecretStore? secrets = null, System.Net.Http.HttpClient? http = null)
    {
        // Boosted apps get their own volume back first. The file stays while an app is closed: pod puts that one back when it opens.
        try { await Task.Run(() => new SavedVolumes(LocalDir).PutBackEverything()); } catch (Exception) { }
        var store = secrets ?? CredentialManagerStore.Instance;
        using (var cts = new CancellationTokenSource(TimeSpan.FromSeconds(3)))
        {
            try { await CalendarSyncService.PurgeAllAsync(store, http ?? CalendarServices.SharedHttp, cts.Token); }
            catch (Exception) { }
        }
        try { LastFmCredentials.DeleteAll(store); } catch (Exception) { }
        ClearCacheAndLogs();
        Modules.Dictation.Recordings.DeleteAll();
        await Modules.Dictation.ModelStore.DeleteAllAsync();
        var paths = new HashSet<string>(StringComparer.OrdinalIgnoreCase)
        {
            PetConfig.GetConfigPath(),
            Path.Combine(RoamingDir, "config.json"),
            Path.Combine(LegacyDir, "config.json"),
            Path.Combine(RoamingDir, "native-capabilities.json"),
            Path.Combine(LegacyDir, "native-capabilities.json"),
            Path.Combine(LocalDir, "pomodoro.json")
        };
        foreach (string file in paths)
        {
            try { if (File.Exists(file)) File.Delete(file); }
            catch (Exception ex) when (ex is IOException or UnauthorizedAccessException) { }
        }
        try { Directory.Delete(Path.Combine(LocalDir, "calendar"), recursive: true); }
        catch (Exception ex) when (ex is IOException or UnauthorizedAccessException or DirectoryNotFoundException) { }
    }

    // Uninstall cleanup: erases all stored credentials, settings, caches, logs, Windows startup entry and empty data folders.
    public static async Task PurgeForUninstallAsync(ISecretStore? secrets = null, System.Net.Http.HttpClient? http = null, Action? disableStartup = null)
    {
        await EraseEverythingAsync(secrets, http);
        foreach (string file in new[] { "volume-boost.json", "volume-boost.json.bad", "volume-boost.json.new" })
        {
            try { File.Delete(Path.Combine(LocalDir, file)); }
            catch (Exception ex) when (ex is IOException or UnauthorizedAccessException) { }
        }
        try { (disableStartup ?? (() => StartupRegistration.SetEnabled(false)))(); } catch (Exception) { }
        foreach (string dir in new[] { RoamingDir, LegacyDir })
        {
            try
            {
                if (Directory.Exists(dir) && !Directory.EnumerateFileSystemEntries(dir).Any())
                    Directory.Delete(dir, recursive: false);
            }
            catch (Exception ex) when (ex is IOException or UnauthorizedAccessException or DirectoryNotFoundException) { }
        }
    }

    // Before uninstalling: pod is this same program, and so is its speech engine, so only this process is left running.
    public static void CloseOtherCopies(string? program = null)
    {
        string? exe = program ?? Environment.ProcessPath;
        foreach (var process in Process.GetProcessesByName(Path.GetFileNameWithoutExtension(exe) ?? ""))
        {
            using (process)
            {
                try
                {
                    if (process.Id == Environment.ProcessId || !string.Equals(process.MainModule?.FileName, exe, StringComparison.OrdinalIgnoreCase)) continue;
                    process.Kill();
                    process.WaitForExit(3000);
                }
                catch (Exception ex) when (ex is System.ComponentModel.Win32Exception or InvalidOperationException) { }
            }
        }
    }

    // Starts a fresh copy once this one has exited, then exits.
    public static void Restart()
    {
        string? exe = Environment.ProcessPath;
        if (exe == null) return;
        try
        {
            Process.Start(new ProcessStartInfo(exe) { UseShellExecute = false, ArgumentList = { "--restart-after", Environment.ProcessId.ToString() } });
        }
        catch (Exception ex) when (ex is System.ComponentModel.Win32Exception or InvalidOperationException) { }
        Application.Current?.Shutdown();
    }

    public static string FormatSize(long bytes) => bytes switch
    {
        < 1024 => $"{bytes} bytes",
        < 1024 * 1024 => $"{bytes / 1024.0:0} KB",
        _ => $"{bytes / (1024.0 * 1024.0):0.0} MB"
    };

    private static IEnumerable<string> SafeFiles(string dir, string searchPattern = "*")
    {
        try { return Directory.EnumerateFiles(dir, searchPattern, SearchOption.AllDirectories).ToList(); }
        catch (Exception ex) when (ex is IOException or UnauthorizedAccessException) { return Array.Empty<string>(); }
    }
}
