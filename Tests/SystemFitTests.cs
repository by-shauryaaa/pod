using System;
using System.Linq;
using System.Reflection;
using System.Threading.Tasks;
using System.Windows;
using System.Windows.Automation;
using System.Windows.Controls;
using AgyPet.Config;
using AgyPet.Controls;
using AgyPet.Modules;
using AgyPet.Modules.CaptivePortal;
using AgyPet.Modules.Minis;
using AgyPet.Modules.SystemMod;
using AgyPet.Native;
using AgyPet.State;
using Windows.Networking.Connectivity;

// System among everything else pod shows: another mod's card, an approval, the drawer, an open always-on pill,
// full-screen apps, a pause and a screen reader. dotnet run --project Tests -- --ui-system-fit
static partial class Program
{
    // An always-on pill that opens.
    sealed class OpeningPill : IModule, IMiniSource, IMiniProvider
    {
        public string Id => "opening";
        public string Name => "Opening";
        public string Description => "";
        public bool IsEnabled { get; set; } = true;
        public bool HasSettings => false;
        public event System.ComponentModel.PropertyChangedEventHandler? PropertyChanged { add { } remove { } }
        public System.Collections.Generic.IReadOnlyList<IMiniProvider> Minis => new[] { this };
        public string MiniId => "opening.pill";
        public string MiniName => Name;
        public string MiniDescription => "";
        public System.Windows.Media.Geometry MiniIcon => MaterialSymbols.Today;
        public bool DefaultEnabled => true;
        public MiniPresentation MiniPresentation => new(true, MiniIcon, "Open me", System.Windows.Media.Colors.White);
        public event EventHandler? MiniPresentationChanged { add { } remove { } }
        public bool IsExpandable => true;
        public FrameworkElement CreateExpandedView() => new Border { Height = 60 };
    }

    static void RunUiSystemFitTest()
    {
        static void Check(bool ok, string message) { if (!ok) throw new Exception("System beside the rest: " + message); }
        var app = CreateTestApp();
        app.ShutdownMode = ShutdownMode.OnExplicitShutdown;
        foreach (var other in ModuleRegistry.Modules.Where(m => m.Id is not ("antigravity" or SystemModule.ModuleId)).ToArray()) ModuleRegistry.Modules.Remove(other);
        var probe = new ProbeCardModule();
        ModuleRegistry.Modules.Insert(0, probe);
        ModuleRegistry.Modules.Add(new OpeningPill());

        var settings = SettingsService.Instance;
        settings.EnableAntigravity = settings.SystemModEnabled = true;
        settings.UpdateSystemMod(s => { s.WifiSignIn = true; s.OpenSignInPage = false; });
        settings.HideInFullscreen = true;
        settings.UpdateAod(a => { a.Enabled = true; a.Trigger = AodTrigger.Always; a.Minis["datetime"] = true; a.Minis[WifiMini.Id] = true; });
        PetStateManager.Instance.ResetToReady(); PetStateManager.Instance.GoIdleNow();

        var rig = new SystemTests.UiRig();
        var system = (SystemModule)ModuleRegistry.Get(SystemModule.ModuleId)!;
        var online = new NetworkSnapshot(NetworkConnectivityLevel.InternetAccess, "home", "Home", true);
        system.UseServices(rig.Services, new CaptivePortalServices
        {
            ReadNetwork = () => online, Probe = _ => Task.FromResult(PortalProbeResult.Portal(new Uri("http://gateway.kiet.edu/login"))),
            OpenUri = rig.Opened.Add, Disconnect = () => true, UseSystemEvents = false, UseNetworkEvents = false
        });

        const BindingFlags flags = BindingFlags.Instance | BindingFlags.NonPublic;
        var window = CreateQuietPod();
        var paused = (EventHandler)typeof(AgyPet.MainWindow).GetMethod("OnPodPauseChanged", flags)!.CreateDelegate(typeof(EventHandler), window);
        PodPause.Changed += paused;
        var fullscreen = typeof(AgyPet.MainWindow).GetField("_aodFullscreen", flags)!;
        // pod asks Windows every 2 s. The test answers instead, whatever is really on the screen.
        var asksWindows = (System.Windows.Threading.DispatcherTimer)typeof(AgyPet.MainWindow).GetField("_aodFullscreenTimer", flags)!.GetValue(window)!;
        asksWindows.Interval = TimeSpan.FromHours(1);
        void Refresh() => typeof(AgyPet.MainWindow).GetMethod("UpdateWindowVisibility", flags)!.Invoke(window, null);
        var card = window.GetCard(SystemModule.ModuleId)!;
        var beside = window.GetCard("probe")!;
        double Left(FrameworkElement e) => e.TranslatePoint(new Point(), window).X;
        bool Showing() => card is { IsVisible: true, ActualWidth: > 0, Opacity: > 0 };
        void Caps(bool on) => system.Watch.OnKey(SystemSignals.CapsLock, on);
        async Task Gone() { for (int i = 0; system.Current != null || Showing(); i++) { if (i > 60) throw new Exception("the pop-up never left"); await Task.Delay(100); } await Task.Delay(350); }
        Exception? error = null;

        window.Loaded += async (_, _) =>
        {
            try
            {
                typeof(AgyPet.MainWindow).GetMethod("StartModules", flags)!.Invoke(window, null);
                await Task.Delay(700);
                Check(window.AodView.Visibility == Visibility.Visible && !Showing(), $"the always-on pills are up, and nothing else (pills {window.AodView.Visibility}, System {system.Current?.Kind}, Antigravity {window.GetCard("antigravity")!.Applied.Visibility})");
                Check(window.AodView.MiniCount == 3 && system.Wifi.Mini.MiniPresentation.Text == "Home", "with the Wi-Fi pill");

                // The always-on pills make way and come back
                Caps(true); await Task.Delay(700);
                Check(Showing() && window.AodView.Visibility != Visibility.Visible, "a pop-up takes the place of the always-on pills");
                Check(AutomationProperties.GetName(card.ActiveView) == "Caps Lock, on" && AutomationProperties.GetLiveSetting(card.ActiveView) == AutomationLiveSetting.Polite, "a screen reader is told once, politely");
                await Gone();
                Check(window.AodView.Visibility == Visibility.Visible, "and they come back");

                // Another mod's card
                probe.Set(CardVisibility.Normal); await Task.Delay(500);
                double width = beside.ActualWidth;
                Caps(false); await Task.Delay(500);
                Check(Showing() && beside.Visibility == Visibility.Visible && beside.ActualWidth == width, "it shows beside another mod");
                Check(Math.Abs(Left(card) - Left(beside) - width - PodVisualSpec.CardGap) < 1, $"as the last card, one gap away ({Left(beside)}+{width} then {Left(card)})");
                await Gone(); probe.Set(CardVisibility.Hidden); await Task.Delay(500);

                // An approval stays exactly where it is
                PetStateManager.Instance.ShowApprovalDemo(); await Task.Delay(700);
                var asks = window.GetCard("antigravity")!;
                double at = Left(asks), wide = asks.ActualWidth;
                Caps(true); await Task.Delay(500);
                Check(asks.Applied.HoldsPointerCriticalUi && Math.Abs(Left(asks) - at) < .6 && asks.ActualWidth == wide, $"an approval doesn't move under the pointer ({at} then {Left(asks)})");
                Check(Showing(), "with the pop-up next to it");
                PetStateManager.Instance.ResetToReady(); PetStateManager.Instance.GoIdleNow(); await Gone();

                // The drawer: it stays open, and the pop-up neither appears in it nor turns up late
                window.OpenModuleDrawer(); await Task.Delay(500);
                Check(window.IsModuleDrawerOpen, "the drawer opens");
                Caps(false); await Task.Delay(400);
                Check(window.IsModuleDrawerOpen && !Showing() && ((IPodModuleAccess)system).DrawerCard == null, $"a pop-up leaves an open drawer alone (drawer {window.IsModuleDrawerOpen}, card {card.Visibility} {card.ActualWidth} opacity {card.Opacity} seen {card.IsVisible}, parent {((FrameworkElement)card.Parent).Name} {((FrameworkElement)card.Parent).Opacity}, drawer card {((IPodModuleAccess)system).DrawerCard != null})");
                Check(system.IsTimerRunning, "while its time runs out");
                await Task.Delay(3400); Check(system.Current == null, "unseen");
                window.CloseModuleDrawer(); await Task.Delay(600); Check(!Showing(), "and it doesn't turn up afterwards");

                // An open always-on pill
                var pill = window.AodView.Minis.Select(v => v.Provider).First(p => p.IsExpandable);
                window.AodView.ToggleExpand(pill); await Task.Delay(400); Check(window.AodView.IsAnyMiniExpanded, "a pill opens");
                Caps(true); await Task.Delay(500);
                Check(window.AodView.IsAnyMiniExpanded && !Showing(), "a pop-up leaves an open pill alone");
                await Task.Delay(3400); window.AodView.CollapseExpanded(); await Task.Delay(700); Check(!Showing(), "and doesn't turn up afterwards");

                // Full screen
                window.SuppressFullscreenCheck = false; fullscreen.SetValue(window, true); Refresh();
                Check(window.IsPodHidden() && !window.IsVisible, "pod hides for a full-screen app");
                Caps(false); await Task.Delay(400);
                Check(!window.IsVisible && card.Layers.All(v => !((SystemCardView)v).IsMoving), "and a pop-up doesn't bring it back, or draw anything");
                await Task.Delay(3200); Check(system.Current == null && !system.IsTimerRunning, "its time still runs out");
                window.SuppressFullscreenCheck = true; fullscreen.SetValue(window, false); Refresh(); await Task.Delay(600);
                Check(window.IsVisible && !Showing(), "back from full screen, nothing old shows");

                // Pause
                Caps(true); await Task.Delay(400); Check(Showing(), "up before the pause");
                PodPause.PauseIndefinitely(); await Task.Delay(200);
                Check(!window.IsVisible && system.Current == null && !system.Watch.IsListening && !system.Wifi.IsActive && !system.IsTimerRunning && !system.Wifi.IsTimerRunning, "a pause stops all of it");
                Caps(false); await Task.Delay(100); Check(system.Current == null, "and it hears nothing");
                PodPause.Resume(); await Task.Delay(700);
                Check(window.IsVisible && system.Watch.IsListening && system.Wifi.IsActive && !Showing(), "resumed, it listens again and has nothing to say yet");
                Caps(true); await Task.Delay(500); Check(Showing(), "until something happens"); await Gone();

                // A sign-in: pop-up, then drawer, then its page
                online = new(NetworkConnectivityLevel.ConstrainedInternetAccess, "kiet", "KIET", true);
                system.Wifi.OnNetworkSnapshot(online); await Task.Delay(700);
                Check(Showing() && system.Current!.Kind == PopKind.SignIn, "a sign-in shows"); await Gone();
                Check(system.Wifi.Mini.MiniPresentation.Text == "Sign in", "the pill keeps asking");
                window.OpenModuleDrawer(); window.SelectDrawerModule(SystemModule.ModuleId); await Task.Delay(700);
                Check(window.IsModuleDrawerOpen && !Showing(), "and so does the drawer");
                system.OnCardClicked(); await Task.Delay(100);
                Check(rig.Opened.LastOrDefault() == "http://gateway.kiet.edu/login", "where a click opens the page");
                window.CloseModuleDrawer(); await Task.Delay(400);
            }
            catch (Exception ex) { error = ex; }
            finally { PodPause.Resume(); PodPause.Changed -= paused; window.Close(); app.Shutdown(); }
        };
        app.Run(window);
        system.Stop();
        settings.SystemModEnabled = false;
        if (error != null) throw error;
        Console.WriteLine("System beside the rest: always-on pills, another mod, an approval, the drawer, an open pill, full screen, pause, a screen reader and a sign-in from pop-up to page passed.");
    }
}
