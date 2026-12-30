using System.ComponentModel;
using System.Windows;
using System.Windows.Interop;
using System.Windows.Media;
using System.Windows.Threading;
using AgyPet.Config;
using AgyPet.Controls;
using AgyPet.Modules.CaptivePortal;
using AgyPet.Modules.Minis;
using AgyPet.Utils;

namespace AgyPet.Modules.SystemMod;

// Short pop-ups for what the PC just did: keys, power, Wi-Fi, mic and camera, updates.
// docs/system-module-plan.md. SystemWatch notices, PopQueue decides what's up, SystemCardView draws it.
public sealed partial class SystemModule : IPodCardModule, IPodModuleAccess, IModuleLifecycle, IMiniSource
{
    public const string ModuleId = "system";
    // Every pop-up shares one key, so one turns into the next without a fade. Only the open sign-in card has its own.
    private const string PopKey = "system", OpenKey = "system-sign-in";

    private readonly PopQueue _queue = new();
    private SystemWatch _watch;
    private DispatcherTimer? _timer;
    private Dispatcher? _dispatcher;
    private HwndSource? _window;
    private bool _started, _over;
    private Point _pointerAt;
    private SystemPop? _seen, _read, _sample;
    private (SystemPop Pop, string Title, double Width) _short;

    public SystemServices Services { get; private set; }

    public SystemModule(SystemServices? services = null, CaptivePortalServices? network = null)
    {
        Services = services ?? new SystemServices();
        _watch = MakeWatch();
        Wifi = MakeWifi(network);
    }

    public void UseServices(SystemServices? services = null, CaptivePortalServices? network = null)
    {
        if (_started) throw new InvalidOperationException("Set services before Start.");
        if (services != null) (Services, _watch) = (services, null!);
        _watch ??= MakeWatch();
        if (network != null) Wifi = MakeWifi(network);
    }

    private SystemWatch MakeWatch()
    {
        var watch = new SystemWatch(Services);
        watch.Noticed += Show;
        watch.Changed += Schedule;
        return watch;
    }

    public string Id => ModuleId;
    public string Name => "System";
    public string Description => "Quick pop-ups for Caps Lock, power, Wi-Fi, your mic and camera, and updates";
    public bool HasSettings => true;
    public NormalPodSize NormalSize => NormalPodSize.Medium;
    public bool IsEnabled
    {
        get => SettingsService.Instance.SystemModEnabled;
        set => SettingsService.Instance.SystemModEnabled = value;
    }

    private static SystemModSettings Settings => SettingsService.Instance.SystemMod;

    internal SystemWatch Watch => _watch;
    public SystemPop? Current => _queue.Current;
    public bool IsOpen => _queue.IsHeld;
    public bool IsTimerRunning => _timer?.IsEnabled == true;

    public event PropertyChangedEventHandler? PropertyChanged;
    public event EventHandler? PresentationChanged;

    // Key and power messages arrive on pod's own window.
    public void Attach(HwndSource? window)
    {
        _window = window;
        if (_started) Listen();
    }

    public void Start()
    {
        if (_started) return;
        _started = true;
        _dispatcher = Dispatcher.CurrentDispatcher;
        SettingsService.Instance.PropertyChanged += SettingsChanged;
        if (Services.UseSystemEvents) UserActivity.Instance.SessionChanged += SessionChanged;
        Listen();
    }

    public void Stop()
    {
        if (!_started) return;
        _started = _askLater = false;
        SettingsService.Instance.PropertyChanged -= SettingsChanged;
        if (Services.UseSystemEvents) UserActivity.Instance.SessionChanged -= SessionChanged;
        Listen();
        _queue.Clear();
        Publish();
    }

    private void Listen()
    {
        bool on = _started && IsEnabled;
        _watch.Apply(on ? Settings : null, _window);
        if (on) Wifi.Start(); else Wifi.Stop();
        Schedule();
    }

    private void SettingsChanged(object? sender, PropertyChangedEventArgs e)
    {
        if (e.PropertyName is nameof(SettingsService.SystemMod) or nameof(SettingsService.SystemModEnabled))
        {
            Listen();
            Wifi.Refresh();
            // Whatever was just switched off leaves at once.
            _queue.Remove(pop => !ReferenceEquals(pop, _sample) && (!IsEnabled || !PopSpec.IsWanted(pop.Kind, Settings)), Services.Clock());
            PropertyChanged?.Invoke(this, new PropertyChangedEventArgs(nameof(IsEnabled)));
            Publish();
        }
        else if (e.PropertyName is nameof(SettingsService.PrivacyMode) or nameof(SettingsService.PrivacyHides) or nameof(SettingsService.AnimationMode))
        {
            Wifi.Refresh();
            Publish();
        }
    }

    private void SessionChanged(object? sender, EventArgs e) => _dispatcher?.BeginInvoke(OnSessionChanged);

    public void OnSessionChanged()
    {
        if (!_started || !IsEnabled) return;
        if (Services.IsLocked())
        {
            if (_sample == null && _queue.Has(PopKind.SignIn)) _askLater = true;
            _queue.Clear();
            Publish();
            return;
        }
        _watch.OnUnlocked();
        // A laptop opened somewhere new joins the network while it's still locked.
        if (_askLater) AskToSignIn();
    }

    // Nothing shows, or waits, while nobody could see it.
    private void Show(SystemPop pop)
    {
        if (Services.IsLocked() || Services.IsGame()) return;
        _queue.Add(pop, Services.Clock());
        Publish();
    }

    private void Publish()
    {
        if (_queue.Current == null) _over = false;
        if (!ReferenceEquals(_seen, _queue.Current))
        {
            // One that appears under a pointer lying still stays short until the pointer moves.
            if (_queue.Current != null && _seen?.Kind != _queue.Current.Kind) _pointerAt = Services.Pointer();
            _seen = _queue.Current;
        }
        PresentationChanged?.Invoke(this, EventArgs.Empty);
        Schedule();
    }

    // One timer, set for the next thing that happens by itself. With nothing coming up it doesn't run.
    private void Schedule()
    {
        TimeSpan? next = new[] { _queue.Next, _watch.Next }.Min();
        if (next is not { } at) { _timer?.Stop(); return; }
        if (_timer == null)
        {
            _timer = new DispatcherTimer();
            _timer.Tick += (_, _) => { _timer.Stop(); Tick(); };
        }
        _timer.Stop();
        _timer.Interval = TimeSpan.FromMilliseconds(Math.Clamp((at - Services.Clock()).TotalMilliseconds, 1, int.MaxValue));
        _timer.Start();
    }

    public void Tick()
    {
        var before = _queue.Current;
        _watch.Tick();
        _queue.Tick(Services.Clock());
        if (ReferenceEquals(before, _queue.Current)) Schedule(); else Publish();
    }

    // What the card says

    private static bool HidesNetwork => PodPrivacy.Hides(PodPrivacy.Wifi);
    private static bool HidesApp => PodPrivacy.Hides(PodPrivacy.Apps);

    private bool IsSignInOpen => _queue is { IsHeld: true, Current.Kind: PopKind.SignIn };

    private PopLook? Look
    {
        get
        {
            if (_queue.Current is not { } pop) return null;
            var (title, detail) = pop.Words(HidesNetwork, HidesApp);
            bool full = _queue.IsHeld, open = IsSignInOpen;
            if (open) detail = "Needs a sign-in";
            string host = HidesNetwork ? "" : ReferenceEquals(pop, _sample) ? "login.kiet.edu" : Wifi.DisplayHost;
            return new PopLook(pop, title, detail, full ? pop.Spec.Full : ShortWidth(pop, title), full, open, host, pop.IsWlan);
        }
    }

    private double ShortWidth(SystemPop pop, string title)
    {
        if (!ReferenceEquals(_short.Pop, pop) || _short.Title != title) _short = (pop, title, PopFace.ShortWidth(pop.Kind, title));
        return _short.Width;
    }

    public CardPresentation Presentation => Look is not { } look
        ? CardPresentation.Hidden
        : new CardPresentation(look.Open ? CardVisibility.Expanded : CardVisibility.Normal, look.Pop.Spec.Card, look.Open ? OpenKey : PopKey,
            HoldsPointerCriticalUi: look.Open, Width: look.Width, ColourFades: false);

    public FrameworkElement CreateContentView()
    {
        var view = new SystemCardView(() => _queue.Current, () => (Services.Clock() - _queue.StartedAt).TotalMilliseconds);
        view.PointerMoved += PointerMoved;
        view.Chosen += Choose;
        return view;
    }

    public void ApplyContent(FrameworkElement view)
    {
        var look = Look;
        ((SystemCardView)view).Apply(look);
        if (look is not { } now || ReferenceEquals(_read, now.Pop)) return;
        bool isNews = _read?.Kind != now.Pop.Kind;
        _read = now.Pop;
        if (isNews) ((SystemCardView)view).Announce(Spoken(now));
    }

    // "Caps Lock, on". A name keeps its capitals.
    private static string Spoken(PopLook look) => look.Pop.Kind is PopKind.Online or PopKind.NoInternet
        ? $"{look.Title}, {look.Detail}" : $"{look.Title}, {char.ToLower(look.Detail[0])}{look.Detail[1..]}";

    // Pointing and clicking

    public void SetHovered(bool hovered)
    {
        _over = hovered && _queue.Current != null;
        if (!hovered) Hold(false);
        else PointerMoved();
    }

    private void PointerMoved()
    {
        if (!_over || _queue.IsHeld) return;
        var at = Services.Pointer();
        if (Math.Abs(at.X - _pointerAt.X) + Math.Abs(at.Y - _pointerAt.Y) > 2) Hold(true);
    }

    private void Hold(bool on)
    {
        if (on == _queue.IsHeld) return;
        _queue.Hold(on, Services.Clock());
        // Right after plugging in or out Windows doesn't know the time yet. By now it may.
        if (on && _queue.Current is { Spec.IsBattery: true, Time: null } pop && !ReferenceEquals(pop, _sample))
        {
            var now = Services.ReadBattery();
            _queue.Update(pop with { Time = now.OnAc ? now.ToFull : now.Remaining });
        }
        Publish();
    }

    public void OnCardClicked()
    {
        if (_inDrawer) { ChooseInDrawer(SignInChoice.SignIn); return; }
        if (_queue.Current is not { } pop) return;
        if (pop.Kind == PopKind.SignIn) { Choose(SignInChoice.SignIn); return; }
        Close();
        if (pop.Spec.Link.Length > 0) Open(pop, pop.Spec.Link);
    }

    public void Choose(SignInChoice choice)
    {
        if (_queue.Current is not { Kind: PopKind.SignIn } pop) return;
        Close();
        if (!ReferenceEquals(pop, _sample)) Do(choice);
    }

    private void Open(SystemPop pop, string link)
    {
        if (!ReferenceEquals(pop, _sample)) Services.OpenUri(link);
    }

    private void Close()
    {
        _queue.Close(Services.Clock());
        Publish();
    }

    // Previews, for Settings and tests. They do nothing but look right.

    public void ShowDemo(PopKind kind, bool open = false)
    {
        _dispatcher ??= Dispatcher.CurrentDispatcher;
        _sample = Sample(kind);
        _queue.Clear();
        _queue.Add(_sample, Services.Clock());
        if (open) _queue.Hold(true, Services.Clock());
        Publish();
    }

    public void StopDemo()
    {
        if (_sample == null) return;
        _queue.Remove(pop => ReferenceEquals(pop, _sample), Services.Clock());
        _sample = null;
        Publish();
    }

    public static SystemPop Sample(PopKind kind) => kind switch
    {
        PopKind.PluggedIn => new(kind, Percent: 72, Time: TimeSpan.FromMinutes(38), Charging: true),
        PopKind.Unplugged => new(kind, Percent: 72, Time: TimeSpan.FromMinutes(310)),
        PopKind.BatteryLow or PopKind.LowSaver => new(kind, Percent: 30, Time: TimeSpan.FromMinutes(80)),
        PopKind.Saver => new(kind, Percent: 54),
        PopKind.LastWarning => new(kind, Percent: 10, Time: TimeSpan.FromMinutes(19)),
        PopKind.Full => new(kind, Percent: 100),
        PopKind.SignIn or PopKind.Online => new(kind, "KIET-Guest"),
        PopKind.NoInternet => new(kind, "Home Wi-Fi"),
        PopKind.Mic or PopKind.Camera or PopKind.MicAndCamera => new(kind, "Zoom"),
        _ => new(kind)
    };
}
