using System.Diagnostics;
using System.IO;
using System.Text.RegularExpressions;
using Microsoft.Win32;

namespace AgyPet.Native;

public static class AppLauncher
{
    private static readonly Regex ValidId = new(@"^[A-Za-z0-9._!\-]+$", RegexOptions.Compiled);

    public static bool LaunchApp(string appId)
    {
        if (string.IsNullOrWhiteSpace(appId) || !ValidId.IsMatch(appId)) return false;
        try
        {
            if (appId.Contains('!'))
            {
                var psi = new ProcessStartInfo("explorer.exe", $@"shell:AppsFolder\{appId}") { UseShellExecute = false };
                Process.Start(psi);
                return true;
            }

            string? exePath = FindAppPath(Registry.CurrentUser, appId) ?? FindAppPath(Registry.LocalMachine, appId);
            if (!string.IsNullOrEmpty(exePath) && File.Exists(exePath))
            {
                var psi = new ProcessStartInfo(exePath) { UseShellExecute = true };
                Process.Start(psi);
                return true;
            }
        }
        catch { }
        return false;
    }

    private static string? FindAppPath(RegistryKey hive, string exe)
    {
        try
        {
            using var key = hive.OpenSubKey($@"Software\Microsoft\Windows\CurrentVersion\App Paths\{exe}");
            var val = key?.GetValue(null) as string;
            if (string.IsNullOrWhiteSpace(val)) return null;
            return val.Trim('"');
        }
        catch { return null; }
    }
}
