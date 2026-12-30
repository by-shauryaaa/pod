using System.Reflection;
using System.Runtime.InteropServices;
using Microsoft.Win32;

namespace AgyPet.Native;

// Whether Windows Update needs a restart to finish.
internal static class WindowsUpdateRestart
{
    public const string Key = @"SOFTWARE\Microsoft\Windows\CurrentVersion\WindowsUpdate\Auto Update";

    // The key is only there while a restart is needed. Windows Update itself is asked only then, since that loads its library.
    public static bool IsNeeded()
    {
        if (!IsMarked()) return false;
        object? info = null;
        try
        {
            var type = Type.GetTypeFromProgID("Microsoft.Update.SystemInfo");
            info = type == null ? null : Activator.CreateInstance(type);
            return info == null || type!.InvokeMember("RebootRequired", BindingFlags.GetProperty, null, info, null) is true;
        }
        catch (Exception ex) when (ex is COMException or TargetInvocationException or UnauthorizedAccessException) { return true; }
        finally { if (info != null) Marshal.FinalReleaseComObject(info); }
    }

    public static bool IsMarked()
    {
        try { using var key = Registry.LocalMachine.OpenSubKey(Key + @"\RebootRequired"); return key != null; }
        catch (Exception) { return false; }
    }
}
