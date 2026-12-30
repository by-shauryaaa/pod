using System.Runtime.InteropServices;
using System.Windows.Interop;

namespace AgyPet.Native;

// Caps Lock, Num Lock and power changes, as messages to pod's own window. Only what's asked for is registered.
internal sealed class SystemSignals : IDisposable
{
    [StructLayout(LayoutKind.Sequential)] private struct RawDevice { public ushort Page, Usage; public uint Flags; public IntPtr Target; }
    [StructLayout(LayoutKind.Sequential)] private struct RawHeader { public uint Type, Size; public IntPtr Device, WParam; }
    [StructLayout(LayoutKind.Sequential)] private struct RawKey { public RawHeader Header; public ushort MakeCode, Flags, Reserved, VKey; public uint Message, Extra; }

    [DllImport("user32.dll", SetLastError = true)] private static extern bool RegisterRawInputDevices(in RawDevice device, uint count, uint size);
    [DllImport("user32.dll")] private static extern uint GetRawInputData(IntPtr input, uint command, out RawKey data, ref uint size, uint headerSize);
    [DllImport("user32.dll")] private static extern short GetKeyState(int vk);
    [DllImport("user32.dll", SetLastError = true)] private static extern IntPtr RegisterPowerSettingNotification(IntPtr window, in Guid setting, uint flags);
    [DllImport("user32.dll")] private static extern bool UnregisterPowerSettingNotification(IntPtr registration);

    public const int CapsLock = 0x14, NumLock = 0x90;
    private const int WM_INPUT = 0x00FF, WM_POWERBROADCAST = 0x0218;
    private const int ResumeSuspend = 7, ResumeAutomatic = 0x12, SettingChange = 0x8013;
    private const uint InputSink = 0x100, Remove = 1, ReadInput = 0x10000003;

    // The power source, the percentage, battery saver, and Windows 11 24H2's energy saver.
    private static readonly Guid[] PowerSettings =
    {
        new("5D3E9A59-E9D5-4B00-A6BD-FF34FF516548"), new("A7AD8041-B45A-4CAE-87A3-EECBB468A9E1"),
        new("E00958C0-C213-4ACE-AC77-FECCED2EEEA5"), new("550E8400-E29B-41D4-A716-446655440000")
    };

    private static readonly Guid EnergySaver = PowerSettings[3];

    private readonly HwndSource _window;
    private readonly List<IntPtr> _power = new();
    private readonly bool[] _held = new bool[2], _on = new bool[2];
    private bool _keys, _hooked;
    private bool? _saver;

    // Which key, and whether it's on now.
    public event Action<int, bool>? KeySwitched;
    // Something about the power changed: read it again. True when the PC has just woken up.
    public event Action<bool>? PowerChanged;
    // Whether energy saver is on, and whether that's only how it already was. Never raised before Windows 11 24H2.
    public event Action<bool, bool>? SaverChanged;

    public SystemSignals(HwndSource window) => _window = window;

    public void Listen(bool keys, bool power)
    {
        if (keys != _keys)
        {
            _keys = keys;
            if (keys) Remember();
            RegisterRawInputDevices(new RawDevice { Page = 1, Usage = 6, Flags = keys ? InputSink : Remove, Target = keys ? _window.Handle : IntPtr.Zero },
                1, (uint)Marshal.SizeOf<RawDevice>());
        }
        if (power && _power.Count == 0)
        {
            foreach (var setting in PowerSettings)
                if (RegisterPowerSettingNotification(_window.Handle, setting, 0) is var made && made != IntPtr.Zero) _power.Add(made);
        }
        else if (!power && _power.Count > 0)
        {
            foreach (var made in _power) UnregisterPowerSettingNotification(made);
            _power.Clear();
            _saver = null;
        }
        bool hook = keys || power;
        if (hook == _hooked) return;
        _hooked = hook;
        if (hook) _window.AddHook(OnMessage); else _window.RemoveHook(OnMessage);
    }

    private void Remember()
    {
        for (int i = 0; i < 2; i++) (_held[i], _on[i]) = (false, (GetKeyState(i == 0 ? CapsLock : NumLock) & 1) != 0);
    }

    private IntPtr OnMessage(IntPtr window, int message, IntPtr wParam, IntPtr lParam, ref bool handled)
    {
        if (message == WM_INPUT) OnKey(lParam);
        else if (message == WM_POWERBROADCAST)
        {
            int what = (int)wParam;
            // The setting's id, the size of its value, and the value: 0 is off.
            if (what == SettingChange && Marshal.PtrToStructure<Guid>(lParam) == EnergySaver)
            {
                bool on = Marshal.ReadInt32(lParam, 20) != 0, first = _saver == null;
                if (_saver != on) { _saver = on; SaverChanged?.Invoke(on, first); }
            }
            else if (what is SettingChange or ResumeSuspend or ResumeAutomatic) PowerChanged?.Invoke(what != SettingChange);
        }
        return IntPtr.Zero;
    }

    // Windows sends every key press here. Anything but the two lock keys is dropped at once, and nothing is kept.
    private void OnKey(IntPtr input)
    {
        uint size = (uint)Marshal.SizeOf<RawKey>();
        if (GetRawInputData(input, ReadInput, out var key, ref size, (uint)Marshal.SizeOf<RawHeader>()) == uint.MaxValue) return;
        if (key.VKey is not (CapsLock or NumLock) || key.Header.Type != 1) return;

        int i = key.VKey == CapsLock ? 0 : 1;
        bool down = (key.Flags & 1) == 0, repeat = down && _held[i];
        _held[i] = down;
        if (!down) return;
        bool on = (GetKeyState(key.VKey) & 1) != 0, changed = on != _on[i];
        _on[i] = on;
        // A key that's held repeats without switching anything. Its release can be missed, behind an administrator's window.
        if ((repeat && !changed) || key.Extra == (uint)KeySender.OurMark) return;
        KeySwitched?.Invoke(key.VKey, on);
    }

    public void Dispose() => Listen(false, false);
}
