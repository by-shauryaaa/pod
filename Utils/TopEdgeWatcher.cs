using System;
using System.Runtime.InteropServices;
using System.Windows;
using System.Windows.Threading;

namespace AgyPet.Utils;

// Polls the cursor (every 100 ms, only while the top-centre trigger is on) because the pod window
// is hidden when nothing shows and cannot receive mouse events. A global hook or an invisible
// hot-zone window would cost more or block clicks at the screen edge.
public sealed class TopEdgeWatcher : IDisposable
{
    [StructLayout(LayoutKind.Sequential)]
    private struct POINT { public int X, Y; }

    [StructLayout(LayoutKind.Sequential)]
    private struct RECT { public int Left, Top, Right, Bottom; }

    [StructLayout(LayoutKind.Sequential)]
    private struct MONITORINFO { public int cbSize; public RECT rcMonitor, rcWork; public int dwFlags; }

    [DllImport("user32.dll")] private static extern bool GetCursorPos(out POINT pt);
    [DllImport("user32.dll")] private static extern IntPtr MonitorFromPoint(POINT pt, int flags);
    [DllImport("user32.dll")] private static extern bool GetMonitorInfo(IntPtr monitor, ref MONITORINFO info);

    // Pixels from the monitor's top edge that count as touching it.
    public const int EdgeTolerancePx = 2;

    private readonly DispatcherTimer _timer = new(DispatcherPriority.Background) { Interval = TimeSpan.FromMilliseconds(100) };
    private readonly Func<(double CenterX, double HalfWidth)?> _band;

    // band: the pod's centre and half-width in physical screen pixels, or null when unknown.
    public TopEdgeWatcher(Func<(double CenterX, double HalfWidth)?> band)
    {
        _band = band;
        _timer.Tick += (_, _) => Poll();
    }

    public event EventHandler? Touched;
    public bool IsRunning => _timer.IsEnabled;

    public void SetRunning(bool running)
    {
        if (running) _timer.Start();
        else _timer.Stop();
    }

    public static bool IsHit(Point cursor, Rect monitor, double centerX, double halfWidth) =>
        cursor.Y <= monitor.Top + EdgeTolerancePx && cursor.Y >= monitor.Top
        && Math.Abs(cursor.X - centerX) <= halfWidth;

    private void Poll()
    {
        if (_band() is not { } band || !GetCursorPos(out var pt)) return;
        var info = new MONITORINFO { cbSize = Marshal.SizeOf<MONITORINFO>() };
        if (!GetMonitorInfo(MonitorFromPoint(pt, 2 /* MONITOR_DEFAULTTONEAREST */), ref info)) return;
        var monitor = new Rect(info.rcMonitor.Left, info.rcMonitor.Top, info.rcMonitor.Right - info.rcMonitor.Left, info.rcMonitor.Bottom - info.rcMonitor.Top);
        if (IsHit(new Point(pt.X, pt.Y), monitor, band.CenterX, band.HalfWidth)) Touched?.Invoke(this, EventArgs.Empty);
    }

    public void Dispose() => _timer.Stop();
}
