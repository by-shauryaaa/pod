using System.Diagnostics;
using System.Runtime.InteropServices;
using System.Text;
using AgyPet.Modules.Music;

namespace AgyPet.Native;

// Visible, titled top-level windows with their process name and package family.
public static class AppWindows
{
    private delegate bool EnumWindowsProc(IntPtr hWnd, IntPtr lParam);
    [DllImport("user32.dll")] private static extern bool EnumWindows(EnumWindowsProc lpEnumFunc, IntPtr lParam);
    [DllImport("user32.dll")] private static extern uint GetWindowThreadProcessId(IntPtr hWnd, out uint processId);
    [DllImport("user32.dll", CharSet = CharSet.Unicode)] private static extern int GetWindowText(IntPtr hWnd, StringBuilder text, int maxCount);
    [DllImport("user32.dll")] private static extern int GetWindowTextLength(IntPtr hWnd);
    [DllImport("user32.dll")] private static extern bool IsWindowVisible(IntPtr hWnd);
    [DllImport("user32.dll")] private static extern IntPtr GetWindow(IntPtr hWnd, uint command);
    [DllImport("kernel32.dll", SetLastError = true)] private static extern IntPtr OpenProcess(uint access, bool inherit, uint processId);
    [DllImport("kernel32.dll")] private static extern bool CloseHandle(IntPtr handle);
    [DllImport("kernel32.dll", CharSet = CharSet.Unicode)] private static extern int GetPackageFamilyName(IntPtr process, ref uint length, StringBuilder? name);
    private const uint GW_OWNER = 4, PROCESS_QUERY_LIMITED_INFORMATION = 0x1000;

    public static List<AppWindowInfo> List()
    {
        var windows = new List<AppWindowInfo>();
        var processes = new Dictionary<uint, (string Name, string? Family)>();
        EnumWindows((hWnd, _) =>
        {
            if (!IsWindowVisible(hWnd) || GetWindow(hWnd, GW_OWNER) != IntPtr.Zero) return true;
            int length = GetWindowTextLength(hWnd);
            if (length == 0) return true;
            var title = new StringBuilder(length + 1);
            GetWindowText(hWnd, title, title.Capacity);
            GetWindowThreadProcessId(hWnd, out uint pid);
            if (!processes.TryGetValue(pid, out var process)) processes[pid] = process = Describe(pid);
            if (process.Name.Length > 0) windows.Add(new AppWindowInfo(hWnd, pid, process.Name, process.Family, title.ToString()));
            return true;
        }, IntPtr.Zero);
        return windows;
    }

    public static (string Name, string? Family) Describe(uint pid)
    {
        string name = "";
        try { using var process = Process.GetProcessById((int)pid); name = process.ProcessName; }
        catch (Exception ex) when (ex is ArgumentException or InvalidOperationException or System.ComponentModel.Win32Exception) { }
        return (name, PackageFamily(pid));
    }

    private static string? PackageFamily(uint pid)
    {
        IntPtr handle = OpenProcess(PROCESS_QUERY_LIMITED_INFORMATION, false, pid);
        if (handle == IntPtr.Zero) return null;
        try
        {
            uint length = 0;
            if (GetPackageFamilyName(handle, ref length, null) != 122 /* ERROR_INSUFFICIENT_BUFFER */ || length == 0) return null;
            var name = new StringBuilder((int)length);
            return GetPackageFamilyName(handle, ref length, name) == 0 ? name.ToString() : null;
        }
        finally { CloseHandle(handle); }
    }
}

// Brings a media session's app to the front: packaged apps through the shell's activation manager,
// desktop apps (and browsers) through their window, preferring the one whose title names the song.
public static class AppActivator
{
    [ComImport, Guid("2e941141-7f97-4756-ba1d-9decde894a3d"), InterfaceType(ComInterfaceType.InterfaceIsIUnknown)]
    private interface IApplicationActivationManager
    {
        [PreserveSig] int ActivateApplication([MarshalAs(UnmanagedType.LPWStr)] string appUserModelId,
            [MarshalAs(UnmanagedType.LPWStr)] string? arguments, int options, out uint processId);
    }
    [ComImport, Guid("45BA127D-10A8-46EA-8AB7-56EA9078943C")] private class ApplicationActivationManager { }

    public static void Activate(string appId, string trackTitle)
    {
        var window = MediaAppMatch.BestWindow(appId, trackTitle, AppWindows.List());
        if (window != null) { AntigravityWindow.BringToForeground(window.Handle); return; }
        if (MediaAppMatch.Parse(appId).PackageFamily == null) return;
        var manager = (IApplicationActivationManager)new ApplicationActivationManager();
        try { manager.ActivateApplication(appId, null, 0, out _); }
        finally { Marshal.ReleaseComObject(manager); }
    }
}
