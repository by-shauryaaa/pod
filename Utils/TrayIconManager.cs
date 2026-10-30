using System;
using System.Diagnostics;
using System.IO;
using System.Runtime.InteropServices;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Interop;
using AgyPet.Utils;

namespace AgyPet.Utils;

public sealed class TrayIconManager : IDisposable
{
    private const int WM_USER = 0x0400;
    public const int WM_TRAYICON = WM_USER + 1024;

    private const int NIM_ADD = 0x00000000;
    private const int NIM_MODIFY = 0x00000001;
    private const int NIM_DELETE = 0x00000002;

    private const int NIF_MESSAGE = 0x00000001;
    private const int NIF_ICON = 0x00000002;
    private const int NIF_TIP = 0x00000004;

    private const int WM_LBUTTONUP = 0x0202;
    private const int WM_LBUTTONDBLCLK = 0x0203;
    private const int WM_RBUTTONUP = 0x0205;
    private const int WM_CONTEXTMENU = 0x007B;

    [StructLayout(LayoutKind.Sequential, CharSet = CharSet.Unicode)]
    private struct NOTIFYICONDATA
    {
        public int cbSize;
        public IntPtr hWnd;
        public int uID;
        public int uFlags;
        public int uCallbackMessage;
        public IntPtr hIcon;
        [MarshalAs(UnmanagedType.ByValTStr, SizeConst = 128)]
        public string szTip;
        public int dwState;
        public int dwStateMask;
        [MarshalAs(UnmanagedType.ByValTStr, SizeConst = 256)]
        public string szInfo;
        public int uTimeoutOrVersion;
        [MarshalAs(UnmanagedType.ByValTStr, SizeConst = 64)]
        public string szInfoTitle;
        public int dwInfoFlags;
        public Guid guidItem;
        public IntPtr hBalloonIcon;
    }

    [DllImport("shell32.dll", CharSet = CharSet.Unicode)]
    private static extern bool Shell_NotifyIcon(int dwMessage, ref NOTIFYICONDATA lpData);

    [DllImport("shell32.dll", CharSet = CharSet.Auto)]
    private static extern int ExtractIconEx(string lpszFile, int nIconIndex, out IntPtr phiconLarge, out IntPtr phiconSmall, int nIcons);

    [DllImport("user32.dll")]
    private static extern bool DestroyIcon(IntPtr hIcon);

    [DllImport("user32.dll")]
    private static extern IntPtr LoadIcon(IntPtr hInstance, IntPtr lpIconName);

    [DllImport("user32.dll", CharSet = CharSet.Auto)]
    private static extern IntPtr LoadImage(IntPtr hinst, string lpszName, uint uType, int cxDesired, int cyDesired, uint fuLoad);

    [DllImport("user32.dll")]
    private static extern bool SetForegroundWindow(IntPtr hWnd);

    private readonly Window _window;
    private readonly Action _openSettings;
    private readonly Action _exitApp;
    private readonly Action? _clicked;
    private bool _ignoreNextUp;
    private IntPtr _hwnd;
    private IntPtr _hIcon;
    private bool _isAdded;
    private NOTIFYICONDATA _nid;

    public TrayIconManager(Window window, Action openSettings, Action exitApp, Action? clicked = null)
    {
        _window = window;
        _openSettings = openSettings;
        _exitApp = exitApp;
        _clicked = clicked;
    }

    public void Initialize()
    {
        _hwnd = new WindowInteropHelper(_window).EnsureHandle();
        var source = HwndSource.FromHwnd(_hwnd);
        source?.AddHook(WndProc);

        _hIcon = LoadAppIcon();

        _nid = new NOTIFYICONDATA
        {
            cbSize = Marshal.SizeOf<NOTIFYICONDATA>(),
            hWnd = _hwnd,
            uID = 1001,
            uFlags = NIF_MESSAGE | NIF_ICON | NIF_TIP,
            uCallbackMessage = WM_TRAYICON,
            hIcon = _hIcon,
            szTip = "agPod"
        };
    }

    public void SetVisible(bool visible)
    {
        if (visible && !_isAdded)
        {
            if (_nid.cbSize == 0) Initialize();
            _isAdded = Shell_NotifyIcon(NIM_ADD, ref _nid);
        }
        else if (!visible && _isAdded)
        {
            Shell_NotifyIcon(NIM_DELETE, ref _nid);
            _isAdded = false;
        }
    }

    private IntPtr LoadAppIcon()
    {
        try
        {
            string? exe = Environment.ProcessPath;
            if (!string.IsNullOrEmpty(exe) && File.Exists(exe))
            {
                if (ExtractIconEx(exe, 0, out _, out IntPtr hSmall, 1) > 0 && hSmall != IntPtr.Zero)
                {
                    return hSmall;
                }
            }

            string baseDir = AppContext.BaseDirectory;
            string[] possibleIcoPaths = new[]
            {
                Path.Combine(baseDir, "Assets", "app.ico"),
                Path.Combine(baseDir, "app.ico"),
                Path.Combine(Environment.CurrentDirectory, "Assets", "app.ico")
            };

            foreach (var path in possibleIcoPaths)
            {
                if (File.Exists(path))
                {
                    IntPtr hImg = LoadImage(IntPtr.Zero, path, 1 /* IMAGE_ICON */, 16, 16, 0x00000010 /* LR_LOADFROMFILE */);
                    if (hImg != IntPtr.Zero) return hImg;
                }
            }
        }
        catch { }

        // Fallback to default application icon
        return LoadIcon(IntPtr.Zero, (IntPtr)32512);
    }

    private IntPtr WndProc(IntPtr hwnd, int msg, IntPtr wParam, IntPtr lParam, ref bool handled)
    {
        if (msg == WM_TRAYICON)
        {
            int mouseMsg = (int)lParam.ToInt64() & 0xFFFF;
            if (mouseMsg == WM_LBUTTONUP)
            {
                // The release that ends a double-click must not toggle the AOD a second time.
                if (_ignoreNextUp) _ignoreNextUp = false;
                else _clicked?.Invoke();
                handled = true;
            }
            else if (mouseMsg == WM_LBUTTONDBLCLK)
            {
                _ignoreNextUp = true;
                _openSettings();
                handled = true;
            }
            else if (mouseMsg == WM_RBUTTONUP || mouseMsg == WM_CONTEXTMENU)
            {
                ShowContextMenu();
                handled = true;
            }
        }
        return IntPtr.Zero;
    }

    public void SetTooltip(string text)
    {
        if (_nid.cbSize == 0) return;
        _nid.szTip = text.Length > 127 ? text.Substring(0, 127) : text;
        _nid.uFlags |= NIF_TIP;
        if (_isAdded)
        {
            Shell_NotifyIcon(NIM_MODIFY, ref _nid);
        }
    }

    private void ShowContextMenu()
    {
        ThemeHelper.ApplyMenuTheme(Application.Current.Resources);
        var menu = AgyPet.Controls.PodMenus.BuildTray((AgyPet.MainWindow)_window, _openSettings, _exitApp);
        SetForegroundWindow(_hwnd);
        menu.IsOpen = true;
    }

    public void Dispose()
    {
        if (_isAdded)
        {
            Shell_NotifyIcon(NIM_DELETE, ref _nid);
            _isAdded = false;
        }

        if (_hIcon != IntPtr.Zero)
        {
            try { DestroyIcon(_hIcon); } catch { }
            _hIcon = IntPtr.Zero;
        }
    }
}
