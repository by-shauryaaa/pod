using System.Collections.Concurrent;
using System.Runtime.InteropServices;

namespace AgyPet.Native;

// An app's name as the Start menu shows it, from its AppUserModelID ("AppleInc.AppleMusicWin_…!App" → "Apple Music",
// a Zen/Firefox install hash → "Zen Browser"). Null when the shell doesn't know the ID. Cached for the session.
public static class AppDisplayNames
{
    private static readonly ConcurrentDictionary<string, string?> Cache = new(StringComparer.OrdinalIgnoreCase);

    public static string? Lookup(string appId)
    {
        if (string.IsNullOrWhiteSpace(appId) || appId.IndexOfAny(new[] { '\\', '/', ':' }) >= 0) return null;
        return Cache.GetOrAdd(appId, Resolve);
    }

    private static string? Resolve(string appId)
    {
        IShellItem? item = null;
        try
        {
            var iid = typeof(IShellItem).GUID;
            if (SHCreateItemFromParsingName(@"shell:AppsFolder\" + appId, IntPtr.Zero, ref iid, out item) != 0 || item == null) return null;
            if (item.GetDisplayName(0 /* SIGDN_NORMALDISPLAY */, out IntPtr name) != 0 || name == IntPtr.Zero) return null;
            try
            {
                string? display = Marshal.PtrToStringUni(name);
                // An unknown ID can come back as itself; that's no better than the caller's own fallback.
                return string.IsNullOrWhiteSpace(display) || string.Equals(display, appId, StringComparison.OrdinalIgnoreCase) ? null : display;
            }
            finally { Marshal.FreeCoTaskMem(name); }
        }
        catch (Exception ex) when (ex is COMException or InvalidCastException or ArgumentException) { return null; }
        finally { if (item != null) Marshal.ReleaseComObject(item); }
    }

    [DllImport("shell32.dll", CharSet = CharSet.Unicode)]
    private static extern int SHCreateItemFromParsingName(string path, IntPtr bindContext, ref Guid iid, out IShellItem item);

    [ComImport, Guid("43826d1e-e718-42ee-bc55-a1e261c37bfe"), InterfaceType(ComInterfaceType.InterfaceIsIUnknown)]
    private interface IShellItem
    {
        [PreserveSig] int BindToHandler(IntPtr bindContext, ref Guid handler, ref Guid iid, out IntPtr result);
        [PreserveSig] int GetParent(out IShellItem parent);
        [PreserveSig] int GetDisplayName(uint form, out IntPtr name);
    }
}
