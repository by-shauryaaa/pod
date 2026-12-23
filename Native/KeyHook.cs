using System;
using System.Collections.Generic;
using System.Diagnostics;
using System.Runtime.InteropServices;
using System.Threading;
using AgyPet.Modules.Dictation;

namespace AgyPet.Native;

// Watches the keyboard for the dictation shortcut and, while dictating, Esc. Every other key passes straight through and
// none is stored or logged. It has its own thread because Windows silently removes a hook that is slow to answer.
public sealed class KeyHook : IDisposable
{
    public const int EscapeSource = -1;

    private delegate nint HookProc(int code, nint message, nint data);
    [StructLayout(LayoutKind.Sequential)] private struct KeyInfo { public uint Vk, Scan, Flags, Time; public nuint Extra; }
    [StructLayout(LayoutKind.Sequential)] private struct Message { public nint Window; public uint Id; public nint W, L; public uint Time; public int X, Y; }
    [StructLayout(LayoutKind.Sequential)] private struct KeyPress { public ushort Vk, Scan; public uint Flags, Time; public nuint Extra; }
    // Windows' INPUT: the unused part makes room for its larger mouse variant.
    [StructLayout(LayoutKind.Sequential)] private struct KeyInput { public uint Type; public KeyPress Key; private readonly ulong _unused; }

    [DllImport("user32.dll", SetLastError = true)] private static extern nint SetWindowsHookExW(int kind, HookProc proc, nint module, uint thread);
    [DllImport("user32.dll")] private static extern bool UnhookWindowsHookEx(nint hook);
    [DllImport("user32.dll")] private static extern nint CallNextHookEx(nint hook, int code, nint message, nint data);
    [DllImport("user32.dll")] private static extern int GetMessageW(out Message message, nint window, uint min, uint max);
    [DllImport("user32.dll")] private static extern bool PostThreadMessageW(uint thread, uint message, nint w, nint l);
    [DllImport("user32.dll")] private static extern short GetAsyncKeyState(int vk);
    [DllImport("user32.dll")] private static extern short GetKeyState(int vk);
    [DllImport("user32.dll")] private static extern uint SendInput(uint count, KeyInput[] inputs, int size);
    [DllImport("kernel32.dll")] private static extern uint GetCurrentThreadId();
    [DllImport("kernel32.dll")] private static extern nint GetModuleHandleW(string? name);

    private const int LowLevelKeyboard = 13, KeyDown = 0x100, SysKeyDown = 0x104, UnusedKey = 0xE8;
    private const uint Quit = 0x12, Reinstall = 0x8001, Mask = 0x8002;
    private static readonly nuint OurMark = 0x706F64; // "pod": key presses pod sends itself

    private readonly ShortcutMatcher[] _matchers;
    private readonly Action<int, KeySignal, TimeSpan> _signal;
    private readonly Func<TimeSpan> _clock;
    private readonly Func<bool> _standAside;
    private readonly Thread _thread;
    private readonly HookProc _proc; // kept alive for as long as Windows may call it
    private readonly ManualResetEventSlim _ready = new();
    private uint _threadId;
    private nint _hook;
    private bool _escapeDown;

    // signal gets the shortcut's index, or EscapeSource, on the hook's thread: it must hand the work on and return at once.
    // standAside is asked on a press: true leaves the key to the app in front, such as a full-screen game.
    public KeyHook(IReadOnlyList<DictationShortcut> shortcuts, Action<int, KeySignal, TimeSpan> signal, Func<TimeSpan> clock, Func<bool> standAside)
    {
        _matchers = new ShortcutMatcher[shortcuts.Count];
        for (int i = 0; i < _matchers.Length; i++) _matchers[i] = new ShortcutMatcher(shortcuts[i]);
        (_signal, _clock, _standAside, _proc) = (signal, clock, standAside, OnKey);
        _thread = new Thread(Loop) { IsBackground = true, Name = "Dictation shortcut", Priority = ThreadPriority.Highest };
        _thread.Start();
        _ready.Wait(2000);
    }

    public bool IsInstalled => _hook != 0;
    // While true, Esc cancels dictation instead of reaching the app in front.
    public volatile bool TakeEscape;

    // Windows can drop the hook across sleep or a locked screen without saying so.
    public void Refresh() => PostThreadMessageW(_threadId, Reinstall, 0, 0);

    public static bool CapitalsOn => IsSwitchedOn(DictationShortcut.CapsLockKey);

    public static void SwitchCapitals() => Tap(DictationShortcut.CapsLockKey);

    internal static bool IsSwitchedOn(int vk) => (GetKeyState(vk) & 1) != 0;

    internal static void Tap(int vk)
    {
        var press = new KeyInput { Type = 1, Key = new KeyPress { Vk = (ushort)vk, Extra = OurMark } };
        var release = new KeyInput { Type = 1, Key = new KeyPress { Vk = (ushort)vk, Extra = OurMark, Flags = 2 } };
        SendInput(2, new[] { press, release }, Marshal.SizeOf<KeyInput>());
    }

    private void Loop()
    {
        _threadId = GetCurrentThreadId();
        Install();
        _ready.Set();
        while (GetMessageW(out var message, 0, 0, 0) > 0)
        {
            if (message.Id == Reinstall) Install();
            else if (message.Id == Mask) Tap(UnusedKey);
        }
        Uninstall();
    }

    private void Install() { Uninstall(); _hook = SetWindowsHookExW(LowLevelKeyboard, _proc, GetModuleHandleW(null), 0); }
    private void Uninstall() { if (_hook != 0) UnhookWindowsHookEx(_hook); _hook = 0; }

    private unsafe nint OnKey(int code, nint message, nint data)
    {
        if (code == 0)
        {
            ref var key = ref *(KeyInfo*)data;
            if (key.Extra != OurMark && Handle((int)key.Vk, message is KeyDown or SysKeyDown)) return 1;
        }
        return CallNextHookEx(_hook, code, message, data);
    }

    private bool Handle(int vk, bool down)
    {
        if (vk == DictationShortcut.EscapeKey)
        {
            if (down && !_escapeDown && !TakeEscape) return false;
            if (down && !_escapeDown) _signal(EscapeSource, KeySignal.Press, _clock());
            bool ours = _escapeDown || down;
            _escapeDown = down;
            return ours;
        }
        bool swallow = false;
        KeyMods before = Held();
        for (int i = 0; i < _matchers.Length; i++)
        {
            var verdict = _matchers[i].Handle(vk, down, before, _standAside);
            swallow |= verdict.Swallow;
            if (verdict.Mask) PostThreadMessageW(_threadId, Mask, 0, 0);
            if (verdict.Signal != KeySignal.None) _signal(i, verdict.Signal, _clock());
        }
        return swallow;
    }

    private static KeyMods Held()
    {
        var mods = KeyMods.None;
        if (GetAsyncKeyState(0x11) < 0) mods |= KeyMods.Ctrl;
        if (GetAsyncKeyState(0x12) < 0) mods |= KeyMods.Alt;
        if (GetAsyncKeyState(0x10) < 0) mods |= KeyMods.Shift;
        if (GetAsyncKeyState(0x5B) < 0 || GetAsyncKeyState(0x5C) < 0) mods |= KeyMods.Win;
        return mods;
    }

    public void Dispose()
    {
        PostThreadMessageW(_threadId, Quit, 0, 0);
        _thread.Join(1000);
        _ready.Dispose();
    }
}
