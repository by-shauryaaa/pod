using System;
using System.Windows.Threading;
using Microsoft.Win32;
using Windows.Networking.Connectivity;

namespace AgyPet.Modules.CaptivePortal;

public sealed record NetworkSnapshot(
    NetworkConnectivityLevel Level,
    string ProfileId,
    string DisplayName,
    bool IsWlan)
{
    public static readonly NetworkSnapshot None = new(NetworkConnectivityLevel.None, string.Empty, "Network", false);
}

public sealed class NetworkWatch : IDisposable
{
    private readonly Dispatcher _dispatcher;
    private readonly Action<NetworkSnapshot> _onSnapshot;
    private readonly Func<NetworkSnapshot> _readNetwork;
    private readonly bool _useSystemEvents;
    private readonly bool _useNetworkEvents;
    private readonly Action? _woke;
    private DispatcherTimer? _coalesceTimer;
    private bool _started;

    public NetworkWatch(
        Dispatcher dispatcher,
        Action<NetworkSnapshot> onSnapshot,
        Func<NetworkSnapshot>? readNetwork = null,
        bool useSystemEvents = true,
        bool useNetworkEvents = true,
        Action? woke = null)
    {
        _dispatcher = dispatcher;
        _onSnapshot = onSnapshot;
        _readNetwork = readNetwork ?? ReadCurrent;
        _useSystemEvents = useSystemEvents;
        _useNetworkEvents = useNetworkEvents;
        _woke = woke;
    }

    public static NetworkSnapshot ReadCurrent()
    {
        try
        {
            var profile = NetworkInformation.GetInternetConnectionProfile();
            if (profile == null)
            {
                return NetworkSnapshot.None;
            }

            var level = profile.GetNetworkConnectivityLevel();
            bool isWlan = profile.IsWlanConnectionProfile;
            string adapterId = profile.NetworkAdapter?.NetworkAdapterId.ToString() ?? string.Empty;
            string profileName = profile.ProfileName ?? string.Empty;
            string profileId = $"{adapterId}:{profileName}";

            string displayName = !string.IsNullOrWhiteSpace(profileName)
                ? profileName
                : (isWlan ? "Wi-Fi" : "Network");

            return new NetworkSnapshot(level, profileId, displayName, isWlan);
        }
        catch
        {
            return NetworkSnapshot.None;
        }
    }

    public void Start()
    {
        if (_started) return;
        _started = true;

        if (_useNetworkEvents)
        {
            try
            {
                NetworkInformation.NetworkStatusChanged += OnNetworkStatusChanged;
            }
            catch { }
        }

        if (_useSystemEvents)
        {
            try
            {
                SystemEvents.PowerModeChanged += OnPowerModeChanged;
            }
            catch { }
        }

        // Initial read
        TriggerImmediate();
    }

    public void Stop()
    {
        if (!_started) return;
        _started = false;

        if (_useNetworkEvents)
        {
            try
            {
                NetworkInformation.NetworkStatusChanged -= OnNetworkStatusChanged;
            }
            catch { }
        }

        if (_useSystemEvents)
        {
            try
            {
                SystemEvents.PowerModeChanged -= OnPowerModeChanged;
            }
            catch { }
        }

        _dispatcher.InvokeAsync(() =>
        {
            _coalesceTimer?.Stop();
            _coalesceTimer = null;
        });
    }

    public void TriggerImmediate()
    {
        _dispatcher.InvokeAsync(() =>
        {
            _coalesceTimer?.Stop();
            if (!_started) return;
            var snapshot = _readNetwork();
            _onSnapshot(snapshot);
        });
    }

    private void OnNetworkStatusChanged(object? sender)
    {
        // NetworkStatusChanged runs on a thread-pool thread; debounce 500 ms on UI thread.
        _dispatcher.BeginInvoke(() =>
        {
            if (!_started) return;
            _coalesceTimer?.Stop();
            _coalesceTimer ??= new DispatcherTimer(DispatcherPriority.Normal, _dispatcher)
            {
                Interval = TimeSpan.FromMilliseconds(500)
            };
            _coalesceTimer.Tick -= CoalesceTick;
            _coalesceTimer.Tick += CoalesceTick;
            _coalesceTimer.Start();
        });
    }

    private void CoalesceTick(object? sender, EventArgs e)
    {
        _coalesceTimer?.Stop();
        if (!_started) return;
        var snapshot = _readNetwork();
        _onSnapshot(snapshot);
    }

    private void OnPowerModeChanged(object sender, PowerModeChangedEventArgs e)
    {
        if (e.Mode == PowerModes.Resume)
        {
            _dispatcher.InvokeAsync(() => { if (_started) _woke?.Invoke(); });
            TriggerImmediate();
        }
    }

    public void Dispose()
    {
        Stop();
    }
}
