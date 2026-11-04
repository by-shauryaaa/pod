using System.Runtime.InteropServices;
using System.Windows;

namespace AgyPet.Native;

// Connected displays, for Settings → Pod & tray → Display. Rects are physical pixels.
public sealed record DisplayInfo(string Device, bool Primary, Rect Bounds, Rect WorkArea);

public static class Displays
{
    [StructLayout(LayoutKind.Sequential)]
    private struct RECT { public int Left, Top, Right, Bottom; }

    [StructLayout(LayoutKind.Sequential, CharSet = CharSet.Unicode)]
    private struct MONITORINFOEX
    {
        public int cbSize;
        public RECT rcMonitor;
        public RECT rcWork;
        public uint dwFlags;
        [MarshalAs(UnmanagedType.ByValTStr, SizeConst = 32)] public string szDevice;
    }

    private delegate bool MonitorEnumProc(IntPtr hMonitor, IntPtr hdc, IntPtr lprcMonitor, IntPtr data);

    [DllImport("user32.dll")]
    private static extern bool EnumDisplayMonitors(IntPtr hdc, IntPtr lprcClip, MonitorEnumProc callback, IntPtr data);

    [DllImport("user32.dll", CharSet = CharSet.Unicode)]
    private static extern bool GetMonitorInfo(IntPtr hMonitor, ref MONITORINFOEX info);

    private const uint MONITORINFOF_PRIMARY = 1;

    public static IReadOnlyList<DisplayInfo> All()
    {
        var list = new List<DisplayInfo>();
        try
        {
            EnumDisplayMonitors(IntPtr.Zero, IntPtr.Zero, (h, _, _, _) =>
            {
                var mi = new MONITORINFOEX { cbSize = Marshal.SizeOf<MONITORINFOEX>() };
                if (GetMonitorInfo(h, ref mi))
                    list.Add(new DisplayInfo(mi.szDevice, (mi.dwFlags & MONITORINFOF_PRIMARY) != 0, ToRect(mi.rcMonitor), ToRect(mi.rcWork)));
                return true;
            }, IntPtr.Zero);
        }
        catch (Exception) { }
        // Main display first, then left to right.
        return list.OrderByDescending(d => d.Primary).ThenBy(d => d.Bounds.Left).ThenBy(d => d.Bounds.Top).ToList();
    }

    // "Main display", or "Display 2 · 2560 × 1440" by its place in All().
    public static string Label(DisplayInfo d, int index) =>
        d.Primary ? "Main display" : $"Display {index + 1} · {(int)d.Bounds.Width} × {(int)d.Bounds.Height}";

    private static Rect ToRect(RECT r) => new(r.Left, r.Top, r.Right - r.Left, r.Bottom - r.Top);
}
