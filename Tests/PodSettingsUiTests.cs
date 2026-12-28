using AgyPet.Modules;
using AgyPet.Utils;
using AgyPet.State;
using AgyPet.Modules.Music;
using AgyPet.Controls;
using System;

using System.Collections.Generic;

using System.IO;

using System.Linq;

using System.Windows;

using System.Windows.Controls;

using System.Windows.Media;

using System.Windows.Media.Imaging;

using AgyPet.Config;

using AgyPet.Views.PodSettings;



namespace AgyPet.Tests;



public static class PodSettingsUiTests

{

    private static void Check(bool condition, string message)

    {

        if (!condition) throw new Exception(message);

    }



    private static readonly string[] AllPages =

    {

        "overview", "aod", "pod", "edgelight", "festive", "calendar", "music", "pomodoro",

        "screenshots", "downloads", "dictation", "system", "weather",

        "antigravity", "privacy", "about"

    };



    public static void Run()

    {

        string? tempConfig = Path.Combine(Path.GetTempPath(), $"agpod-ui-settings2-{Guid.NewGuid():N}.json");

        PetConfig.PathOverride = tempConfig;
        UpdateCheck.Fetch = _ => System.Threading.Tasks.Task.FromResult("{\"version\": \"1.0.0\"}");



        var app = System.Windows.Application.Current;

        if (app == null)

        {

            throw new Exception("Application.Current must not be null when running UI tests.");

        }



        try

        {

            Directory.CreateDirectory("obj");



            // Seed config. Developer mode unlocks Calendar ("Coming soon" otherwise).

            SettingsService.Instance.DeveloperMode = true;

            SettingsService.Instance.UpdateCalendar(c =>

            {

                c.Enabled = true;

                c.Accounts = new() { new CalendarAccountConfig { Id = "acc", Label = "you@example.com" } };

                c.Calendars = new()

                {

                    new CalendarSelection { AccountId = "acc", CalendarId = "you@example.com", Name = "Personal", ColorHex = "#D084E7", Enabled = true, IsPrimary = true, Order = 0 },

                    new CalendarSelection { AccountId = "acc", CalendarId = "classes", Name = "Classes", ColorHex = "#6CECFA", Enabled = true, Order = 1 },

                    new CalendarSelection { AccountId = "acc", CalendarId = "boss", Name = "Manager", ColorHex = "#3F51B5", Enabled = false, FreeBusyOnly = true, Order = 2 }

                };

            });

            SettingsService.Instance.PomodoroEnabled = true;

            SettingsService.Instance.MusicEnabled = true;

            SettingsService.Instance.UpdateAod(a =>

            {

                a.Enabled = true;

                a.Minis["datetime.clock"] = true;

                a.Minis["music.resume"] = true;

            });



            var generatedPngs = new List<string>();



            // 1. Open at 1000 × 700 for all 13 pages × 2 themes

            var window = new PodSettingsWindow();

            window.Width = 1000;

            window.Height = 700;

            Application.Current.ShutdownMode = ShutdownMode.OnExplicitShutdown;
            window.Show();



            foreach (var theme in new[] { "Dark", "Light" })

            {

                SettingsService.Instance.Theme = theme;

                window.ApplyTheme();

                window.UpdateLayout();



                foreach (var page in AllPages)

                {

                    window.NavigateTo(page);

                    window.UpdateLayout();



                    var mainPane = (Border)window.FindName("MainPane");

                    double maxPaneWidth = mainPane.ActualWidth;



                    // Assert no horizontal overflow

                    if (window.CurrentPage != null)

                    {

                        AssertNoHorizontalOverflow(window.CurrentPage, maxPaneWidth);



                        AssertSelectedRowReadable(window, page, theme);
                        string pagePng = $"obj/settings2-{page}-{theme.ToLowerInvariant()}.png";

                        RenderElement(window.CurrentPage, pagePng, (Brush)window.Resources["Ps.Main"]);

                        generatedPngs.Add(pagePng);
                        // All of it, not just the part that fits.
                        if (page == "system" && window.CurrentPage.Content is FrameworkElement whole)
                            RenderElement(whole, $"obj/settings2-system-whole-{theme.ToLowerInvariant()}.png", (Brush)window.Resources["Ps.Main"]);

                    }



                    string winPng = $"obj/settings2-window-{page}-{theme.ToLowerInvariant()}.png";

                    RenderElement(window, winPng, (Brush)window.Resources["Ps.Frame"]);

                    generatedPngs.Add(winPng);

                }

            }



            // 2. Repeat for overview, aod and music at 880 × 600

            window.Width = 880;

            window.Height = 600;

            window.UpdateLayout();



            foreach (var page in new[] { "overview", "aod", "music" })

            {

                window.NavigateTo(page);

                window.UpdateLayout();



                var mainPane = (Border)window.FindName("MainPane");

                if (window.CurrentPage != null)

                {

                    AssertNoHorizontalOverflow(window.CurrentPage, mainPane.ActualWidth);

                }

            }



            // 6. Theme switch: with window open, change Theme from Dark to Light; Ps.Main in window resources changes to #F7F7F8

            SettingsService.Instance.Theme = "Dark";

            window.ApplyTheme();

            window.UpdateLayout();



            SettingsService.Instance.Theme = "Light";

            window.ApplyTheme();

            window.UpdateLayout();

            var mainBrush = window.Resources["Ps.Main"] as SolidColorBrush;

            Check(mainBrush != null && mainBrush.Color == Color.FromRgb(0xF7, 0xF7, 0xF8),

                "Ps.Main changes to #F7F7F8 when Light theme is applied");



            // 3. Wiring checks

            // Overview Music tile switch -> Music.Enabled

            window.NavigateTo("overview");

            window.UpdateLayout();

            var musicSwitch = FindVisualChildren<CheckBox>(window.CurrentPage)

                .FirstOrDefault(cb => System.Windows.Automation.AutomationProperties.GetName(cb) == "Enable Music" || System.Windows.Automation.AutomationProperties.GetName(cb) == "Music");

            Check(musicSwitch != null, "Music switch on overview page found");

            bool initialMusic = SettingsService.Instance.MusicEnabled;

            musicSwitch!.IsChecked = !initialMusic;

            musicSwitch!.RaiseEvent(new RoutedEventArgs(System.Windows.Controls.Primitives.ButtonBase.ClickEvent));

            var reloaded = PetConfig.Load();

            Check(reloaded.Music.Enabled == !initialMusic, "Overview Music tile switch writes Music.Enabled");



            // Pod & tray leave delay "2 s" -> 2000

            window.NavigateTo("pod");

            window.UpdateLayout();

            var leaveDelay2s = FindVisualChildren<RadioButton>(window.CurrentPage)

                .FirstOrDefault(rb => (rb.Content as string) == "2 s");

            Check(leaveDelay2s != null, "Leave delay '2 s' radio button found");

            leaveDelay2s!.IsChecked = true;

            leaveDelay2s!.RaiseEvent(new RoutedEventArgs(System.Windows.Controls.Primitives.ButtonBase.ClickEvent));

            reloaded = PetConfig.Load();

            Check(reloaded.PodLeaveDelayMs == 2000, "Pod & tray leave delay '2 s' writes 2000 to config");



            // Pod & tray tray click "Open the app drawer" with trigger TrayIcon -> TrayClickAction == Drawer and Aod.Trigger == TopCentre

            SettingsService.Instance.UpdateAod(a => a.Trigger = AodTrigger.TrayIcon);

            window.NavigateTo("pod");

            window.UpdateLayout();

            var drawerRb = FindVisualChildren<RadioButton>(window.CurrentPage)

                .FirstOrDefault(rb => (rb.Content as string) == "Open the app drawer");

            Check(drawerRb != null, "'Open the app drawer' radio button found");

            drawerRb!.IsChecked = true;

            drawerRb!.RaiseEvent(new RoutedEventArgs(System.Windows.Controls.Primitives.ButtonBase.ClickEvent));

            reloaded = PetConfig.Load();

            Check(reloaded.TrayClickAction == TrayClickAction.Drawer, "TrayClickAction is Drawer");

            Check(reloaded.Aod.Trigger == AodTrigger.TopCentre, "Aod.Trigger conflict rule changed trigger to TopCentre");



            // AOD Alt+Down on the first mini -> Aod.Order starts with the second mini's id

            window.NavigateTo("aod");

            window.UpdateLayout();

            var activeMinis = AgyPet.Modules.Minis.MiniRegistry.Ordered(SettingsService.Instance.Aod, AgyPet.Modules.Minis.MiniRegistry.Providers).ToList();

            Check(activeMinis.Count >= 2, "At least two active minis available for testing");

            string firstId = activeMinis[0].MiniId;

            string secondId = activeMinis[1].MiniId;



            var firstHandle = FindVisualChildren<Border>(window.CurrentPage)

                .FirstOrDefault(b => System.Windows.Automation.AutomationProperties.GetName(b) == $"Move {activeMinis[0].MiniName}");

            Check(firstHandle != null, "First mini drag handle found");



            AgyPet.Views.PodSettings.Pages.AodPage.TestAltModifier = true;

            try

            {

                firstHandle!.RaiseEvent(new System.Windows.Input.KeyEventArgs(

                    System.Windows.Input.Keyboard.PrimaryDevice,

                    PresentationSource.FromVisual(firstHandle)!,

                    0,

                    System.Windows.Input.Key.Down)

                {

                    RoutedEvent = UIElement.PreviewKeyDownEvent

                });

            }

            finally

            {

                AgyPet.Views.PodSettings.Pages.AodPage.TestAltModifier = false;

            }



            reloaded = PetConfig.Load();

            Check(reloaded.Aod.Order != null && reloaded.Aod.Order.Count > 0 && reloaded.Aod.Order[0] == secondId,

                $"AOD Alt+Down moved first mini; Order now starts with second mini id ({secondId})");



            // 4. Report a problem opens the issue tracker; Weather still has Soon tags.
            window.NavigateTo("about");
            window.UpdateLayout();
            Check(FindVisualChildren<Button>(window.CurrentPage).Any(b => System.Windows.Automation.AutomationProperties.GetName(b).StartsWith("Report a problem") && b.IsEnabled),
                "Report a problem is enabled");
            foreach (var page in new[] { "weather" })

            {

                window.NavigateTo(page);

                window.UpdateLayout();



                var soonTags = FindVisualChildren<TextBlock>(window.CurrentPage)

                    .Where(tb => tb.Text == "Soon")

                    .ToList();

                Check(soonTags.Count > 0, $"Page {page} has Soon tags");



                byte[] bytesBefore = File.ReadAllBytes(tempConfig);

                foreach (var tag in soonTags)

                {

                    // A Soon row is disabled; a Soon mod header only greys its switch.
                    DependencyObject? cur = tag;
                    bool disabled = false, header = false;
                    while (cur != null && cur != window.CurrentPage)
                    {
                        if (cur is UIElement el && !el.IsEnabled) disabled = true;
                        if (cur is Border b && b.CornerRadius == new CornerRadius(18, 18, 0, 0)) header = true;
                        cur = VisualTreeHelper.GetParent(cur);
                    }
                    Check(disabled || header, $"Soon row in {page} is disabled");

                }

                byte[] bytesAfter = File.ReadAllBytes(tempConfig);

                Check(bytesBefore.SequenceEqual(bytesAfter), "Soon controls did not write to config");

            }



            // 4b. Without Developer mode Calendar is "Coming soon"; turning it on swaps in the full page.

            SettingsService.Instance.DeveloperMode = false;

            window.NavigateTo("calendar");

            window.UpdateLayout();

            Check(window.CurrentPage is AgyPet.Views.PodSettings.Pages.CalendarSoonPage, "Calendar shows its Soon page without Developer mode");

            Check(FindVisualChildren<TextBlock>(window.CurrentPage).Any(tb => tb.Text == "Soon"), "Calendar page carries a Soon tag");

            RenderElement(window, "obj/settings2-window-calendar-soon.png", (Brush)window.Resources["Ps.Frame"]);

            Check(!SettingsService.Instance.CalendarActive && SettingsService.Instance.CalendarEnabled, "stored Calendar switch is kept while Calendar is unavailable");

            Check(!AgyPet.Views.PodSettings.SettingsSearchIndex.Available.Any(e => e.PageId == "calendar"), "search offers no Calendar page entries");

            window.NavigateTo("overview");

            window.UpdateLayout();

            Check(FindVisualChildren<Button>(window.CurrentPage).Any(b => !b.IsEnabled && FindVisualChildren<TextBlock>(b).Any(tb => tb.Text == "Calendar")),

                "Overview Calendar tile is greyed");

            RenderElement(window, "obj/settings2-window-overview-soon.png", (Brush)window.Resources["Ps.Frame"]);

            window.NavigateTo("calendar");

            SettingsService.Instance.DeveloperMode = true;

            window.Dispatcher.Invoke(() => { }, System.Windows.Threading.DispatcherPriority.Background);

            Check(window.CurrentPage is AgyPet.Views.PodSettings.Pages.CalendarPage, "Developer mode swaps in the full Calendar page");

            // 4c. Every switch on every page saves its setting.
            SweepSwitches(window, tempConfig);

            // 5. Live update: setting MusicEnabled updates UI

            SettingsService.Instance.MusicEnabled = false;

            window.UpdateLayout();



            window.Close();



            // 8. Memory: open and close the window 5 times; after full GC, no instances remain

            Application.Current.MainWindow = null; // WPF took the first window for the main one; in the app that is the pod.
            TestMemoryLeak();

            // 7. Menus test
            TestAssistiveToggles();
            TestMenus(generatedPngs);



            Console.WriteLine("--ui-settings2 passed.");

            Console.WriteLine("Generated PNGs:");

            foreach (var p in generatedPngs)

            {

                Console.WriteLine($"  {p}");

            }

        }

        finally

        {

            PetConfig.PathOverride = null;

            if (tempConfig != null && File.Exists(tempConfig)) File.Delete(tempConfig);

        }

    }



    // Flipping each switch changes the config file; flipping it back restores the value. Catches switches
    // that look right but aren't wired (as every one was when they all started off).
    private static void SweepSwitches(PodSettingsWindow window, string tempConfig)
    {
        var skip = new HashSet<string> { "Launch at startup", "Cycle all states" }; // registry; a preview control
        int swept = 0;
        foreach (var page in new[] { "overview", "aod", "pod", "edgelight", "festive", "music", "pomodoro", "screenshots", "downloads", "dictation", "system", "antigravity", "privacy", "about" })
        {
            window.NavigateTo(page);
            window.UpdateLayout();
            var names = FindVisualChildren<CheckBox>(window.CurrentPage)
                .Where(cb => cb.IsEnabled && cb.IsVisible)
                .Select(cb => System.Windows.Automation.AutomationProperties.GetName(cb))
                .Where(n => !string.IsNullOrEmpty(n) && !skip.Contains(n))
                .Distinct().ToList();
            Check(names.Count > 0, $"{page} has switches");
            foreach (string name in names)
            {
                var cb = Find(name);
                if (cb == null) continue; // the page rebuilt without it (Developer mode adds and removes rows)
                bool before = cb.IsChecked == true;
                byte[] bytes = File.ReadAllBytes(tempConfig);
                Flip(cb, !before);
                Check(!bytes.SequenceEqual(File.ReadAllBytes(tempConfig)), $"{page}: '{name}' saves its setting");
                swept++;
                if (Find(name) is { } again) Flip(again, before);
            }
        }
        Check(swept >= 40, $"swept at least 40 switches (got {swept})");

        CheckBox? Find(string name)
        {
            window.Dispatcher.Invoke(() => { }, System.Windows.Threading.DispatcherPriority.Background);
            window.UpdateLayout();
            return FindVisualChildren<CheckBox>(window.CurrentPage)
                .FirstOrDefault(c => System.Windows.Automation.AutomationProperties.GetName(c) == name && c.IsEnabled && c.IsVisible);
        }

        static void Flip(CheckBox cb, bool on)
        {
            cb.IsChecked = on;
            cb.RaiseEvent(new RoutedEventArgs(System.Windows.Controls.Primitives.ButtonBase.ClickEvent));
        }
    }

    private static void AssertNoHorizontalOverflow(DependencyObject root, double maxWidth)

    {

        if (maxWidth <= 0) return;

        if (root is FrameworkElement fe && fe.ActualWidth > maxWidth + 1.0)

        {

            // Ignore ScrollViewer/Border/Panel containers that size to parent

            if (fe is not ScrollViewer && fe is not Border && fe is not Grid && fe is not StackPanel)

            {

                throw new Exception($"Element {fe.GetType().Name} with ActualWidth {fe.ActualWidth} exceeds max pane width {maxWidth}.");

            }

        }



        int count = VisualTreeHelper.GetChildrenCount(root);

        for (int i = 0; i < count; i++)

        {

            AssertNoHorizontalOverflow(VisualTreeHelper.GetChild(root, i), maxWidth);

        }

    }



    private static void RenderElement(FrameworkElement element, string filePath, Brush background)

    {

        int w = Math.Max(1, (int)Math.Ceiling(element.ActualWidth));

        int h = Math.Max(1, (int)Math.Ceiling(element.ActualHeight));



        var rtb = new RenderTargetBitmap(w, h, 96, 96, PixelFormats.Pbgra32);

        var dv = new DrawingVisual();

        using (var dc = dv.RenderOpen())

        {

            dc.DrawRectangle(background, null, new Rect(0, 0, w, h));

            dc.DrawRectangle(new VisualBrush(element), null, new Rect(0, 0, w, h));

        }

        rtb.Render(dv);



        var encoder = new PngBitmapEncoder();

        encoder.Frames.Add(BitmapFrame.Create(rtb));

        using var stream = File.Create(filePath);

        encoder.Save(stream);

    }



    [System.Runtime.CompilerServices.MethodImpl(System.Runtime.CompilerServices.MethodImplOptions.NoInlining)]

    private static WeakReference CreateAndCloseWindow()

    {

        var win = new PodSettingsWindow();

        win.Show();

        win.UpdateLayout();

        var weak = new WeakReference(win);

        win.Close();

        return weak;

    }



    private static void TestMemoryLeak()

    {

        var refs = new List<WeakReference>();

        for (int i = 0; i < 5; i++)

        {

            refs.Add(CreateAndCloseWindow());

        }



        for (int i = 0; i < 5; i++)

        {

            // A closed window lets go once what it queued has run.
            Application.Current.Dispatcher.Invoke(() => { }, System.Windows.Threading.DispatcherPriority.SystemIdle);
            GC.Collect();

            GC.WaitForPendingFinalizers();

            GC.Collect();

        }



        int alive = refs.Count(r => r.IsAlive);

        Check(alive == 0, $"Expected 0 living PodSettingsWindow instances, but {alive} remained.");

    }



    private static IEnumerable<T> FindVisualChildren<T>(DependencyObject? depObj) where T : DependencyObject

    {

        if (depObj == null) yield break;

        int count = VisualTreeHelper.GetChildrenCount(depObj);

        for (int i = 0; i < count; i++)

        {

            var child = VisualTreeHelper.GetChild(depObj, i);

            if (child is T t) yield return t;

            foreach (var sub in FindVisualChildren<T>(child)) yield return sub;

        }

    }


    private static double Contrast(Color a, Color b)
    {
        double Lum(Color c)
        {
            double F(byte v) { double x = v / 255.0; return x <= .03928 ? x / 12.92 : Math.Pow((x + .055) / 1.055, 2.4); }
            return .2126 * F(c.R) + .7152 * F(c.G) + .0722 * F(c.B);
        }
        double x = Lum(a), y = Lum(b);
        return (Math.Max(x, y) + .05) / (Math.Min(x, y) + .05);
    }

    // The selected page's own text and icon must show on the selection's background.
    private static void AssertSelectedRowReadable(Window window, string page, string theme)
    {
        var row = FindVisualChildren<RadioButton>(window).Single(r => (r.Tag as string) == page && r.GroupName == "SidebarNav");
        Check(row.IsChecked == true, $"{page} is the selected row");
        var back = ((SolidColorBrush)window.Resources["Ps.NavSelectedBg"]).Color;
        var title = FindVisualChildren<TextBlock>(row).First(t => t.Text.Length > 1);
        Check(Contrast(((SolidColorBrush)title.Foreground).Color, back) >= 4.5, $"{theme}: the {page} title shows when selected");
        // Mods have their icon on a coloured chip; the rest sit straight on the row.
        if (((Grid)row.Content).Children[0] is System.Windows.Shapes.Path icon)
            Check(Contrast(((SolidColorBrush)icon.Fill).Color, back) >= 4.5, $"{theme}: the {page} icon shows when selected");
    }

    // A screen reader or Voice Access flips a switch without a click; the setting has to follow.
    private static void TestAssistiveToggles()
    {
        bool? saved = null;
        var toggle = SettingsUi.Switch(false, on => saved = on, "Test switch");
        var togglePeer = (System.Windows.Automation.Provider.IToggleProvider)System.Windows.Automation.Peers.UIElementAutomationPeer.CreatePeerForElement(toggle);
        togglePeer.Toggle();
        Check(saved == true && toggle.IsChecked == true, "a switch flipped by a screen reader saves");
        togglePeer.Toggle();
        Check(saved == false && toggle.IsChecked == false, "and flips back");

        int picked = 1;
        var segments = SettingsUi.Segmented(new[] { (1, "One"), (2, "Two") }, 1, v => picked = v, "Test choice");
        var second = ((Panel)segments.Child).Children.OfType<RadioButton>().Last();
        ((System.Windows.Automation.Provider.ISelectionItemProvider)System.Windows.Automation.Peers.UIElementAutomationPeer.CreatePeerForElement(second)).Select();
        Check(picked == 2 && second.IsChecked == true, "a choice picked by a screen reader saves");
    }

    // Opens the menu for real, submenus too, and reads the colour every item's text is drawn in.
    private static void AssertMenuReadable(ContextMenu menu, string name)
    {
        void Pump() => menu.Dispatcher.Invoke(() => { }, System.Windows.Threading.DispatcherPriority.ApplicationIdle);
        var back = ((SolidColorBrush)Application.Current.Resources["PodMenu.Bg"]).Color;
        int seen = 0;
        void Look(ItemsControl parent)
        {
            foreach (var item in parent.Items.OfType<MenuItem>().Where(i => i.Header is string && i.IsEnabled && !i.IsHighlighted))
            {
                item.ApplyTemplate(); item.UpdateLayout();
                var text = FindVisualChildren<TextBlock>(item).First(t => t.Name != "GestureText");
                Check(Contrast(((SolidColorBrush)text.Foreground).Color, back) >= 4.5, $"{name}: {item.Header} is readable ({text.Foreground})");
                seen++;
                if (!item.HasItems) continue;
                item.IsSubmenuOpen = true; Pump();
                Check(item.Items.Count == 4, "four ways to pause");
                Look(item);
                item.IsSubmenuOpen = false;
            }
        }
        menu.IsOpen = true; Pump();
        Look(menu);
        menu.IsOpen = false; Pump();
        Check(seen >= 8, $"{name}: looked at every item ({seen})");
    }

    private static void TestMenus(List<string> generatedPngs)
    {
        var quietPod = new AgyPet.MainWindow();
        quietPod.SuppressFullscreenCheck = true;
        var musicModule = ModuleRegistry.Get(MusicModule.ModuleId) as MusicModule;

        foreach (string theme in new[] { "Dark", "Light" })
        {
            SettingsService.Instance.Theme = theme;
            ThemeHelper.ApplyMenuTheme(Application.Current.Resources);

            // 1. Pod menu
            var podMenu = PodMenus.BuildPod(quietPod, musicModule);
            podMenu.Measure(new Size(500, 1000));
            podMenu.Arrange(new Rect(0, 0, podMenu.DesiredSize.Width, podMenu.DesiredSize.Height));
            podMenu.UpdateLayout();

            // Assert no "Hooks" item
            foreach (var item in podMenu.Items)
            {
                if (item is MenuItem mi && (mi.Header as string)?.Contains("Hooks", StringComparison.OrdinalIgnoreCase) == true)
                {
                    throw new Exception("Pod menu must not contain Hooks item");
                }
            }

            // Assert item order and headers match §7.2
            var menuItems = podMenu.Items.OfType<Control>().ToList();
            Check(menuItems.Count == 11, $"Pod menu has 11 items (has {menuItems.Count})");
            Check(menuItems[0] is MenuItem mi0 && (mi0.Header as string) == "MUSIC", "Item 1 is MUSIC header");
            Check(menuItems[1] is MenuItem mi1 && (mi1.Header as string) == "_Music settings", "Item 2 is Music settings");
            Check(menuItems[2] is Separator, "Item 3 is separator");
            Check(menuItems[3] is MenuItem mi3 && (mi3.Header as string) == "_Show always-on display", "Item 4 is Show always-on display");
            Check(menuItems[4] is MenuItem mi4 && (mi4.Header as string) == "_All modules", "Item 5 is All modules");
            Check(menuItems[5] is MenuItem mi5 && (mi5.Header as string) == "_Privacy mode", "Item 6 is Privacy mode");
            Check(menuItems[6] is MenuItem mi6 && (mi6.Header as string) == "_Pause the pod", "Item 7 is Pause the pod");
            Check(menuItems[7] is Separator, "Item 8 is separator");
            Check(menuItems[8] is MenuItem mi8 && (mi8.Header as string) == "_Reset position", "Item 9 is Reset position");
            Check(menuItems[9] is MenuItem mi9 && (mi9.Header as string) == "_Settings", "Item 10 is Settings");
            Check(menuItems[10] is MenuItem mi10 && (mi10.Header as string) == "_Quit pod", "Item 11 is Quit pod");

            // Render pod menu to obj/menu-pod-{theme}.png
            string podMenuPng = $"obj/menu-pod-{theme.ToLowerInvariant()}.png";
            RenderElement(podMenu, podMenuPng, (Brush)Application.Current.Resources["PodMenu.Bg"]);
            generatedPngs.Add(podMenuPng);

            AssertMenuReadable(PodMenus.BuildPod(quietPod, musicModule), $"{theme} pod menu");
            AssertMenuReadable(PodMenus.BuildTray(quietPod, () => { }, () => { }), $"{theme} tray menu");

            // Pause test: while paused, item 7 is "Resume the pod"
            PodPause.PauseIndefinitely();
            var pausedPodMenu = PodMenus.BuildPod(quietPod, musicModule);
            var pausedItems = pausedPodMenu.Items.OfType<Control>().ToList();
            Check(pausedItems[6] is MenuItem resumeItem && (resumeItem.Header as string) == "_Resume the pod", "Item 7 is Resume the pod while paused");
            PodPause.Resume();

            // 2. Tray menu
            var trayMenu = PodMenus.BuildTray(quietPod, () => { }, () => { });
            trayMenu.Measure(new Size(500, 1000));
            trayMenu.Arrange(new Rect(0, 0, trayMenu.DesiredSize.Width, trayMenu.DesiredSize.Height));
            trayMenu.UpdateLayout();

            var trayItems = trayMenu.Items.OfType<Control>().ToList();
            Check(trayItems.Count == 10, $"Tray menu has 10 items (has {trayItems.Count})");
            Check(trayItems[0] is MenuItem, "Item 1 is header block");
            Check(trayItems[1] is MenuItem, "Item 2 is quick actions block");
            Check(trayItems[2] is Separator, "Item 3 is separator");
            Check(trayItems[3] is MenuItem tmi3 && (tmi3.Header as string) == "_All modules", "Item 4 is All modules");
            Check(trayItems[4] is MenuItem tmi4 && (tmi4.Header as string) == "_Privacy mode", "Item 5 is Privacy mode");
            Check(trayItems[5] is MenuItem tmi5 && (tmi5.Header as string) == "_Edge light", "Item 6 is Edge light");
            Check(trayItems[6] is MenuItem tmi6 && (tmi6.Header as string) == "_Pause the pod", "Item 7 is Pause the pod");
            Check(trayItems[7] is Separator, "Item 8 is separator");
            Check(trayItems[8] is MenuItem tmi8 && (tmi8.Header as string) == "_Settings", "Item 9 is Settings");
            Check(trayItems[9] is MenuItem tmi9 && (tmi9.Header as string) == "_Quit pod", "Item 10 is Quit pod");

            string trayMenuPng = $"obj/menu-tray-{theme.ToLowerInvariant()}.png";
            RenderElement(trayMenu, trayMenuPng, (Brush)Application.Current.Resources["PodMenu.Bg"]);
            generatedPngs.Add(trayMenuPng);
        }

        quietPod.Close();
    }

}
