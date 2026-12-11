using System;
using System.Diagnostics;
using System.IO;

namespace AgyPet.Utils;

public static class AntigravityProbe
{
    public static string DetectVersion()
    {
        try
        {
            string localApp = Environment.GetFolderPath(Environment.SpecialFolder.LocalApplicationData);
            string[] probePaths = new[]
            {
                Path.Combine(localApp, "Programs", "Antigravity", "Antigravity.exe"),
                Path.Combine(localApp, "Programs", "Antigravity IDE", "Antigravity IDE.exe")
            };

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
