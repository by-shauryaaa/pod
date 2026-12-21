using System;
using System.Diagnostics;
using System.IO;
using System.Linq;

namespace AgyPet.Utils;

public static class AntigravityProbe
{
    // Tests point these at a throwaway folder.
    internal static string? HomeOverride;
    internal static string? LocalAppDataOverride;

    internal static string Home => HomeOverride ?? Environment.GetFolderPath(Environment.SpecialFolder.UserProfile);
    private static string LocalApp => LocalAppDataOverride ?? Environment.GetFolderPath(Environment.SpecialFolder.LocalApplicationData);

    private static string[] ExePaths() => new[]
    {
        Path.Combine(LocalApp, "Programs", "Antigravity", "Antigravity.exe"),
        Path.Combine(LocalApp, "Programs", "Antigravity IDE", "Antigravity IDE.exe")
    };

    // Antigravity's own data folder. Only Antigravity makes it, unlike ~/.gemini, which Gemini CLI uses too.
    internal static string DataDir => Path.Combine(Home, ".gemini", "antigravity");

    // True when Antigravity is on this PC: its app is installed, or it has left its data folder.
    public static bool IsInstalled()
    {
        try { return ExePaths().Any(File.Exists) || Directory.Exists(DataDir); }
        catch (Exception ex) when (ex is IOException or UnauthorizedAccessException) { return false; }
    }

    public static string DetectVersion()
    {
        try
        {
            string[] probePaths = ExePaths();

            foreach (string p in probePaths)
            {
                if (File.Exists(p))
                {
                    var vi = FileVersionInfo.GetVersionInfo(p);
                    string? ver = vi.ProductVersion ?? vi.FileVersion;
                    if (!string.IsNullOrWhiteSpace(ver)) return ver;
                }
            }

            // Check running processes
            var procs = Process.GetProcessesByName("language_server");
            try
            {
                if (procs.Length > 0 && procs[0].MainModule?.FileName is { Length: > 0 } procFileName)
                {
                    var vi = FileVersionInfo.GetVersionInfo(procFileName);
                    string? ver = vi.ProductVersion ?? vi.FileVersion;
                    if (!string.IsNullOrWhiteSpace(ver)) return ver;
                }
            }
            finally
            {
                foreach (var proc in procs) proc.Dispose();
            }
        }
        catch
        {
        }
        return "Not detected";
    }
}
