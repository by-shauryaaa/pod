using System;
using System.Runtime.InteropServices;
using Microsoft.Win32;

namespace AgyPet.Utils;

public interface IUserActivity
{
    // True when the session is unlocked and there was keyboard or mouse input recently.
    bool IsActive();
}

public sealed class UserActivity : IUserActivity
{
    public static UserActivity Instance { get; } = new();

    [StructLayout(LayoutKind.Sequential)]
    private struct LASTINPUTINFO
    {
        public uint cbSize;
        public uint dwTime;
    }

    [DllImport("user32.dll")]
    private static extern bool GetLastInputInfo(ref LASTINPUTINFO info);

    private static readonly TimeSpan RecentInput = TimeSpan.FromSeconds(60);
    private bool _locked;

    private UserActivity()
    {
        SystemEvents.SessionSwitch += (s, e) =>
        {
            if (e.Reason is SessionSwitchReason.SessionLock or SessionSwitchReason.ConsoleDisconnect or SessionSwitchReason.RemoteDisconnect) _locked = true;
            else if (e.Reason is SessionSwitchReason.SessionUnlock or SessionSwitchReason.ConsoleConnect or SessionSwitchReason.RemoteConnect) _locked = false;
            SessionChanged?.Invoke(this, EventArgs.Empty);
        };
    }

    public event EventHandler? SessionChanged;

    public bool IsLocked => _locked;

    public bool IsActive()
    {
        if (_locked) return false;
        var info = new LASTINPUTINFO { cbSize = (uint)Marshal.SizeOf<LASTINPUTINFO>() };
        if (!GetLastInputInfo(ref info)) return false;
        uint idleMs = unchecked((uint)Environment.TickCount - info.dwTime);
        return idleMs <= RecentInput.TotalMilliseconds;
    }
}
