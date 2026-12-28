using System.Diagnostics;
using System.IO;
using Microsoft.Win32;

namespace AgyPet.Native;

// One app using the microphone or a camera. App is its key in Windows' record: a package family name, or the path of
// its exe with # for \. Started tells one use from the next.
internal readonly record struct DeviceUser(bool Camera, string App, long Started);

// Who is using the microphone or a camera right now. Windows records it per app under the privacy consent store: while
// an app holds the device its LastUsedTimeStop is 0 and LastUsedTimeStart is set. Packaged apps have a key each;
// desktop apps sit under NonPackaged, one key per executable.
internal static class DeviceUse
{
    private const string Store = @"Software\Microsoft\Windows\CurrentVersion\CapabilityAccessManager\ConsentStore\";
    public const string CameraKey = Store + "webcam", MicrophoneKey = Store + "microphone";

    public static IEnumerable<DeviceUser> Users(bool camera)
    {
        foreach (var hive in new[] { Registry.CurrentUser, Registry.LocalMachine })
            foreach (var user in Under(hive, camera ? CameraKey : MicrophoneKey, camera, nested: false)) yield return user;
    }

    private static IEnumerable<DeviceUser> Under(RegistryKey parent, string path, bool camera, bool nested)
    {
        using var key = Open(parent, path);
        if (key == null) yield break;
        foreach (string name in Names(key))
        {
            if (!nested && name.Equals("NonPackaged", StringComparison.OrdinalIgnoreCase))
            {
                foreach (var user in Under(key, name, camera, nested: true)) yield return user;
                continue;
            }
            if (Started(key, name) is > 0 and var started) yield return new DeviceUser(camera, name, started);
        }
    }

    public static bool IsActive(object? start, object? stop) => AsLong(start) > 0 && AsLong(stop) == 0;

    // 0 when it isn't being used.
    private static long Started(RegistryKey parent, string name)
    {
        try
        {
            using var app = parent.OpenSubKey(name);
            object? start = app?.GetValue("LastUsedTimeStart");
            return start != null && IsActive(start, app!.GetValue("LastUsedTimeStop")) ? AsLong(start) : 0;
        }
        catch (Exception) { return 0; }
    }

    private static RegistryKey? Open(RegistryKey parent, string path)
    {
        try { return parent.OpenSubKey(path); }
        catch (Exception) { return null; }
    }

    private static string[] Names(RegistryKey key)
    {
        try { return key.GetSubKeyNames(); }
        catch (Exception) { return Array.Empty<string>(); }
    }

    private static long AsLong(object? value) => value switch
    {
        long l => l,
        int i => i,
        byte[] { Length: 8 } bytes => BitConverter.ToInt64(bytes, 0),
        _ => 0
    };

    // pod itself, and Windows' own background services.
    public static bool IsOwn(string app) =>
        app.EndsWith(@"#System32#svchost.exe", StringComparison.OrdinalIgnoreCase)
        || string.Equals(app, Environment.ProcessPath?.Replace('\\', '#'), StringComparison.OrdinalIgnoreCase);

    // Reads the app's file or asks the shell, so not on the main thread.
    public static string NameOf(string app)
    {
        if (app.Contains('#'))
        {
            string path = app.Replace('#', '\\');
            try
            {
                if (FileVersionInfo.GetVersionInfo(path).FileDescription is { } said && !string.IsNullOrWhiteSpace(said)) return said.Trim();
            }
            catch (Exception ex) when (ex is IOException or UnauthorizedAccessException or ArgumentException) { }
            return Path.GetFileNameWithoutExtension(path);
        }
        // Most Store apps call their one app "App".
        if (AppDisplayNames.Lookup(app + "!App") is { } name) return name;
        string family = app.Split('_')[0];
        return System.Text.RegularExpressions.Regex.Replace(family[(family.LastIndexOf('.') + 1)..], "(?<=[a-z])(?=[A-Z])", " ");
    }
}
