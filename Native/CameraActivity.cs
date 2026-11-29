using Microsoft.Win32;

namespace AgyPet.Native;

// Whether any app is using a camera right now. Windows records camera use per app under the privacy consent
// store: while an app holds the camera its LastUsedTimeStop is 0 and LastUsedTimeStart is set. Packaged apps
// have a key each; desktop apps sit under NonPackaged, one key per executable.
public static class CameraActivity
{
    private const string WebcamKey = @"Software\Microsoft\Windows\CurrentVersion\CapabilityAccessManager\ConsentStore\webcam";

    public static bool IsInUse() => InUse(Registry.CurrentUser) || InUse(Registry.LocalMachine);

    public static bool IsActive(object? start, object? stop) => AsLong(start) > 0 && AsLong(stop) == 0;

    private static bool InUse(RegistryKey hive)
    {
        try
        {
            using var root = hive.OpenSubKey(WebcamKey);
            return root != null && AnyActive(root, nested: false);
        }
        catch (Exception) { return false; }
    }

    private static bool AnyActive(RegistryKey key, bool nested)
    {
        foreach (string name in key.GetSubKeyNames())
        {
            try
            {
                using var sub = key.OpenSubKey(name);
                if (sub == null) continue;
                if (IsActive(sub.GetValue("LastUsedTimeStart"), sub.GetValue("LastUsedTimeStop"))) return true;
                if (!nested && name.Equals("NonPackaged", StringComparison.OrdinalIgnoreCase) && AnyActive(sub, nested: true)) return true;
            }
            catch (Exception) { }
        }
        return false;
    }

    private static long AsLong(object? value) => value switch
    {
        long l => l,
        int i => i,
        byte[] { Length: 8 } bytes => BitConverter.ToInt64(bytes, 0),
        _ => 0
    };
}
