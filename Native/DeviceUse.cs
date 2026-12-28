using System.Diagnostics;
using System.IO;
using System.Runtime.InteropServices;
using System.Text;

namespace AgyPet.Native;

// One app using the microphone or a camera. App is a package family name, or the path of its exe. Started tells one use
// from the next.
internal readonly record struct DeviceUser(bool Camera, string App, long Started);

// Which app a process belongs to, and what it's called.
internal static class DeviceUse
{
    [StructLayout(LayoutKind.Sequential)] private struct BasicInformation { public nint Exit, Peb, Affinity, Priority, Id, Parent; }
    [DllImport("kernel32.dll")] private static extern nint OpenProcess(uint access, bool inherit, uint processId);
    [DllImport("kernel32.dll")] private static extern bool CloseHandle(nint handle);
    [DllImport("kernel32.dll", CharSet = CharSet.Unicode)] private static extern bool QueryFullProcessImageName(nint process, uint flags, StringBuilder path, ref uint length);
    [DllImport("kernel32.dll", CharSet = CharSet.Unicode)] private static extern int GetPackageFamilyName(nint process, ref uint length, StringBuilder name);
    [DllImport("ntdll.dll")] private static extern int NtQueryInformationProcess(nint process, int what, out BasicInformation information, int size, out int needed);

    // "" when Windows won't say, or it has gone.
    public static string AppOf(uint process)
    {
        for (int i = 0; ; i++)
        {
            nint handle = process == 0 ? 0 : OpenProcess(0x1000 /* limited information */, false, process);
            if (handle == 0) return "";
            try
            {
                uint length = 256;
                var text = new StringBuilder((int)length);
                if (GetPackageFamilyName(handle, ref length, text) == 0) return text.ToString();
                length = 1024;
                text = new StringBuilder((int)length);
                if (!QueryFullProcessImageName(handle, 0, text, ref length)) return "";
                string path = text.ToString();
                // Apps made of a web page, like Teams, leave the call to WebView2. The app is the one that started it.
                if (i == 8 || !path.EndsWith(@"\msedgewebview2.exe", StringComparison.OrdinalIgnoreCase)
                    || NtQueryInformationProcess(handle, 0, out var about, Marshal.SizeOf<BasicInformation>(), out _) != 0) return path;
                process = (uint)about.Parent;
            }
            finally { CloseHandle(handle); }
        }
    }

    // pod itself, and Windows' own background services.
    public static bool IsOwn(string app) =>
        app.EndsWith(@"\System32\svchost.exe", StringComparison.OrdinalIgnoreCase)
        || string.Equals(app, Environment.ProcessPath, StringComparison.OrdinalIgnoreCase);

    // Reads the app's file or asks the shell, so not on the main thread.
    public static string NameOf(string app)
    {
        if (app.Contains('\\'))
        {
            try
            {
                if (FileVersionInfo.GetVersionInfo(app).FileDescription is { } said && !string.IsNullOrWhiteSpace(said)) return said.Trim();
            }
            catch (Exception ex) when (ex is IOException or UnauthorizedAccessException or ArgumentException) { }
            return Path.GetFileNameWithoutExtension(app);
        }
        // Most Store apps call their one app "App".
        if (AppDisplayNames.Lookup(app + "!App") is { } name) return name;
        string family = app.Split('_')[0];
        return System.Text.RegularExpressions.Regex.Replace(family[(family.LastIndexOf('.') + 1)..], "(?<=[a-z])(?=[A-Z])", " ");
    }
}
