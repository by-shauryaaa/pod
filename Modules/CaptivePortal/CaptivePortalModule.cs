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

public enum CaptivePortalDemoKind
{
    SignIn,
    SignInExpanded,
    SigningIn,
    Connected,
    Fallback,
    UnknownName,
    Privacy,
    MiniConnected,
    MiniNotConnected
}

public sealed class CaptivePortalModule : IPodCardModule, IPodModuleAccess, IModuleLifecycle, IMiniSource, INotifyPropertyChanged
{
    public const string ModuleId = "captiveportal";
    public static readonly Color Surface = PodVisualSpec.Canary;
    public static readonly Color ConnectedSurface = PodVisualSpec.Malachite;

    public CaptivePortalServices Services { get; private set; }
    private readonly PortalTracker _tracker = new();
    private readonly WifiMini _wifiMini;
    private NetworkWatch? _watch;
    private DispatcherTimer? _timer;
    private Dispatcher? _dispatcher;
    private CancellationTokenSource? _probeCts;

    private bool _started, _active, _hovered;
    private TimeSpan? _scheduledAt;
    private string? _lastSignature;
    private string? _autoOpenedProfileId;

    // Demo state
    private PortalState? _demoState;
    private string? _demoNetworkName;
    private string? _demoHost;
    private bool _demoExpanded;
    private bool _demoPrivacy;
    private bool? _demoConnected;
    private bool? _demoIsWlan;

    private static CaptivePortalSettings Settings => SettingsService.Instance.CaptivePortal;
    private bool Privacy => PodPrivacy.Hides(PodPrivacy.Wifi) || _demoPrivacy;

    public CaptivePortalModule(CaptivePortalServices? services = null)
    {
        Services = services ?? new CaptivePortalServices();
        _wifiMini = new WifiMini(this);
    }

    public void UseServices(CaptivePortalServices services)
    {
        if (_started) throw new InvalidOperationException("Set services before Start.");
        Services = services;
    }

    public string Id => ModuleId;
    public string Name => "Wi-Fi sign-in";
    public string Description => "Opens the sign-in page when a network needs authentication";
    public bool HasSettings => true;
    public NormalPodSize NormalSize => NormalPodSize.Medium;
    public bool IsEnabled
    {
        get => SettingsService.Instance.CaptivePortalEnabled;
        set => SettingsService.Instance.CaptivePortalEnabled = value;
    }

    public bool IsDemo => _demoState != null;
    public bool IsTimerRunning => _timer?.IsEnabled == true;
    public PortalState CurrentState => _demoState ?? _tracker.State;
    public string NetworkName => _demoNetworkName ?? _tracker.NetworkName;
    public string DisplayHost => _demoHost ?? _tracker.DisplayHost;
    public Uri? PortalUrl => _tracker.PortalUrl;
    public bool IsInternetConnected => _demoConnected ?? (!IsDemo
        ? (_tracker.Level == Windows.Networking.Connectivity.NetworkConnectivityLevel.InternetAccess && (_tracker.State == PortalState.Online || _tracker.State == PortalState.Connected))
        : (_demoState == PortalState.Connected || _demoState == PortalState.Online));
    public bool IsPrivacy => Privacy;
    public WifiMini Mini => _wifiMini;
    public IReadOnlyList<IMiniProvider> Minis => new IMiniProvider[] { _wifiMini };

    public event PropertyChangedEventHandler? PropertyChanged;
    public event EventHandler? PresentationChanged;
    public event EventHandler? StatusChanged;

    public void Start()
    {
        if (_started) return;
        _started = true;
        _dispatcher = Dispatcher.CurrentDispatcher;
        SettingsService.Instance.PropertyChanged += SettingsChanged;

        if (IsEnabled)
        {
            Activate();
        }
    }

    public void Stop()
    {
        if (!_started) return;
        Deactivate();
        _started = false;
        SettingsService.Instance.PropertyChanged -= SettingsChanged;
        StopDemo();
    }

    private void SettingsChanged(object? sender, PropertyChangedEventArgs e)
    {
        if (e.PropertyName is nameof(SettingsService.CaptivePortalEnabled) or nameof(SettingsService.CaptivePortal))
        {
            if (_started && IsEnabled && !_active) Activate();
            else if (!IsEnabled) { Deactivate(); StopDemo(); }
            PropertyChanged?.Invoke(this, new PropertyChangedEventArgs(nameof(IsEnabled)));
            Evaluate();
        }
        else if (e.PropertyName is nameof(SettingsService.PrivacyMode) or nameof(SettingsService.PrivacyHides))
        {
            Publish(true);
        }
    }

    private void Activate()
    {
        _active = true;
        _watch?.Dispose();
        _dispatcher = Dispatcher.CurrentDispatcher;
        _watch = new NetworkWatch(_dispatcher, OnNetworkSnapshot, Services.ReadNetwork, Services.UseSystemEvents, Services.UseNetworkEvents);
        _watch.Start();
    }

    private void Deactivate()
    {
        _active = _hovered = false;
        _watch?.Dispose();
        _watch = null;
        _timer?.Stop();
        _probeCts?.Cancel();
        _probeCts?.Dispose();
        _probeCts = null;
        _scheduledAt = null;
        Publish(true);
    }

    public void OnNetworkSnapshot(NetworkSnapshot snapshot)
    {
        if (!_active) return;
        var now = Services.Clock();
        _tracker.Network(snapshot, now);
        Evaluate();
    }

    public void Evaluate()
    {
        _scheduledAt = null;
        if (!_active && _demoState == null)
        {
            Publish();
            return;
        }

        var now = Services.Clock();
        _tracker.Tick(now);

        // Check if a probe needs to be launched
        if (_tracker.ConsumeProbeDue() && _demoState == null)
        {
            LaunchProbe();
        }

        // Auto-open logic
        if (Settings.AutoOpen && CurrentState == PortalState.SignInNeeded && _demoState == null)
        {
            if (_autoOpenedProfileId == null || !string.Equals(_autoOpenedProfileId, _tracker.NetworkName, StringComparison.Ordinal))
            {
                _autoOpenedProfileId = _tracker.NetworkName;
                OpenPortal();
            }
        }

        Publish();
        Schedule();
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

    private void Publish(bool force = false)
    {
        var state = CurrentState;
        string signature = $"{Presentation.ContentKey}|{state}|{NetworkName}|{DisplayHost}|{Privacy}";
        if (force || signature != _lastSignature)
        {
            _lastSignature = signature;
            PresentationChanged?.Invoke(this, EventArgs.Empty);
            StatusChanged?.Invoke(this, EventArgs.Empty);
        }
        _wifiMini?.NotifyChanged();
    }

    private void Schedule()
    {
        if (!_active || _demoState != null)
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

    public CardPresentation Presentation
    {
        get
        {
            if (_demoState == null && (!IsEnabled || CurrentState is PortalState.Online or PortalState.FindingPortal or PortalState.HiddenByUser))
            {
                return CardPresentation.Hidden;
            }

            var visibility = (_hovered || _demoExpanded) ? CardVisibility.Expanded : CardVisibility.Normal;
            var color = (CurrentState == PortalState.Connected) ? ConnectedSurface : Surface;
            return new CardPresentation(visibility, color, $"{visibility}|{CurrentState}|{Privacy}");
        }
    }

    public bool HoldsPointerCriticalUi => Presentation.Visibility == CardVisibility.Expanded;

    public void Disconnect()
    {
        if (IsDemo)
        {
            StopDemo();
            return;
        }
        if (_tracker.IsWlan)
        {
            Services.Disconnect();
        }
        _tracker.Hide(Services.Clock());
        Evaluate();
    }

    public FrameworkElement CreateContentView()
    {
        var view = new CaptivePortalCardView();
        view.DisconnectPressed += Disconnect;
        return view;
    }

    public void ApplyContent(FrameworkElement view) => ApplyDrawerCard(view, Presentation.Visibility == CardVisibility.Expanded);

    public void ApplyDrawerCard(FrameworkElement view, bool expanded)
    {
        if (view is CaptivePortalCardView card)
        {
            card.Apply(CurrentState, NetworkName, DisplayHost, expanded, Privacy, _demoIsWlan ?? _tracker.IsWlan);
        }
    }

    public void SetHovered(bool hovered)
    {
        _hovered = hovered;
        Publish(true);
    }

    public void OnCardClicked()
    {
        OpenPortal();
    }

    public void OpenPortal(bool manual = false)
    {
        if (IsDemo) return;

        string targetUrl = _tracker.PortalUrl?.AbsoluteUri ?? PortalUrlRules.FallbackUrl;
        Services.OpenUri(targetUrl);
        _tracker.SignInClicked(Services.Clock());
        Evaluate();
    }

    // IPodModuleAccess
    public Geometry LauncherIcon => IsInternetConnected ? MaterialSymbols.Wifi
        : IPodModuleAccess.LiveCard(this) != null ? MaterialSymbols.CaptivePortal : MaterialSymbols.WifiOff;
    public Color LauncherColor => IsInternetConnected ? ConnectedSurface : Surface;

    public DrawerHome? Home
    {
        get
        {
            System.Windows.Controls.Button Networks(Color surface) => PodHome.Button("Networks", OpenNetworks, filled: true, surface);
            if (!IsInternetConnected)
                return new DrawerHome("Not connected", null, "Not connected", "offline", () => new FrameworkElement[]
                    { PodHome.Note("Pick a network to get back online."), PodHome.Row(Networks(Surface)) });
            string network = Privacy || string.IsNullOrWhiteSpace(NetworkName) ? "Connected" : NetworkName;
            return new DrawerHome(network, null, network, "online", () => new FrameworkElement[]
            {
                PodHome.Giant("Online", 36), PodHome.Note("If a network asks you to sign in, it shows up here."),
                PodHome.Row(Networks(ConnectedSurface))
            });
        }
    }
    public void HomeClicked() => OpenNetworks();
    private void OpenNetworks() { if (!IsDemo) Services.OpenUri("ms-availablenetworks:"); }

    public void ShowDemo(CaptivePortalDemoKind kind)
    {
        _demoExpanded = kind is CaptivePortalDemoKind.SignInExpanded;
        _demoPrivacy = kind is CaptivePortalDemoKind.Privacy;

        switch (kind)
        {
            case CaptivePortalDemoKind.SignIn:
                _demoState = PortalState.SignInNeeded;
                _demoNetworkName = "KIET";
                _demoHost = "gateway.kiet.edu";
                break;
            case CaptivePortalDemoKind.SignInExpanded:
                _demoState = PortalState.SignInNeeded;
                _demoNetworkName = "KIET";
                _demoHost = "gateway.kiet.edu";
                break;
            case CaptivePortalDemoKind.SigningIn:
                _demoState = PortalState.SigningIn;
                _demoNetworkName = "KIET";
                _demoHost = "gateway.kiet.edu";
                break;
            case CaptivePortalDemoKind.Connected:
                _demoState = PortalState.Connected;
                _demoNetworkName = "KIET";
                _demoHost = "gateway.kiet.edu";
                break;
            case CaptivePortalDemoKind.Fallback:
                _demoState = PortalState.SignInNeeded;
                _demoNetworkName = "KIET";
                _demoHost = "Windows sign-in page";
                break;
            case CaptivePortalDemoKind.UnknownName:
                _demoState = PortalState.SignInNeeded;
                _demoNetworkName = "Wi-Fi";
                _demoHost = "10.10.0.1";
                break;
            case CaptivePortalDemoKind.Privacy:
                _demoState = PortalState.SignInNeeded;
                _demoNetworkName = "Wi-Fi";
                _demoHost = string.Empty;
                _demoIsWlan = true;
                break;
            case CaptivePortalDemoKind.MiniConnected:
                _demoState = PortalState.Online;
                _demoNetworkName = "KIET";
                _demoHost = string.Empty;
                _demoConnected = true;
                _demoIsWlan = true;
                break;
            case CaptivePortalDemoKind.MiniNotConnected:
                _demoState = PortalState.FindingPortal;
                _demoNetworkName = "KIET";
                _demoHost = string.Empty;
                _demoConnected = false;
                _demoIsWlan = true;
                break;
        }

        _timer?.Stop();
        Publish(true);
    }

    public void StopDemo()
    {
        if (_demoState == null) return;
        _demoState = null;
        _demoNetworkName = null;
        _demoHost = null;
        _demoExpanded = false;
        _demoPrivacy = false;
        _demoConnected = null;
        _demoIsWlan = null;
        Evaluate();
    }
}
