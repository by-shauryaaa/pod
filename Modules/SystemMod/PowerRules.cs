using AgyPet.Native;

namespace AgyPet.Modules.SystemMod;

// When a change in power is worth a pop-up. The first reading is only remembered.
public sealed class PowerRules
{
    public const int Low = 30, Last = 10, Rearm = 5;
    public static readonly TimeSpan PlugWindow = TimeSpan.FromSeconds(30), PlugRest = TimeSpan.FromMinutes(1);
    private const int PlugLimit = 3;

    private readonly Queue<TimeSpan> _plugs = new();
    private BatteryReading? _last;
    private bool _lowReady, _lastReady, _sawCharging, _saidFull;
    private TimeSpan _restUntil;

    public void Reset() => _last = null;

    // How battery saver already was, when that's only known later.
    public void Assume(bool saver) { if (_last is { } last) _last = last with { EnergySaver = saver }; }

    // locked: nothing can be shown, but a low battery is still to be said afterwards.
    public SystemPop? Read(BatteryReading now, TimeSpan time, Func<PopKind, bool> wants, bool locked = false)
    {
        if (!now.HasBattery || now.Percent < 0) return null;
        var before = _last;
        _last = now;
        bool resting = time < _restUntil;
        if (before == null)
        {
            bool battery = !now.OnAc;
            (_lowReady, _lastReady) = (!(battery && now.Percent <= Low), !(battery && now.Percent <= Last));
            _sawCharging = now.Charging && now.Percent < 100;
            return null;
        }

        // A plug that comes and goes doesn't count as having charged.
        if (now.Percent >= Low + Rearm || (now.OnAc && !resting)) _lowReady = true;
        if (now.Percent >= Last + Rearm || (now.OnAc && !resting)) _lastReady = true;
        if (now.Charging && now.Percent < 100) _sawCharging = true;

        SystemPop Pop(PopKind kind) => new(kind, Percent: now.Percent, Time: now.OnAc ? now.ToFull : now.Remaining, Charging: now.Charging);

        bool plugged = now.OnAc != before.OnAc, saver = now.EnergySaver && !before.EnergySaver;
        if (plugged && !resting)
        {
            _plugs.Enqueue(time);
            while (time - _plugs.Peek() > PlugWindow) _plugs.Dequeue();
            if (_plugs.Count >= PlugLimit) { _restUntil = time + PlugRest; _plugs.Clear(); }
        }
        if (!locked && !now.OnAc && now.Percent <= Last && _lastReady)
        {
            _lowReady = _lastReady = false;
            if (wants(PopKind.LastWarning)) return Pop(PopKind.LastWarning);
        }
        if (!locked && !now.OnAc && now.Percent <= Low && _lowReady)
        {
            _lowReady = false;
            if (wants(PopKind.BatteryLow)) return Pop(now.EnergySaver ? PopKind.LowSaver : PopKind.BatteryLow);
        }
        if (saver && wants(PopKind.Saver)) return Pop(!now.OnAc && now.Percent <= Low ? PopKind.LowSaver : PopKind.Saver);
        if (now.OnAc && now.Percent >= 100 && _sawCharging && !_saidFull)
        {
            _saidFull = true; // a full battery keeps dropping to 99% and back
            if (wants(PopKind.Full)) return Pop(PopKind.Full);
        }
        if (!now.OnAc) _sawCharging = _saidFull = false;
        if (plugged && !resting && wants(PopKind.PluggedIn)) return Pop(now.OnAc ? PopKind.PluggedIn : PopKind.Unplugged);
        return null;
    }
}
