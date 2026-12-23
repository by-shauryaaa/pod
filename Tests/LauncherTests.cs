using System;
using System.Linq;
using System.Reflection;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Media;
using System.Windows.Threading;
using AgyPet;
using AgyPet.Config;
using AgyPet.Controls;
using AgyPet.Modules;
using AgyPet.State;

static partial class Program
{
    static void LauncherControllerTests()
    {
        var hidden = new ProbeCardModule();
        var controller = new PodLauncherController();
        controller.Refresh(new IModule[] { hidden });
        Check(controller.EnabledModules.Count == 1, "Enabled hidden modules belong in the drawer");
        var before = hidden.Presentation;
        controller.Open();
        Check(controller.Select(hidden.Id) && hidden.Presentation == before, "Selection does not activate a hidden module");
        hidden.Set(CardVisibility.Normal);
        controller.Refresh(new IModule[] { hidden });
        Check(controller.SelectedModuleId == hidden.Id, "Activity changes retain drawer selection and enablement");
        hidden.IsEnabled = false;
        controller.Refresh(new IModule[] { hidden });
        Check(!controller.IsOpen && controller.SelectedModuleId == null, "Disabling the final module closes the drawer");
        Check(!controller.Select(hidden.Id), "Disabled module cannot be selected");
        Console.WriteLine("Module drawer catalogue, selection and notification independence tests passed.");
    }

    static void RunUiLauncherTest()
    {
        var app = CreateTestApp();
        // The shape on its own: circles, one stretched pill, and one card hanging out of a one-row shell.
        var row = new PodLauncherView();
        var four = Enumerable.Range(0, 4).Select(_ => (IPodCardModule)new ProbeCardModule()).ToArray();
        SettingsService.Instance.CurrentConfig.AnimationMode = AnimationMode.Off;
        row.ShowModules(four);
        Check(row.TargetWidth == 335 && row.RestWidth == 335 && row.HangHeight == 46 && row.Circles.Select(c => c.Width).SequenceEqual(new[] { 200.0, 40, 40, 40 }),
            "The drawer opens as a pill and three circles in one row");
        var probe = row.Circles[1];
        row.Circles[0].Stretch(false); probe.Stretch(true); row.Tick();
        Check(probe.Width == 200 && probe.Height == 40 && row.CurrentWidth == 335 && ((ProbeCardModule)four[1]).DrawerOpens == 0,
            $"Stretching only widens the circle ({probe.Width} × {probe.Height})");
        probe.Open(true); row.Tick();
        Check(probe.Width == 200 && probe.Height == 100 && row.CurrentWidth == 335 && row.HangHeight == 106,
            $"Opening grows down at the same width ({probe.Width} × {probe.Height})");
        Check(((ProbeCardModule)four[1]).DrawerOpens == 1, "The mod knows it is being looked at");
        ((ProbeCardModule)four[1]).Set(CardVisibility.Normal); probe.Refresh(); row.Tick();
        Check(probe.ShowsCard && probe.Width == 150 && probe.Height == 120, $"Something going on swaps in the mod's own card ({probe.Width} × {probe.Height})");
        ((ProbeCardModule)four[1]).Set(CardVisibility.Hidden);
        row.ShowModules(four.Where(m => m != four[0]).ToArray());
        Check(row.Circles[0] == probe && probe.IsOpen, "An open card survives another mod being switched off");
        // Handing over from one circle to another keeps both ends of the row still, on every frame.
        SettingsService.Instance.CurrentConfig.AnimationMode = AnimationMode.Reduced;
        row.Clear(); row.ShowModules(four);
        Check(row.Circles[0].Width == 200 && !row.Circles.Any(c => c.IsAnimating), "The first pill is simply there; it doesn't stretch while the drawer opens");
        void Run(int ms, Action frame) { var w = System.Diagnostics.Stopwatch.StartNew(); while (w.ElapsedMilliseconds < ms) { row.Tick(); frame(); System.Threading.Thread.Sleep(5); } }
        double wide = row.CurrentWidth, drift = 0; int frames = 0;
        row.Circles[0].Stretch(false); row.Circles[2].Stretch(true);
        Run(300, () => { frames++; drift = Math.Max(drift, Math.Abs(row.CurrentWidth - wide)); });
        Check(wide == 335 && row.Circles[2].Width == 200 && frames > 10 && drift < 1, $"The row keeps its width while one circle hands over to another (moved {drift:0.00} over {frames} frames)");
        void Pump(int ms)
        {
            var frame = new DispatcherFrame();
            var wait = new DispatcherTimer { Interval = TimeSpan.FromMilliseconds(ms) };
            wait.Tick += (_, _) => { wait.Stop(); frame.Continue = false; };
            wait.Start();
            Dispatcher.PushFrame(frame);
        }
        // Pointing hands the pill over, never opens anything, and takes a pointer that moves.
        var at = new Point(100, 20);
        int stretches = 0, opens = 0;
        void Enter(DrawerCircle c) => c.RaiseEvent(new System.Windows.Input.MouseEventArgs(System.Windows.Input.Mouse.PrimaryDevice, 0) { RoutedEvent = UIElement.MouseEnterEvent });
        row.Clear(); row.CursorPosition = () => at;
        row.StretchRequested += _ => stretches++; row.OpenRequested += _ => opens++;
        row.ShowModules(four);
        Enter(row.Circles[1]); Pump(250);
        Check(stretches == 0, "A drawer that opens under a still pointer keeps its first pill");
        at = new Point(101, 20);
        Enter(row.Circles[1]); Pump(250);
        Check(stretches == 1, "Pointing at a circle asks for the pill");
        Pump(600);
        Check(stretches == 1 && opens == 0, "and resting there opens nothing");
        ((System.Windows.Controls.Button)typeof(DrawerCircle).GetField("_button", BindingFlags.Instance | BindingFlags.NonPublic)!.GetValue(row.Circles[1])!)
            .RaiseEvent(new RoutedEventArgs(System.Windows.Controls.Primitives.ButtonBase.ClickEvent));
        Check(opens == 1, "Only a click does");
        row.Clear();
        SettingsService.Instance.CurrentConfig.AnimationMode = AnimationMode.FollowWindows;
        var settings = SettingsService.Instance;
        settings.EnableAntigravity = true;
        settings.DeveloperMode = true; // unlocks Calendar
        settings.CalendarEnabled = true;
        var calendarModule = (AgyPet.Modules.Calendar.CalendarModule)ModuleRegistry.Get("calendar")!;
        calendarModule.UseServices(new AgyPet.Modules.Calendar.CalendarServices
            { Secrets = new AgyPet.Security.MemorySecretStore(), UseSystemEvents = false });
        PetStateManager.Instance.ResetToReady();
        var window = CreateQuietPod();
        const BindingFlags flags = BindingFlags.Instance | BindingFlags.NonPublic;
        T Field<T>(string name) => (T)typeof(MainWindow).GetField(name, flags)!.GetValue(window)!;
        void Call(string name, params object[] args) => typeof(MainWindow).GetMethod(name, flags)!.Invoke(window, args);
        var drawer = Field<PodLauncherView>("_launcherView");
        var shell = (Border)window.FindName("ShellBorder");
        var ag = window.GetCard("antigravity")!;
        var calendar = window.GetCard("calendar")!;
        void Open()
        {
            window.OpenModuleDrawer();
            Field<DispatcherTimer>("_launcherPointerTimer").Stop();
            window.UpdateLayout();
        }
        void Save(string name)
        {
            window.UpdateLayout();
            var bitmap = new System.Windows.Media.Imaging.RenderTargetBitmap((int)Math.Ceiling(window.ActualWidth),
                (int)Math.Ceiling(window.ActualHeight), 96, 96, PixelFormats.Pbgra32);
            var backdrop = new DrawingVisual();
            using (var drawing = backdrop.RenderOpen())
                drawing.DrawRectangle(Brushes.WhiteSmoke, null, new Rect(0, 0, window.ActualWidth, window.ActualHeight));
            bitmap.Render(backdrop);
            bitmap.Render(window);
            var encoder = new System.Windows.Media.Imaging.PngBitmapEncoder();
            encoder.Frames.Add(System.Windows.Media.Imaging.BitmapFrame.Create(bitmap));
            System.IO.Directory.CreateDirectory("Tests/Output");
            using var output = System.IO.File.Create("Tests/Output/" + name + ".png");
            encoder.Save(output);
        }
        bool Hit(Point point) => (bool)typeof(MainWindow).GetMethod("IsPointOnPod", flags)!.Invoke(window, new object[] { point })!;
        int phase = 0;
        var clock = System.Diagnostics.Stopwatch.StartNew();
        var total = System.Diagnostics.Stopwatch.StartNew();
        var timer = new DispatcherTimer { Interval = TimeSpan.FromMilliseconds(50) };
        double agX = 0;
        CardPresentation? before = null;
        bool checkedLeftCorner = false;
        // Once the drawer stands, its left end and the circles before the stretched one never move.
        var ends = new List<double>();
        bool watching = false;
        CompositionTarget.Rendering += (_, _) => { if (watching && window.IsModuleDrawerOpen) ends.Add(window.Left + Canvas.GetLeft(shell)); };
        void Next() { phase++; clock.Restart(); }
        timer.Tick += (_, _) =>
        {
            if (total.Elapsed.TotalSeconds > 20) { timer.Stop(); window.Close(); return; }
            if (clock.Elapsed.TotalMilliseconds < 400 || window.IsAnimating) return;
            switch (phase)
            {
                case 0:
                    Check(calendar.Visibility == Visibility.Collapsed, "Inactive calendar notification remains hidden");
                    Call("SetLauncherCorner", PodLauncherCorner.Right);
                    Next(); break;
                case 1:
                    if (!checkedLeftCorner)
                    {
                        Check(shell.CornerRadius == new CornerRadius(23, 23, 6, 23), "Only bottom-right corner reveals");
                        var bottomRight = shell.TranslatePoint(new Point(shell.ActualWidth - 3, shell.ActualHeight - 3), window);
                        Check(Hit(bottomRight), "Revealed black corner participates in native hit testing");
                        Save("launcher-corner");
                        Call("SetLauncherCorner", PodLauncherCorner.Left);
                        checkedLeftCorner = true;
                        clock.Restart(); break;
                    }
                    Check(shell.CornerRadius == new CornerRadius(23, 23, 23, 6), "Nearest corner switches to bottom-left only");
                    Open(); Next(); break;
                case 2:
                    Save("launcher-all-modules");
                    Check(drawer.Circles.Count == 2 && drawer.CurrentWidth == 249 && drawer.Stretched == drawer.Circles[0], $"Two enabled modules form a pill and a circle: 200 + 3 + 40 + 6 (actual {drawer.CurrentWidth})");
                    Check(calendar.Visibility == Visibility.Collapsed && ag.Width == 40 && ag.Opacity == 0 && !ag.IsHitTestVisible,
                        "Browsing replaces notification visuals without changing their presentation");
                    Check(Math.Abs(shell.Width - 249) < 1 && Canvas.GetTop(drawer) == 0
                        && Canvas.GetLeft(drawer) == Canvas.GetLeft(shell), "Minis occupy the main shell at the original pod position");
                    Check(!Hit(shell.TranslatePoint(new Point(-5, 20), window)), "Hidden automatic cards do not intercept outside the browsing shell");
                    Check(Hit(shell.TranslatePoint(new Point(20, 20), window)), "Drawer is included in native hit testing");
                    Check(!Hit(shell.TranslatePoint(new Point(-10, 20), window)), "Transparent area stays click-through");
                    watching = true;
                    before = calendar.Module.Presentation;
                    Call("StretchDrawerModule", "calendar"); Next(); break;
                case 3:
                    var pill = drawer.Stretched!;
                    Check(pill.Module.Id == "calendar" && !pill.IsOpen && window.SelectedDrawerModuleId == null, "Pointing at a circle only stretches it");
                    Check(calendar.Module.Presentation == before && calendar.Visibility == Visibility.Collapsed,
                        "Manual calendar access keeps its notification hidden");
                    Check(pill.Width == 150 && pill.Height == 40 && shell.Width == 199 && shell.Height == 46, $"The pill stays inside the one-row shell ({pill.Width}, {shell.Width})");
                    Save("launcher-calendar-normal");
                    window.SelectDrawerModule("calendar"); Next(); break;
                case 4:
                    var card = drawer.OpenCircle!;
                    Check(card.Width == 150 && card.Height > 70 && shell.Width == 199 && shell.Height == 46, "Opening grows down at the same width; the shell stays put");
                    Check(window.Height >= card.Height + 6 && Hit(card.TranslatePoint(new Point(75, card.Height - 10), window)), "The hanging card is inside the window and takes the pointer");
                    Check(!Hit(shell.TranslatePoint(new Point(20, 60), window)), "Beside the hanging card stays click-through");
                    Check(calendar.Module.Presentation == before, "Opening does not change notification state");
                    Save("launcher-calendar-controls");
                    Call("StretchDrawerModule", new object[] { null! }); Next(); break;
                case 5:
                    Check(window.SelectedDrawerModuleId == null && Math.Abs(shell.Width - 249) < 1
                        && drawer.HangHeight == 46 && drawer.Stretched == drawer.Circles[0], "Closing the card leaves one pill");
                    watching = false;
                    Check(ends.Count > 10 && ends.Max() - ends.Min() < 0.5, $"The drawer's left end stays put through stretching, opening and closing ({ends.Max() - ends.Min():0.00} over {ends.Count} frames)");
                    window.SelectDrawerModule("calendar");
                    settings.CalendarEnabled = false;
                    Next(); break;
                case 6:
                    Check(window.SelectedDrawerModuleId == null && shell.Width == 206 && drawer.Stretched?.Module.Id == "antigravity", "Settings disable removes a selected module, and the pill passes on");
                    before = ag.Module.Presentation;
                    window.SelectDrawerModule("antigravity"); Next(); break;
                case 7:
                    Check(ag.Module.Presentation == before && !PetStateManager.Instance.IsExpanded,
                        "Antigravity access does not mutate state or expansion");
                    PetStateManager.Instance.ShowWorkingCollapsedDemo(); Next(); break;
                case 8:
                    Check(window.IsModuleDrawerOpen && ag.Opacity == 0 && ag.Width == 200,
                        "New activity updates the automatic card while browsing retains the selected view");
                    Check(drawer.OpenCircle is { ShowsCard: true, Width: 200 } work && work.OpenView is PillContentView, "and the open circle becomes Antigravity's own card");
                    Save("launcher-antigravity-working");
                    window.CloseModuleDrawer(); Next(); break;
                case 9:
                    Check(ag.Opacity == 1 && shell.Width == 206 && ag.Applied == ag.Module.Presentation,
                        "Dismissal restores the latest notification rather than the pre-browsing snapshot");
                    Save("launcher-restored-notification");
                    Open();
                    PetStateManager.Instance.ShowApprovalDemo(); Next(); break;
                case 10:
                    Check(!window.IsModuleDrawerOpen && ag.Applied.HoldsPointerCriticalUi, "Incoming approval dismisses browsing immediately");
                    agX = Canvas.GetLeft(ag) + window.Left;
                    Open(); window.SelectDrawerModule("antigravity"); Next(); break;
                case 11:
                    Check(Math.Abs(Canvas.GetLeft(ag) + window.Left - agX) < .01, "Manual access does not move approval targets");
                    Check(!window.IsModuleDrawerOpen && drawer.Visibility == Visibility.Collapsed
                        && ag.Opacity == 1 && Equals(ag.ReadLocalValue(UIElement.IsHitTestVisibleProperty), true),
                        "Browsing cannot replace a pending approval");
                    Save("launcher-protected-approval");
                    window.CloseModuleDrawer();
                    PetStateManager.Instance.ResetToReady();
                    settings.EnableAntigravity = false; Next(); break;
                case 12:
                    Check(window.Visibility == Visibility.Hidden, "Existing all-hidden behaviour is preserved");
                    settings.CalendarEnabled = true;
                    Open(); window.SelectDrawerModule("calendar"); Next(); break;
                case 13:
                    Check(window.Visibility == Visibility.Visible && shell.Visibility == Visibility.Visible
                        && Canvas.GetTop(drawer) == 0 && shell.Width == drawer.CurrentWidth,
                        "Explicit menu access uses the same shell without a fallback notification card");
                    window.CloseModuleDrawer(); Next(); break;
                case 14:
                    Check(window.Visibility == Visibility.Hidden, "Closing explicit access restores automatic hidden state");
                    Open();
                    typeof(MainWindow).GetField("_launcherPointerEntered", flags)!.SetValue(window, true);
                    Call("TrackLauncherPointerAt", new Point(-100, -100));
                    Next(); break;
                case 15:
                    Call("TrackLauncherPointerAt", new Point(-100, -100));
                    if (clock.Elapsed.TotalMilliseconds < AgyPet.Controls.PodVisualSpec.LauncherDismissDelayMs + 200) return;
                    Check(!window.IsModuleDrawerOpen && window.Visibility == Visibility.Hidden,
                        "Leaving the drawer dismisses after the grace period and restores automatic visibility");
                    timer.Stop(); window.Close(); phase++; break;
            }
        };
        timer.Start();
        app.Run(window);
        Check(phase == 16, $"Launcher UI sequence completed (stopped at {phase})");
        Console.WriteLine("Module drawer UI: corner geometry, hit testing, hidden access, hover, Settings changes, approval protection and automatic visibility passed.");
    }
}
