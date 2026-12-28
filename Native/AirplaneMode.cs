using Microsoft.Win32;

namespace AgyPet.Native;

internal static class AirplaneMode
{
    public const string Key = @"SYSTEM\CurrentControlSet\Control\RadioManagement\SystemRadioState";

    // Undocumented: 0 is off. Unreadable counts as off.
    public static bool IsOn()
    {
        try { using var key = Registry.LocalMachine.OpenSubKey(Key); return key?.GetValue(null) is int state && state != 0; }
        catch (Exception) { return false; }
    }
}
