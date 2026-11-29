using System;
using System.Runtime.InteropServices;
using System.Windows;
using System.Windows.Interop;
using System.Windows.Media;

namespace AgyPet.Views;

// A borderless, topmost window that never takes the pointer, for effects drawn over the desktop (snow, the edge
// light). Kept directly below the pod in z-order, so the pod always draws over it.
public class ClickThroughOverlayWindow : Window
{
    [DllImport("user32.dll", EntryPoint = "GetWindowLongPtr")] private static extern IntPtr GetWindowLongPtr(IntPtr hWnd, int nIndex);
    [DllImport("user32.dll", EntryPoint = "SetWindowLongPtr")] private static extern IntPtr SetWindowLongPtr(IntPtr hWnd, int nIndex, IntPtr value);
    [DllImport("user32.dll")] private static extern bool SetWindowPos(IntPtr hWnd, IntPtr hWndInsertAfter, int X, int Y, int cx, int cy, uint uFlags);

    private const int GWL_EXSTYLE = -20;
    private const long WS_EX_TRANSPARENT = 0x20, WS_EX_LAYERED = 0x80000, WS_EX_TOOLWINDOW = 0x80, WS_EX_NOACTIVATE = 0x08000000;
    private const uint SWP_NOMOVE = 0x2, SWP_NOSIZE = 0x1, SWP_NOACTIVATE = 0x10;
    private static readonly IntPtr HWND_TOPMOST = new(-1);

    public IntPtr Handle { get; private set; }

    public ClickThroughOverlayWindow()
    {
        WindowStyle = WindowStyle.None;
        ResizeMode = ResizeMode.NoResize;
        // WPF owns WS_EX_LAYERED only with AllowsTransparency, and Windows passes the pointer through a window
        // only when it is both layered and WS_EX_TRANSPARENT. A DWM-glass window without AllowsTransparency
        // would skip the per-frame readback, but WPF strips WS_EX_LAYERED from it and it swallows every click.
        AllowsTransparency = true;
        Background = Brushes.Transparent;
        ShowInTaskbar = false;
        ShowActivated = false;
        Topmost = true;
        Focusable = false;
        IsHitTestVisible = false;
        SourceInitialized += (_, _) => MakeClickThrough();
        ContentRendered += (_, _) => EnsureClickThrough();
        IsVisibleChanged += (_, _) => { if (IsVisible) EnsureClickThrough(); };
    }

    private void MakeClickThrough()
    {
        Handle = new WindowInteropHelper(this).Handle;
        // Keep the click-through styles whenever anything rewrites the extended style.
        HwndSource.FromHwnd(Handle)?.AddHook(KeepClickThrough);
        long ex = GetWindowLongPtr(Handle, GWL_EXSTYLE).ToInt64();
        SetWindowLongPtr(Handle, GWL_EXSTYLE, new IntPtr(ex | ClickThroughStyles));
    }

    private const long ClickThroughStyles = WS_EX_TRANSPARENT | WS_EX_LAYERED | WS_EX_TOOLWINDOW | WS_EX_NOACTIVATE;
    private const int WM_STYLECHANGING = 0x007C, WM_NCHITTEST = 0x0084, HTTRANSPARENT = -1;

    [StructLayout(LayoutKind.Sequential)]
    private struct StyleStruct { public uint StyleOld, StyleNew; }

    private static IntPtr KeepClickThrough(IntPtr hwnd, int msg, IntPtr wParam, IntPtr lParam, ref bool handled)
    {
        // wParam may arrive zero-extended (0xFFFFFFEC), so compare the low 32 bits.
        if (msg == WM_STYLECHANGING && unchecked((int)wParam.ToInt64()) == GWL_EXSTYLE)
        {
            var s = Marshal.PtrToStructure<StyleStruct>(lParam);
            s.StyleNew |= (uint)ClickThroughStyles;
            Marshal.StructureToPtr(s, lParam, false);
        }
        else if (msg == WM_NCHITTEST)
        {
            handled = true;
            return new IntPtr(HTTRANSPARENT);
        }
        return IntPtr.Zero;
    }

    // Puts the click-through styles back if anything removed them.
    public void EnsureClickThrough()
    {
        if (Handle == IntPtr.Zero || IsClickThrough) return;
        long ex = GetWindowLongPtr(Handle, GWL_EXSTYLE).ToInt64();
        SetWindowLongPtr(Handle, GWL_EXSTYLE, new IntPtr(ex | ClickThroughStyles));
    }

    public bool IsClickThrough => Handle != IntPtr.Zero
        && (GetWindowLongPtr(Handle, GWL_EXSTYLE).ToInt64() & (WS_EX_TRANSPARENT | WS_EX_LAYERED)) == (WS_EX_TRANSPARENT | WS_EX_LAYERED);

    // Keeps the overlay topmost but directly below the pod, so the pod and its cards always draw over it.
    public void PlaceBelow(IntPtr pod)
    {
        if (Handle == IntPtr.Zero) return;
        EnsureClickThrough();
        SetWindowPos(Handle, pod != IntPtr.Zero ? pod : HWND_TOPMOST, 0, 0, 0, 0, SWP_NOMOVE | SWP_NOSIZE | SWP_NOACTIVATE);
    }

    public void Place(Rect area)
    {
        if (Left != area.Left) Left = area.Left;
        if (Top != area.Top) Top = area.Top;
        if (Width != area.Width) Width = area.Width;
        if (Height != area.Height) Height = area.Height;
    }
}
