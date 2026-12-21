using System;
using System.IO;
using System.Linq;
using System.Runtime.InteropServices;
using System.Text;

namespace AgyPet.Utils;

// Writes timestamped crash reports to %APPDATA%\agPod and keeps only the newest MaxFiles entries.
public static class CrashLog
{
    public const int MaxFiles = 10;

    public static string? Write(string source, Exception? exception, string? rawText = null, string? dirOverride = null, DateTime? utcNow = null)
    {
        try
        {
            string dir = dirOverride ?? Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.ApplicationData), "agPod");
            Directory.CreateDirectory(dir);

            DateTime now = utcNow ?? DateTime.UtcNow;
            string stamp = now.ToString("yyyyMMdd-HHmmss-fff");
            string path = Path.Combine(dir, $"crash-{stamp}.log");
            for (int n = 1; File.Exists(path); n++)
            {
                path = Path.Combine(dir, $"crash-{stamp}-{n}.log");
            }

            string version = typeof(CrashLog).Assembly.GetName().Version?.ToString(3) ?? "unknown";
            var sb = new StringBuilder();
            sb.AppendLine($"agPod {version} ({RuntimeInformation.OSArchitecture}, {Environment.OSVersion.VersionString})");
            sb.AppendLine($"Time (UTC): {now:O}");
            sb.AppendLine($"Source: {source}");
            sb.AppendLine();
            sb.AppendLine(exception?.ToString() ?? rawText ?? "Unknown exception");

            File.WriteAllText(path, sb.ToString());
            PruneOld(dir);
            return path;
        }
        catch
        {
            return null;
        }
    }

    private static void PruneOld(string dir)
    {
        try
        {
            var files = Directory.EnumerateFiles(dir, "crash-*.log")
                .OrderByDescending(Path.GetFileName, StringComparer.Ordinal)
                .Skip(MaxFiles)
                .ToList();
            foreach (string old in files)
            {
                try { File.Delete(old); }
                catch (Exception ex) when (ex is IOException or UnauthorizedAccessException) { }
            }
        }
        catch { }
    }
}
