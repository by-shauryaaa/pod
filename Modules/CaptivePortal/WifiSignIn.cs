using System;
using System.Collections.Generic;
using System.ComponentModel;
using System.Diagnostics;
using System.Threading;
using System.Threading.Tasks;
using System.Windows;
using System.Windows.Media;
using System.Windows.Threading;
using AgyPet.Config;
using AgyPet.Controls;
using AgyPet.Modules.Minis;
using AgyPet.Utils;

namespace AgyPet.Modules.CaptivePortal;

public sealed class CaptivePortalServices
{
    private static readonly Stopwatch Monotonic = Stopwatch.StartNew();
    public Func<TimeSpan> Clock { get; init; } = () => Monotonic.Elapsed;
    public Func<NetworkSnapshot> ReadNetwork { get; init; } = NetworkWatch.ReadCurrent;
    public Func<CancellationToken, Task<PortalProbeResult>> Probe { get; init; } = async ct =>
    {
        using var probe = new PortalProbe();
        return await probe.ProbeAsync(ct).ConfigureAwait(false);
    };
    public Action<string> OpenUri { get; init; } = uri =>
    {
        try
        {
            Process.Start(new ProcessStartInfo(uri) { UseShellExecute = true });
        }
        catch { }
    };
    public Func<bool> Disconnect { get; init; } = Native.WlanDisconnect.DisconnectConnected;
    public bool UseSystemEvents { get; init; } = true;
    public bool UseNetworkEvents { get; init; } = true;
}

// Wi-Fi sign-in, as a part of the System mod: watches the network, finds a sign-in page and opens it. SystemModule shows
// its card, and Mini is its always-on pill. The network is watched for as long as System is on, for the pill, the drawer
// and "No internet"; looking for a sign-in page has its own switch.
public sealed class WifiSignIn
{
    public static readonly Color Surface = PodVisualSpec.Canary;
    public static readonly Color ConnectedSurface = PodVisualSpec.Malachite;

    public CaptivePortalServices Services { get; private set; }
    private readonly PortalTracker _tracker = new();
    private readonly WifiMini _wifiMini;
    private NetworkWatch? _watch;
    private DispatcherTimer? _timer;
    private Dispatcher? _dispatcher;
    private CancellationTokenSource? _probeCts;

    private bool _active;
    private TimeSpan? _scheduledAt;
    private string? _lastSignature;
    private string? _autoOpened; // the network whose page was opened by itself
    private string? _asked;      // the network that has had its pop-up
    private string _profile = "";
    private PortalState _lastState = PortalState.Online;

    private static SystemModSettings Settings => SettingsService.Instance.SystemMod;
    private static bool Looks => Settings.WifiSignIn;

    public WifiSignIn(CaptivePortalServices? services = null)
    {
        Services = services ?? new CaptivePortalServices();
        _wifiMini = new WifiMini(this);
    }

    public bool IsActive => _active;
    public bool IsTimerRunning => _timer?.IsEnabled == true;
    public PortalState CurrentState => _tracker.State;
    public string NetworkName => _tracker.NetworkName;
    public string DisplayHost => _tracker.DisplayHost;
    public Uri? PortalUrl => _tracker.PortalUrl;
    public bool IsWlan => _tracker.IsWlan;
    public bool IsPrivacy => PodPrivacy.Hides(PodPrivacy.Wifi);
    public bool IsInternetConnected => _tracker.Level == Windows.Networking.Connectivity.NetworkConnectivityLevel.InternetAccess
        && _tracker.State is PortalState.Online or PortalState.Connected;
    // A sign-in page was found and you haven't signed in yet.
    public bool IsWaiting => _active && Looks && _tracker.State is PortalState.SignInNeeded or PortalState.SigningIn;
    // Connected to a network that isn't letting anything through, while pod can do something about it.
    public bool IsHeldBack => _active && Looks && _tracker.Level == Windows.Networking.Connectivity.NetworkConnectivityLevel.ConstrainedInternetAccess;
    public WifiMini Mini => _wifiMini;

    // Something about the network is different.
    public event EventHandler? Changed;
    // A network wants a sign-in, once each time you join it, unless its page opened by itself.
    public event Action? Asked;
    public event Action? SignedIn;
    public event Action? Woke;

    public void Start()
    {
        if (_active) return;
        _active = true;
        _dispatcher = Dispatcher.CurrentDispatcher;
        _watch = new NetworkWatch(_dispatcher, OnNetworkSnapshot, Services.ReadNetwork, Services.UseSystemEvents, Services.UseNetworkEvents, () => Woke?.Invoke());
        _watch.Start();
        _wifiMini.NotifyChanged();
    }

    public void Stop()
    {
        if (!_active) return;
        _active = false;
        _watch?.Dispose();
        _watch = null;
        _timer?.Stop();
        _probeCts?.Cancel();
        _probeCts?.Dispose();
        _probeCts = null;
        _scheduledAt = null;
        Publish();
    }

    // A setting, or what privacy hides, is different.
    public void Refresh()
    {
        if (_active) Evaluate(); else Publish();
    }

    public void OnNetworkSnapshot(NetworkSnapshot snapshot)
    {
        if (!_active) return;
        var now = Services.Clock();
        _profile = snapshot.ProfileId;
        _tracker.Network(snapshot, now);
        if (snapshot.Level != Windows.Networking.Connectivity.NetworkConnectivityLevel.ConstrainedInternetAccess) _asked = null;
        Evaluate();
    }

    public void Evaluate()
    {
        _scheduledAt = null;
        if (!_active) return;
        _tracker.Tick(Services.Clock());
        // With the switch off a probe stays due, for when it's turned on.
        if (Looks && _tracker.ConsumeProbeDue()) LaunchProbe();

        bool asks = false;
        if (Looks && CurrentState == PortalState.SignInNeeded)
        {
            if (Settings.OpenSignInPage && !string.Equals(_autoOpened, NetworkName, StringComparison.Ordinal))
            {
                (_autoOpened, _asked) = (NetworkName, _profile);
                OpenPortal();
                return;
            }
            asks = _asked != _profile;
            _asked = _profile;
        }
        bool signedIn = Looks && CurrentState == PortalState.Connected && _lastState != PortalState.Connected;
        _lastState = CurrentState;

        Publish();
        Schedule();
        if (asks) Asked?.Invoke();
        if (signedIn) SignedIn?.Invoke();
    }

    private void LaunchProbe()
    {
        _probeCts?.Cancel();
        _probeCts?.Dispose();
        var cts = new CancellationTokenSource();
        _probeCts = cts;
        var ct = cts.Token;

        int sequence = _tracker.Sequence;
        Task.Run(async () =>
        {
            try
            {
                var result = await Services.Probe(ct).ConfigureAwait(false);
                if (ct.IsCancellationRequested) return;

                _dispatcher?.BeginInvoke(() =>
                {
                    if (!_active || cts.IsCancellationRequested) return;
                    _tracker.ProbeResult(result, sequence, Services.Clock());
                    Evaluate();
                });
            }
            catch (OperationCanceledException) { }
            catch
            {
                _dispatcher?.BeginInvoke(() =>
                {
                    if (!_active || cts.IsCancellationRequested) return;
                    _tracker.ProbeResult(PortalProbeResult.Fallback(), sequence, Services.Clock());
                    Evaluate();
                });
            }
        }, ct);
    }

    private void Publish()
    {
        string signature = $"{_active}|{IsWaiting}|{CurrentState}|{_tracker.Level}|{NetworkName}|{DisplayHost}|{IsPrivacy}";
        if (signature != _lastSignature)
        {
            _lastSignature = signature;
            Changed?.Invoke(this, EventArgs.Empty);
        }
        _wifiMini.NotifyChanged();
    }

    private void Schedule()
    {
        if (!_active || !(Looks || CurrentState == PortalState.Connected))
        {
            _timer?.Stop();
            _scheduledAt = null;
            return;
        }

        var now = Services.Clock();
        var nextDeadline = _tracker.NextTick(now);

        if (nextDeadline == null)
        {
            _timer?.Stop();
            _scheduledAt = null;
            return;
        }

        var target = nextDeadline.Value;
        if (target - now < TimeSpan.FromMilliseconds(50)) target = now + TimeSpan.FromMilliseconds(50);

        if (_timer?.IsEnabled == true && _scheduledAt is { } scheduled && scheduled <= target) return;

        _timer?.Stop();
        _timer ??= new DispatcherTimer();
        if (_timer.Tag == null)
        {
            _timer.Tick += (_, _) => Evaluate();
            _timer.Tag = this;
        }
        _scheduledAt = target;
        _timer.Interval = target - now;
        _timer.Start();
    }

    // Leaves the network, or on a cable just stops asking until it changes.
    public void Disconnect()
    {
        if (_tracker.IsWlan) Services.Disconnect();
        _tracker.Hide(Services.Clock());
        Evaluate();
    }

    public void OpenPortal()
    {
        Services.OpenUri(_tracker.PortalUrl?.AbsoluteUri ?? PortalUrlRules.FallbackUrl);
        _tracker.SignInClicked(Services.Clock());
        Evaluate();
    }

    public void OpenNetworks() => Services.OpenUri("ms-availablenetworks:");

    // The drawer, while no sign-in is waiting.
    public DrawerHome Home
    {
        get
        {
            System.Windows.Controls.Button Networks(Color surface) => PodHome.Button("Networks", OpenNetworks, filled: true, surface);
            if (!IsInternetConnected)
                return new DrawerHome("Not connected", null, "Not connected", "offline", () => new FrameworkElement[]
                    { PodHome.Note("Pick a network to get back online."), PodHome.Row(Networks(Surface)) });
            string network = IsPrivacy || string.IsNullOrWhiteSpace(NetworkName) ? "Connected" : NetworkName;
            return new DrawerHome(network, null, network, "online", () => new FrameworkElement[]
            {
                PodHome.Giant("Online", 36), PodHome.Note("If a network asks you to sign in, it shows up here."),
                PodHome.Row(Networks(ConnectedSurface))
            });
        }
    }

    // For Settings.
    public string Status => !_active ? "Off" : CurrentState switch
    {
        PortalState.SignInNeeded when Looks => $"{NetworkName} needs you to sign in",
        PortalState.SigningIn when Looks => $"Signing in to {NetworkName}\u2026",
        PortalState.FindingPortal when Looks => $"Checking {NetworkName}\u2026",
        _ => IsInternetConnected ? $"Online on {NetworkName}" : "Not connected"
    };
}
