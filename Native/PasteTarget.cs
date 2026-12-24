using System;
using System.ComponentModel;
using System.IO;
using System.Linq;
using System.Runtime.InteropServices;
using System.Text;
using System.Threading.Tasks;
using System.Windows.Automation;

namespace AgyPet.Native;

public enum PasteKeys { CtrlV, CtrlShiftV, ShiftInsert }

// What is known about the place the text would go. "Nowhere" only when that's certain: wrongly refusing is worse than a paste that fails.
internal sealed record PasteTarget(nint Window, bool Nowhere, bool IsPassword, PasteKeys Keys)
{
    [DllImport("user32.dll")] private static extern nint GetForegroundWindow();
    [DllImport("user32.dll", CharSet = CharSet.Unicode)] private static extern int GetClassNameW(nint window, StringBuilder name, int size);
    [DllImport("user32.dll")] private static extern uint GetWindowThreadProcessId(nint window, out int processId);
    [DllImport("user32.dll")] private static extern bool GetGUIThreadInfo(uint thread, ref GuiThreadInfo info);
    [DllImport("user32.dll")] private static extern nint GetWindowLongPtrW(nint window, int index);
    [DllImport("kernel32.dll", SetLastError = true)] private static extern nint OpenProcess(uint access, bool inherit, int processId);
    [DllImport("kernel32.dll")] private static extern bool CloseHandle(nint handle);
    [DllImport("kernel32.dll", CharSet = CharSet.Unicode)] private static extern bool QueryFullProcessImageNameW(nint process, int flags, StringBuilder name, ref int size);
    [DllImport("advapi32.dll", SetLastError = true)] private static extern bool OpenProcessToken(nint process, uint access, out nint token);
    [DllImport("advapi32.dll")] private static extern bool GetTokenInformation(nint token, int kind, out int value, int size, out int needed);

    [StructLayout(LayoutKind.Sequential)]
    private struct GuiThreadInfo { public int Size, Flags; public nint Active, Focus, Capture, MenuOwner, MoveSize, Caret; public int Left, Top, Right, Bottom; }

    private const uint QueryLimited = 0x1000, TokenQuery = 8;
    private const int TokenElevation = 20, AccessDenied = 5, Style = -16, ReadOnlyEdit = 0x800, PasswordEdit = 0x20;
    private static readonly TimeSpan AskFor = TimeSpan.FromMilliseconds(100);
    private static readonly PasteTarget None = new(0, true, false, PasteKeys.CtrlV);

    // May take up to AskFor, so not on the UI thread.
    public static PasteTarget Look()
    {
        nint window = GetForegroundWindow();
        if (window == 0) return None;
        uint thread = GetWindowThreadProcessId(window, out int processId);
        string kind = ClassOf(window);
        var gui = new GuiThreadInfo { Size = Marshal.SizeOf<GuiThreadInfo>() };
        nint focus = GetGUIThreadInfo(thread, ref gui) ? gui.Focus : 0;
        string focusKind = focus == 0 ? "" : ClassOf(focus);

        var (elevated, exe) = Describe(processId);
        var target = new PasteTarget(window, false, false, KeysFor(exe));
        if (elevated && !Environment.IsPrivilegedProcess) return target with { Nowhere = true };

        // Plain Windows text boxes answer at once, including the one for renaming a file on the desktop.
        if (focusKind == "Edit" || focusKind.StartsWith("RichEdit", StringComparison.OrdinalIgnoreCase))
        {
            long style = GetWindowLongPtrW(focus, Style);
            return target with { Nowhere = (style & ReadOnlyEdit) != 0, IsPassword = (style & PasswordEdit) != 0 };
        }
        if (kind is "Progman" or "WorkerW" or "Shell_TrayWnd" or "Shell_SecondaryTrayWnd") return target with { Nowhere = true };
        // Asking a browser or an Electron app makes it switch on its screen reader support, which slows it down until it's
        // restarted, and VS Code then asks if you use a screen reader. So they aren't asked.
        if (kind.StartsWith("Chrome_WidgetWin", StringComparison.Ordinal) || kind.StartsWith("Mozilla", StringComparison.Ordinal)) return target;

        var ask = Task.Run(AskFocusedElement);
        var (nowhere, password) = ask.Wait(AskFor) ? ask.Result : default;
        return target with { Nowhere = nowhere, IsPassword = password };
    }

    private static (bool Nowhere, bool Password) AskFocusedElement()
    {
        try
        {
            var element = AutomationElement.FocusedElement;
            if (element == null) return default;
            var info = element.Current;
            if (info.IsPassword) return (false, true);
            bool hasValue = element.TryGetCurrentPattern(ValuePattern.Pattern, out object pattern);
            bool readOnly = hasValue && ((ValuePattern)pattern).Current.IsReadOnly;
            return (IsNowhere(info.ControlType, hasValue, readOnly), false);
        }
        catch (Exception ex) when (ex is ElementNotAvailableException or COMException or InvalidOperationException or TimeoutException or Win32Exception or UnauthorizedAccessException) { return default; }
    }

    // Things that never take text. Lists of cells aren't here: that's how Excel describes its sheet.
    internal static bool IsNowhere(ControlType type, bool hasValue, bool readOnly) =>
        type == ControlType.Edit ? readOnly
        : (!hasValue || readOnly) && new[] { ControlType.Button, ControlType.CheckBox, ControlType.RadioButton, ControlType.ListItem, ControlType.TreeItem,
            ControlType.MenuItem, ControlType.TabItem, ControlType.Slider, ControlType.Hyperlink }.Contains(type);

    internal static PasteKeys KeysFor(string exe) => exe.ToLowerInvariant() switch
    {
        "windowsterminal" or "alacritty" or "wezterm-gui" or "kitty" => PasteKeys.CtrlShiftV,
        "mintty" or "putty" => PasteKeys.ShiftInsert,
        _ => PasteKeys.CtrlV
    };

    private static string ClassOf(nint window)
    {
        var name = new StringBuilder(256);
        GetClassNameW(window, name, name.Capacity);
        return name.ToString();
    }

    // Windows drops keys sent to an app that runs as administrator, and won't let pod look at its rights either.
    internal static (bool Elevated, string Exe) Describe(int processId)
    {
        nint process = OpenProcess(QueryLimited, false, processId);
        if (process == 0) return (Marshal.GetLastWin32Error() == AccessDenied, "");
        try
        {
            var path = new StringBuilder(1024);
            int length = path.Capacity;
            string exe = QueryFullProcessImageNameW(process, 0, path, ref length) ? Path.GetFileNameWithoutExtension(path.ToString()) : "";
            if (!OpenProcessToken(process, TokenQuery, out nint token)) return (Marshal.GetLastWin32Error() == AccessDenied, exe);
            try { return (GetTokenInformation(token, TokenElevation, out int elevated, sizeof(int), out _) && elevated != 0, exe); }
            finally { CloseHandle(token); }
        }
        finally { CloseHandle(process); }
    }
}
