using System.Windows;
using System.Windows.Media;
using AgyPet.Controls;
using AgyPet.Modules.CaptivePortal;
using AgyPet.Modules.Minis;

namespace AgyPet.Modules.SystemMod;

// Wi-Fi sign-in inside System: its pop-ups, the drawer and the always-on pill.
public sealed partial class SystemModule
{
    private bool _askLater, _inDrawer;
    // The drawer's card is a pop-up that's never in the queue.
    private SystemPop? _drawerPop;

    public WifiSignIn Wifi { get; private set; }

    // For Settings and the Overview tile.
    public string Status => !IsEnabled ? "Off" : Wifi.Status;
    public event EventHandler? StatusChanged;

    public IReadOnlyList<IMiniProvider> Minis => new IMiniProvider[] { Wifi.Mini };

    private WifiSignIn MakeWifi(CaptivePortalServices? services)
    {
        var wifi = new WifiSignIn(services);
        wifi.Changed += WifiChanged;
        wifi.Asked += AskToSignIn;
        wifi.SignedIn += () => Show(new SystemPop(PopKind.Online, wifi.NetworkName, IsWlan: wifi.IsWlan));
        wifi.Woke += () => _watch.OnWoke();
        return wifi;
    }

    private void WifiChanged(object? sender, EventArgs e)
    {
        if (Wifi.IsActive) _watch.OnNetwork(Wifi.IsInternetConnected, Wifi.IsHeldBack, Wifi.NetworkName, Wifi.IsWlan);
        // Neither may stay up once it isn't true.
        _queue.Remove(pop => !ReferenceEquals(pop, _sample)
            && (pop.Kind == PopKind.SignIn && !Wifi.IsWaiting || pop.Kind == PopKind.NoInternet && Wifi.IsInternetConnected), Services.Clock());
        if (!Wifi.IsWaiting) _askLater = false;
        Publish();
        StatusChanged?.Invoke(this, EventArgs.Empty);
    }

    private void AskToSignIn()
    {
        _askLater = Services.IsLocked();
        if (Wifi.IsWaiting) Show(new SystemPop(PopKind.SignIn, Wifi.NetworkName, IsWlan: Wifi.IsWlan));
    }

    private void Do(SignInChoice choice)
    {
        if (choice == SignInChoice.SignIn) Wifi.OpenPortal();
        else if (choice == SignInChoice.Disconnect) Wifi.Disconnect();
    }

    // The drawer shows the sign-in card while one is waiting. A pop-up that's just passing never appears there.

    public Geometry LauncherIcon => Wifi.IsInternetConnected ? MaterialSymbols.Wifi : Wifi.IsWaiting ? MaterialSymbols.CaptivePortal : MaterialSymbols.WifiOff;
    public Color LauncherColor => Wifi.IsInternetConnected ? WifiSignIn.ConnectedSurface : WifiSignIn.Surface;
    public CardPresentation? DrawerCard => !Wifi.IsWaiting ? null
        : new CardPresentation(CardVisibility.Normal, WifiSignIn.Surface, "sign-in", Width: PopSpec.For(PopKind.SignIn).Full);
    public DrawerHome? Home => Wifi.Home;
    public void HomeClicked() => Wifi.OpenNetworks();
    public void SetDrawerOpen(bool open) => _inDrawer = open;

    public FrameworkElement CreateDrawerCard()
    {
        var view = new SystemCardView(() => _drawerPop, () => SystemCardView.Over);
        view.Chosen += ChooseInDrawer;
        return view;
    }

    public void ApplyDrawerCard(FrameworkElement view, bool expanded)
    {
        if (!Wifi.IsWaiting) return;
        if (_drawerPop?.Name != Wifi.NetworkName || _drawerPop.IsWlan != Wifi.IsWlan) _drawerPop = new SystemPop(PopKind.SignIn, Wifi.NetworkName, IsWlan: Wifi.IsWlan);
        var (title, _) = _drawerPop.Words(HidesNetwork, false);
        string detail = Wifi.CurrentState == PortalState.SigningIn ? "Finish in your browser" : "Needs a sign-in";
        ((SystemCardView)view).Apply(new PopLook(_drawerPop, title, detail, _drawerPop.Spec.Full, Full: true, Open: expanded, HidesNetwork ? "" : Wifi.DisplayHost, Wifi.IsWlan));
    }

    private void ChooseInDrawer(SignInChoice choice)
    {
        if (Wifi.IsWaiting) Do(choice);
        if (choice == SignInChoice.NotNow) MainWindow.Instance?.CloseModuleDrawer();
    }
}
