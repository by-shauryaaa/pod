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
        var geometryProbe = new PodLauncherView();
        var four = Enumerable.Range(0, 4).Select(_ => (IPodCardModule)new ProbeCardModule()).ToArray();
        geometryProbe.ShowCatalogue(four, 500);
        geometryProbe.Measure(new Size(500, 500));
        Check(geometryProbe.Width == 175 && geometryProbe.DesiredSize.Height == 46, "Four minis use the shared 175 × 46 shell");
        geometryProbe.ShowCatalogue(four, 100);
        geometryProbe.Measure(new Size(100, 500));
        geometryProbe.Arrange(new Rect(0, 0, 100, 46));
        geometryProbe.UpdateLayout();
        var catalogueScroll = (ScrollViewer)typeof(PodLauncherView).GetField("_scroll", BindingFlags.Instance | BindingFlags.NonPublic)!.GetValue(geometryProbe)!;
        Check(catalogueScroll.ScrollableWidth > 0, "Overflow catalogue has a reachable scroll extent");
        var settings = SettingsService.Instance;
        settings.EnableAntigravity = true;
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
                    Check(Math.Abs(drawer.ActualWidth - 89) < 1 && Math.Abs(drawer.ActualHeight - 46) < 1,
                        $"Two enabled modules form a 40 + 3 + 40 + 6 strip (actual {drawer.ActualWidth} × {drawer.ActualHeight})");
                    Check(calendar.Visibility == Visibility.Collapsed && ag.Width == 40 && shell.Width == 46,
                        "Drawer leaves notification cards unchanged");
                    Check(Canvas.GetTop(drawer) >= ag.Height + 3, "Drawer is below notification cards");
                    Check(Hit(drawer.TranslatePoint(new Point(20, 20), window)), "Drawer is included in native hit testing");
                    Check(!Hit(drawer.TranslatePoint(new Point(-10, 20), window)), "Transparent area stays click-through");
                    before = calendar.Module.Presentation;
                    window.SelectDrawerModule("calendar"); Next(); break;
                case 3:
                    Check(window.SelectedDrawerModuleId == "calendar" && !drawer.IsExpanded, "Mini selection opens normal access first");
                    Check(calendar.Module.Presentation == before && calendar.Visibility == Visibility.Collapsed,
                        "Manual calendar access keeps its notification hidden");
                    Check(drawer.AccessView != null && drawer.ActualWidth == 156, "Calendar access uses Medium geometry");
                    Save("launcher-calendar-normal");
                    typeof(MainWindow).GetField("_launcherAccessHovered", flags)!.SetValue(window, true);
                    Field<DispatcherTimer>("_launcherHoverTimer").Start(); Next(); break;
                case 4:
                    Check(drawer.IsExpanded && drawer.ActualHeight > 70, "Hover reveals calendar setup controls");
                    Check(calendar.Module.Presentation == before, "Hover on access UI does not change notification state");
                    Save("launcher-calendar-controls");
                    settings.CalendarEnabled = false; Next(); break;
                case 5:
                    Check(window.SelectedDrawerModuleId == null && drawer.Width == 46, "Settings disable removes a selected module");
                    before = ag.Module.Presentation;
                    window.SelectDrawerModule("antigravity"); Next(); break;
                case 6:
                    Check(ag.Module.Presentation == before && !PetStateManager.Instance.IsExpanded,
                        "Antigravity access does not mutate state or expansion");
                    PetStateManager.Instance.ShowApprovalDemo(); Next(); break;
                case 7:
                    Check(!window.IsModuleDrawerOpen && ag.Applied.HoldsPointerCriticalUi, "Incoming approval dismisses browsing immediately");
                    agX = Canvas.GetLeft(ag) + window.Left;
                    Open(); window.SelectDrawerModule("antigravity"); Next(); break;
                case 8:
                    Check(Math.Abs(Canvas.GetLeft(ag) + window.Left - agX) < .01, "Manual access does not move approval targets");
                    Check(Canvas.GetTop(drawer) >= ag.Height + 3, "Drawer cannot cover approval controls");
                    Save("launcher-protected-approval");
                    window.CloseModuleDrawer();
                    PetStateManager.Instance.ResetToReady();
                    settings.EnableAntigravity = false; Next(); break;
                case 9:
                    Check(window.Visibility == Visibility.Hidden, "Existing all-hidden behaviour is preserved");
                    settings.CalendarEnabled = true;
                    Open(); window.SelectDrawerModule("calendar"); Next(); break;
                case 10:
                    Check(window.Visibility == Visibility.Visible && shell.Visibility == Visibility.Collapsed,
                        "Explicit menu access opens drawer without a fallback notification card");
                    window.CloseModuleDrawer(); Next(); break;
                case 11:
                    Check(window.Visibility == Visibility.Hidden, "Closing explicit access restores automatic hidden state");
                    Open();
                    typeof(MainWindow).GetField("_launcherPointerEntered", flags)!.SetValue(window, true);
                    Call("TrackLauncherPointerAt", new Point(-100, -100), false);
                    Next(); break;
                case 12:
                    Call("TrackLauncherPointerAt", new Point(-100, -100), false);
                    Check(!window.IsModuleDrawerOpen && window.Visibility == Visibility.Hidden,
                        "Leaving the drawer dismisses after the grace period and restores automatic visibility");
                    timer.Stop(); window.Close(); phase++; break;
            }
        };
        timer.Start();
        app.Run(window);
        Check(phase == 13, $"Launcher UI sequence completed (stopped at {phase})");
        Console.WriteLine("Module drawer UI: corner geometry, hit testing, hidden access, hover, Settings changes, approval protection and automatic visibility passed.");
    }
}
