using System;
using System.Collections.Generic;
using System.Runtime.InteropServices;
using System.Windows.Input;

namespace AgyPet.Utils;

// System-wide shortcuts registered on the pod's window (RegisterHotKey / WM_HOTKEY).
// Registrations made before the window exists are applied once it attaches.
public static class GlobalHotkeys
{
    public const int WM_HOTKEY = 0x0312;
    private const uint MOD_ALT = 0x1, MOD_CONTROL = 0x2, MOD_SHIFT = 0x4, MOD_WIN = 0x8, MOD_NOREPEAT = 0x4000;

    [DllImport("user32.dll", SetLastError = true)]
    private static extern bool RegisterHotKey(IntPtr hWnd, int id, uint modifiers, uint vk);

    [DllImport("user32.dll")]
    private static extern bool UnregisterHotKey(IntPtr hWnd, int id);

    private sealed record Entry(uint Modifiers, uint Key, Action Callback);

    private static readonly Dictionary<int, Entry> _entries = new();
    private static IntPtr _hwnd;

    public static void Attach(IntPtr hwnd)
    {
        _hwnd = hwnd;
        foreach (var (id, entry) in _entries) RegisterHotKey(_hwnd, id, entry.Modifiers | MOD_NOREPEAT, entry.Key);
    }

    // Returns false when the gesture is invalid or already taken by another app.
    public static bool Register(int id, string gesture, Action callback)
    {
        Unregister(id);
        if (!TryParse(gesture, out uint modifiers, out uint key)) return false;
        _entries[id] = new Entry(modifiers, key, callback);
        if (_hwnd == IntPtr.Zero) return true;
        if (RegisterHotKey(_hwnd, id, modifiers | MOD_NOREPEAT, key)) return true;
        _entries.Remove(id);
        return false;
    }

    public static void Unregister(int id)
    {
        if (_entries.Remove(id) && _hwnd != IntPtr.Zero) UnregisterHotKey(_hwnd, id);
    }

    public static bool Dispatch(int id)
    {
        if (!_entries.TryGetValue(id, out var entry)) return false;
        entry.Callback();
        return true;
    }

    // "Ctrl+Alt+Shift+B": at least one modifier plus one key.
    public static bool TryParse(string? gesture, out uint modifiers, out uint key)
    {
        modifiers = 0;
        key = 0;
        if (string.IsNullOrWhiteSpace(gesture)) return false;
        foreach (var raw in gesture.Split('+', StringSplitOptions.RemoveEmptyEntries | StringSplitOptions.TrimEntries))
        {
            switch (raw.ToLowerInvariant())
            {
                case "ctrl": case "control": modifiers |= MOD_CONTROL; break;
                case "alt": modifiers |= MOD_ALT; break;
                case "shift": modifiers |= MOD_SHIFT; break;
                case "win": case "windows": modifiers |= MOD_WIN; break;
                default:
                    if (key != 0) return false;
                    if (!Enum.TryParse<Key>(raw, true, out var wpfKey)) return false;
                    key = (uint)KeyInterop.VirtualKeyFromKey(wpfKey);
                    if (key == 0) return false;
                    break;
            }
        }
        return modifiers != 0 && key != 0;
    }

    // Formats a captured key press as a gesture string, or null if it is only modifiers.
    public static string? Format(ModifierKeys modifiers, Key key)
    {
        if (key is Key.LeftCtrl or Key.RightCtrl or Key.LeftAlt or Key.RightAlt or Key.LeftShift or Key.RightShift
            or Key.LWin or Key.RWin or Key.System or Key.None) return null;
        var parts = new List<string>();
        if (modifiers.HasFlag(ModifierKeys.Control)) parts.Add("Ctrl");
        if (modifiers.HasFlag(ModifierKeys.Alt)) parts.Add("Alt");
        if (modifiers.HasFlag(ModifierKeys.Shift)) parts.Add("Shift");
        if (modifiers.HasFlag(ModifierKeys.Windows)) parts.Add("Win");
        if (parts.Count == 0) return null;
        parts.Add(key.ToString());
        return string.Join("+", parts);
    }
}
