using System;
using System.Collections.Generic;
using System.Diagnostics;
using System.Runtime.InteropServices;
using System.Text;

namespace AgyPet.Native;

public static class AntigravityWindow
{
    private delegate bool EnumWindowsProc(IntPtr hWnd, IntPtr lParam);

    [DllImport("user32.dll")] private static extern bool EnumWindows(EnumWindowsProc lpEnumFunc, IntPtr lParam);
    [DllImport("user32.dll", SetLastError = true)] private static extern uint GetWindowThreadProcessId(IntPtr hWnd, out uint lpdwProcessId);
    [DllImport("user32.dll", CharSet = CharSet.Auto, SetLastError = true)] private static extern int GetWindowText(IntPtr hWnd, StringBuilder lpString, int nMaxCount);
    [DllImport("user32.dll")] private static extern int GetWindowTextLength(IntPtr hWnd);
    [DllImport("user32.dll")] private static extern bool IsWindowVisible(IntPtr hWnd);
    [DllImport("user32.dll")] private static extern bool IsIconic(IntPtr hWnd);
    [DllImport("user32.dll")] private static extern bool ShowWindowAsync(IntPtr hWnd, int command);
    [DllImport("user32.dll")] private static extern bool SetForegroundWindow(IntPtr hWnd);

    private const int SW_RESTORE = 9;
    private const int SW_SHOW = 5;

    public static void BringToForeground(IntPtr hWnd)
    {
        if (hWnd == IntPtr.Zero) return;
        try
        {
            if (IsIconic(hWnd))
            {
                ShowWindowAsync(hWnd, SW_RESTORE);
            }
            else
            {
                ShowWindowAsync(hWnd, SW_SHOW);
            }
            SetForegroundWindow(hWnd);
        }
        catch { }
    }

    public static void FocusProjectOrRecent(string? project = null, string? projectPath = null, int preferredPid = 0)
    {
        try
        {
            if (preferredPid > 0)
            {
                try
                {
                    using var proc = Process.GetProcessById(preferredPid);
                    if (proc.ProcessName.Equals("Antigravity", StringComparison.OrdinalIgnoreCase))
                    {
                        var handle = proc.MainWindowHandle;
                        if (handle != IntPtr.Zero)
                        {
                            BringToForeground(handle);
                            return;
                        }
                    }
                }
                catch { }
            }

            var candidates = new List<(IntPtr Handle, int ProcessId, string Title)>();

            EnumWindows((hWnd, lParam) =>
            {
                if (!IsWindowVisible(hWnd) && !IsIconic(hWnd)) return true;

                GetWindowThreadProcessId(hWnd, out uint pid);
                try
                {
                    using var proc = Process.GetProcessById((int)pid);
                    if (proc.ProcessName.Equals("Antigravity", StringComparison.OrdinalIgnoreCase))
                    {
                        int len = GetWindowTextLength(hWnd);
                        var sb = new StringBuilder(len + 1);
                        GetWindowText(hWnd, sb, sb.Capacity);
                        string title = sb.ToString();

                        if (!string.IsNullOrWhiteSpace(title))
                        {
                            candidates.Add((hWnd, (int)pid, title));
                        }
                    }
                }
                catch { }
                return true;
            }, IntPtr.Zero);

            if (candidates.Count == 0) return;

            // Match window title with project name or project path
            if (!string.IsNullOrWhiteSpace(project) || !string.IsNullOrWhiteSpace(projectPath))
            {
                foreach (var c in candidates)
                {
                    if (!string.IsNullOrWhiteSpace(project) && c.Title.Contains(project, StringComparison.OrdinalIgnoreCase))
                    {
                        BringToForeground(c.Handle);
                        return;
                    }
                    if (!string.IsNullOrWhiteSpace(projectPath) && c.Title.Contains(projectPath, StringComparison.OrdinalIgnoreCase))
                    {
                        BringToForeground(c.Handle);
                        return;
                    }
                }
            }

            // Otherwise, focus the most recent in z-order
            BringToForeground(candidates[0].Handle);
        }
        catch { }
    }

    public static void Focus(int processId) => FocusProjectOrRecent(preferredPid: processId);
    public static void FocusAny() => FocusProjectOrRecent();
}
