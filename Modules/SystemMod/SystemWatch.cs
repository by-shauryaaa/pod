using System.Diagnostics;
using System.Windows.Interop;
using System.Windows.Threading;
using AgyPet.Config;
using AgyPet.Native;
using Microsoft.Win32;

namespace AgyPet.Modules.SystemMod;

public sealed class SystemServices
{
    private static readonly Stopwatch Monotonic = Stopwatch.StartNew();
    public Func<TimeSpan> Clock { get; init; } = () => Monotonic.Elapsed;
    public Func<BatteryReading> ReadBattery { get; init; } = BatteryStatus.Read;
    public Func<bool> ReadAirplane { get; init; } = AirplaneMode.IsOn;
    public Func<bool> IsLocked { get; init; } = () => Utils.UserActivity.Instance.IsLocked;
    public Func<bool> IsGame { get; init; } = FullscreenState.IsGame;
    public Action<string> OpenUri { get; init; } = uri =>
    {
        try { Process.Start(new ProcessStartInfo(uri) { UseShellExecute = true }); }
        catch { }
    };
    public Func<System.Windows.Point> Pointer { get; init; } = ReadPointer;
    // False in tests, which call the On… methods themselves.
    public bool UseSystemEvents { get; init; } = true;

    private struct Spot { public int X, Y; }
    [System.Runtime.InteropServices.DllImport("user32.dll")] private static extern bool GetCursorPos(out Spot at);
    private static System.Windows.Point ReadPointer() => GetCursorPos(out var at) ? new(at.X, at.Y) : default;
}

// Listens to Windows and says when something is worth a pop-up. Only what has its switch on is listened to.
// Its owner keeps the time: call Tick when Next is due.
internal sealed class SystemWatch
{
    // Several power changes at once become one pop-up.
    public static readonly TimeSpan PowerSettle = TimeSpan.FromMilliseconds(400);

    private readonly SystemServices _services;
    private readonly PowerRules _power = new();
    private readonly NetworkRules _network = new();
    private readonly DeviceUseRules _devices = new();
    private Dispatcher? _dispatcher;
    private SystemModSettings? _settings;
    private SystemSignals? _signals;
    private RegistryWatch? _airplaneWatch, _updateWatch;
    private DeviceWatch? _deviceWatch;
    private TimeSpan? _powerDue;
    private bool? _airplane, _update, _saver;
    private bool _mic, _camera;
    private int _run; // changes when listening stops, so late news from another thread is ignored

    public event Action<SystemPop>? Noticed;
    // Raised when Next may have moved.
    public event Action? Changed;

    public SystemWatch(SystemServices services) => _services = services;

    public TimeSpan? Next => new[] { _powerDue, _network.Next, _devices.Next }.Min();
    public bool IsListening => _settings != null;
    // For the budget: how many things in Windows are being watched.
    public int WatchCount => (_deviceWatch == null ? 0 : 1) + (_airplaneWatch == null ? 0 : 1) + (_updateWatch == null ? 0 : 1);

    // settings: null stops everything. Safe to call again after any change.
    public void Apply(SystemModSettings? settings, HwndSource? window)
    {
        bool starts = _settings == null && settings != null;
        _settings = settings;
        _dispatcher ??= Dispatcher.CurrentDispatcher;
        if (settings == null) _run++;
        if (starts) _power.Reset();

        bool battery = settings is { } p && (p.Plugged || p.BatteryLow || p.BatterySaver || p.FullyCharged);
        if (battery && _signals == null && _services.ReadBattery() is { HasBattery: false }) battery = false;
        if (starts && battery) _power.Read(ReadBattery(), _services.Clock(), Wants);
        if (!_services.UseSystemEvents) return;

        bool keys = settings is { CapsLock: true } or { NumLock: true };
        if (window != null && (keys || battery || _signals != null))
        {
            if (_signals == null)
            {
                _signals = new SystemSignals(window);
                _signals.KeySwitched += OnKey;
                _signals.PowerChanged += OnPower;
                _signals.SaverChanged += OnSaver;
            }
            _signals.Listen(keys, battery);
            if (!battery) _saver = null;
        }

        Set(ref _airplaneWatch, settings is { AirplaneMode: true } or { NoInternet: true }, AirplaneMode.Key, () => _services.ReadAirplane(), OnAirplane);
        if (_airplaneWatch == null) _airplane = null;
        Set(ref _updateWatch, settings is { UpdateRestart: true }, WindowsUpdateRestart.Key, () => _update == null ? WindowsUpdateRestart.IsMarked() : WindowsUpdateRestart.IsNeeded(), OnUpdate);
        if (_updateWatch == null) _update = null;

        var (mic, camera) = (settings is { Microphone: true }, settings is { Camera: true });
        if ((mic, camera) == (_mic, _camera)) return;
        (_mic, _camera) = (mic, camera);
        _deviceWatch?.Dispose();
        _deviceWatch = null;
        _devices.Forget();
        if (!mic && !camera) return;
        DeviceWatch? watch = null;
        watch = _deviceWatch = new DeviceWatch(mic, camera, users => _dispatcher.BeginInvoke(() => { if (ReferenceEquals(watch, _deviceWatch)) OnUsers(users); }));
    }

    private void Set<T>(ref RegistryWatch? watch, bool on, string key, Func<T> read, Action<T> tell)
    {
        if (on) { watch ??= Watch(key, Registry.LocalMachine, read, tell); return; }
        watch?.Dispose();
        watch = null;
    }

    // Reads on the thread-pool thread the change arrives on, and tells the main thread.
    private RegistryWatch? Watch<T>(string key, RegistryKey hive, Func<T> read, Action<T> tell)
    {
        int run = _run;
        return RegistryWatch.Start(hive, key, () =>
        {
            var value = read();
            _dispatcher!.BeginInvoke(() => { if (run == _run && _settings != null) tell(value); });
        });
    }

    private bool Wants(PopKind kind) => _settings is { } s && PopSpec.IsWanted(kind, s);

    private void Say(SystemPop pop)
    {
        if (Wants(pop.Kind)) Noticed?.Invoke(pop);
    }

    public void OnKey(int key, bool on) => Say(new SystemPop(key == SystemSignals.CapsLock ? (on ? PopKind.CapsOn : PopKind.CapsOff) : on ? PopKind.NumOn : PopKind.NumOff));

    public void OnPower(bool woke)
    {
        var now = _services.Clock();
        if (woke) _network.Woke(now);
        _powerDue ??= now + PowerSettle;
        Changed?.Invoke();
    }

    // Energy saver, as Windows 11 calls it since 24H2. Plugged in, it can be on while the battery reading says it isn't.
    // first: how it already was.
    public void OnSaver(bool on, bool first)
    {
        _saver = on;
        if (first) _power.Assume(on); else OnPower(false);
    }

    private BatteryReading ReadBattery()
    {
        var reading = _services.ReadBattery();
        return _saver is { } saver ? reading with { EnergySaver = saver } : reading;
    }

    public void OnWoke()
    {
        _network.Woke(_services.Clock());
        Changed?.Invoke();
    }

    public void OnNetwork(bool online, bool signIn, string name, bool isWlan)
    {
        _network.Network(online, signIn, name, isWlan, _services.Clock());
        Changed?.Invoke();
    }

    public void OnAirplane(bool on)
    {
        bool news = _airplane is { } before && before != on;
        _airplane = on;
        _network.Airplane(on, _services.Clock());
        if (news) Say(new SystemPop(on ? PopKind.PlaneOn : PopKind.PlaneOff));
        Changed?.Invoke();
    }

    public void OnUpdate(bool needed)
    {
        bool news = _update == false && needed;
        _update = needed;
        if (news) Say(new SystemPop(PopKind.Update));
    }

    public void OnUsers(IReadOnlyCollection<DeviceUser> users)
    {
        _devices.Read(users, _services.Clock());
        Changed?.Invoke();
    }

    // The screen was unlocked: a battery that ran low meanwhile is still worth saying.
    public void OnUnlocked() => ReadPower(_services.Clock());

    private void ReadPower(TimeSpan now)
    {
        _powerDue = null;
        if (_power.Read(ReadBattery(), now, Wants, _services.IsLocked()) is { } pop) Say(pop);
    }

    public void Tick()
    {
        var now = _services.Clock();
        if (_powerDue <= now) ReadPower(now);
        if (_network.Tick(now, _services.ReadAirplane) is { } offline) Say(offline);
        while (_devices.Next <= now)
        {
            if (_devices.Tick(now) is not var (kind, app)) continue;
            // The name comes from the app's file or the shell, which can be slow.
            int run = _run;
            _ = Task.Run(() => DeviceUse.NameOf(app)).ContinueWith(name =>
                _dispatcher!.BeginInvoke(() => { if (run == _run) Say(new SystemPop(kind, name.Status == TaskStatus.RanToCompletion ? name.Result : "")); }), TaskScheduler.Default);
        }
    }
}
