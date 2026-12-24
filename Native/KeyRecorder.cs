using System;
using System.Runtime.InteropServices;

namespace AgyPet.Native;

// Hands over every key while Settings asks for a new shortcut. The newest hook goes first, so neither pod's own shortcut nor
// another app's reacts, and Win doesn't open Start. Create and dispose it on a thread that handles messages.
public sealed class KeyRecorder : IDisposable
{
    [StructLayout(LayoutKind.Sequential)] private struct KeyInfo { public uint Vk, Scan, Flags, Time; public nuint Extra; }
    private delegate nint HookProc(int code, nint message, nint data);
    [DllImport("user32.dll")] private static extern nint SetWindowsHookExW(int kind, HookProc proc, nint module, uint thread);
    [DllImport("user32.dll")] private static extern bool UnhookWindowsHookEx(nint hook);
    [DllImport("user32.dll")] private static extern nint CallNextHookEx(nint hook, int code, nint message, nint data);
    [DllImport("kernel32.dll", CharSet = CharSet.Unicode)] private static extern nint GetModuleHandleW(string? name);
    [DllImport("user32.dll", SetLastError = true)] private static extern bool RegisterHotKey(nint window, int id, uint mods, uint key);
    [DllImport("user32.dll")] private static extern bool UnregisterHotKey(nint window, int id);

    private readonly HookProc _proc;
    private nint _hook;

    // handle(key, down) says whether to keep the key from everyone else.
    public KeyRecorder(Func<int, bool, bool> handle)
    {
        _proc = (code, message, data) =>
        {
            if (code == 0 && _hook != 0)
            {
                var key = Marshal.PtrToStructure<KeyInfo>(data);
                if (key.Extra != KeySender.OurMark && handle((int)key.Vk, message is 0x100 or 0x104)) return 1;
            }
            return CallNextHookEx(0, code, message, data);
        };
        _hook = SetWindowsHookExW(13, _proc, GetModuleHandleW(null), 0);
    }

    public void Dispose()
    {
        if (_hook != 0) UnhookWindowsHookEx(_hook);
        _hook = 0;
    }

    // Another app told Windows it wants this one. Apps that watch keys themselves, such as Handy, can't be seen.
    public static bool IsTaken(Modules.Dictation.DictationShortcut shortcut)
    {
        if (shortcut.Key == 0) return false;
        uint mods = 0x4000; // no repeat
        if (shortcut.Mods.HasFlag(Modules.Dictation.KeyMods.Alt)) mods |= 1;
        if (shortcut.Mods.HasFlag(Modules.Dictation.KeyMods.Ctrl)) mods |= 2;
        if (shortcut.Mods.HasFlag(Modules.Dictation.KeyMods.Shift)) mods |= 4;
        if (shortcut.Mods.HasFlag(Modules.Dictation.KeyMods.Win)) mods |= 8;
        const int id = 0x7D1C;
        if (RegisterHotKey(0, id, mods, (uint)shortcut.Key)) { UnregisterHotKey(0, id); return false; }
        return Marshal.GetLastPInvokeError() == 1409;
    }
}
