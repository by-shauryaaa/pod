using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using System.Threading.Tasks;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Media;
using System.Windows.Media.Imaging;
using System.Windows.Threading;
using AgyPet.Config;
using AgyPet.Controls;
using AgyPet.Models;
using AgyPet.Modules;
using AgyPet.Modules.CaptivePortal;
using AgyPet.Modules.SystemMod;
using AgyPet.Modules.Downloads;
using AgyPet.Modules.Music;
using AgyPet.Modules.Pomodoro;
using AgyPet.Modules.Screenshots;
using AgyPet.Modules.Scrobbler;
using AgyPet.State;

static partial class Program
{
    // Every mod's circle opened, as its own card and as its home state, saved to obj/drawer-states.png.
    static void RunUiDrawerTest()
    {
        CreateTestApp();
        var dispatcher = Dispatcher.CurrentDispatcher;
        System.Threading.SynchronizationContext.SetSynchronizationContext(new DispatcherSynchronizationContext(dispatcher));
        var settings = SettingsService.Instance;
        settings.CurrentConfig.AnimationMode = AnimationMode.Off;
        settings.EnableAntigravity = settings.DownloadsEnabled = settings.ScreenshotsEnabled = settings.MusicEnabled = settings.SystemModEnabled = true;
        settings.UpdateMusic(m => { m.UseArtColours = true; m.ShowTransition = false; m.IgnoredApps = new(); m.LastAppId = null; });
        settings.UpdatePomodoro(p => { p.Enabled = true; p.FocusMinutes = 25; p.BreakMinutes = 5; p.Repeat = 3; });
        void Pump(int ms = 60)
        {
            var frame = new DispatcherFrame();
            var timer = new DispatcherTimer { Interval = TimeSpan.FromMilliseconds(ms) };
            timer.Tick += (_, _) => { timer.Stop(); frame.Continue = false; };
            timer.Start();
            Dispatcher.PushFrame(frame);
        }

        var sheet = new WrapPanel { Width = 1160, Background = new SolidColorBrush(Color.FromRgb(0xC3, 0xC3, 0xC3)) };
        var window = new Window { Content = new ScrollViewer { Content = sheet }, Width = 1200, Height = 900, Left = -5000, Top = 0, ShowInTaskbar = false, ShowActivated = false };
        window.Show();
        var circles = new Dictionary<string, DrawerCircle>();
        DrawerCircle Open(string name, IPodCardModule module)
        {
            var circle = new DrawerCircle(module);
            var host = new Grid { Margin = new Thickness(12, 0, 12, 24), VerticalAlignment = VerticalAlignment.Top, Width = 206 };
            host.Children.Add(new TextBlock { Text = name, FontSize = 11, Margin = new Thickness(0, 0, 0, 6), VerticalAlignment = VerticalAlignment.Top });
            var shell = new Border { Background = Brushes.Black, CornerRadius = PodVisualSpec.ShellCorners, Height = 46, VerticalAlignment = VerticalAlignment.Top,
                HorizontalAlignment = HorizontalAlignment.Left, Margin = new Thickness(0, 20, 0, 0) };
            circle.HorizontalAlignment = HorizontalAlignment.Left;
            circle.VerticalAlignment = VerticalAlignment.Top;
            circle.Margin = new Thickness(3, 23, 3, 0);
            host.Children.Add(shell);
            host.Children.Add(circle);
            sheet.Children.Add(host);
            window.UpdateLayout();
            circle.Open(true); circle.Tick(default); window.UpdateLayout();
            Pump();
            circle.Refresh(); circle.Tick(default);
            shell.Width = circle.Width + 6;
            window.UpdateLayout();
            circles[name] = circle;
            // Nothing inside a home state may stick out of it.
            foreach (var part in circle.OpenView is { } view ? Descendants<Button>(view).Where(b => b.IsVisible).ToArray() : Array.Empty<Button>())
            {
                var box = part.TransformToAncestor(circle).TransformBounds(new Rect(part.RenderSize));
                Check(box.Left >= -0.5 && box.Right <= circle.Width + 0.5 && box.Bottom <= circle.Height + 0.5, $"{name}: a button is outside the card ({box} in {circle.Width} × {circle.Height})");
            }
            return circle;
        }
        void IsCard<T>(string name, double width, Func<double, bool>? height = null) => Check(circles[name] is { ShowsCard: true } c && c.OpenView is T
            && c.Width == width && (height == null || height(c.Height)), $"{name}: the mod's own card at its own size ({circles[name].Width} × {circles[name].Height})");
        void IsHome(string name, params string[] texts)
        {
            var circle = circles[name];
            var shown = Descendants<TextBlock>(circle).Select(t => new System.Windows.Documents.TextRange(t.ContentStart, t.ContentEnd).Text).ToArray();
            Check(!circle.ShowsCard && circle.Width == 200 && circle.Height > 80, $"{name}: a 200-wide home state ({circle.Width} × {circle.Height})");
            foreach (string text in texts) Check(shown.Any(t => t.Contains(text)), $"{name}: shows '{text}' (has {string.Join(" / ", shown)})");
        }

        // Music
        var heart = MusicTests.Png(300, 300, Color.FromRgb(120, 200, 230), Color.FromRgb(240, 90, 150));
        var fake = new FakeMediaSource { CurrentSessionId = "s1" };
        TimeSpan now = TimeSpan.FromSeconds(100);
        var opened = new List<string>();
        using var unconnected = new ScrobblerTests.Rig(connected: false);
        var scrobbler = unconnected.Module;
        MusicModule Music() => new(new MusicServices { UseSystemEvents = false, Clock = () => now, CreateSource = _ => Task.FromResult<IMediaSource?>(fake), Activate = (app, _) => opened.Add(app),
            ResolveAudioApp = (_, _) => (_, _) => true, ReadAudio = _ => new AgyPet.Native.AppAudio(new(64, false), "Headphones"), ResolveAppName = MusicModule.AppName, LaunchApp = app => { opened.Add(app); return true; }, SwitchOutput = _ => false, Scrobbler = () => scrobbler });
        MediaSessionSnapshot Song(MediaPlaybackState state) => new("s1", "Spotify.exe", MediaTrack.Create("Motorcycle Boy", "Fontaines D.C.", "Romance"), state, MediaKind.Music, 1.0,
            new AgyPet.Modules.Music.MediaTimeline(TimeSpan.Zero, TimeSpan.FromSeconds(220), TimeSpan.FromSeconds(72), DateTimeOffset.Now), new MediaControls(true, true, true, true), MusicTests.Thumbnail(heart));
        var music = Music();
        fake.Sessions = new[] { Song(MediaPlaybackState.Playing) };
        music.Start(); Pump(300);
        var playing = Open("Music, playing", music);
        IsCard<MusicCardView>("Music, playing", 200, h => h is > 300 and < 420);
        Check(((MusicCardView)playing.OpenView!).Volume.PercentText == "64%", "the drawer's Music card reads the volume, like the hovered one");
        Check(music.Presentation.Visibility == CardVisibility.Normal, "without opening the automatic card");

        fake = new FakeMediaSource { CurrentSessionId = "s1", Sessions = new[] { Song(MediaPlaybackState.Paused) } };
        music = Music(); music.Start(); Pump(300);
        now += TimeSpan.FromMinutes(10); music.Evaluate();
        Check(music.Presentation.Visibility == CardVisibility.Hidden, "long paused: no automatic card");
        var paused = Open("Music, last song", music);
        IsHome("Music, last song", "Spotify", "Motorcycle Boy", "Fontaines D.C.");
        void Press(DrawerCircle circle, string name) => Descendants<Button>(circle).First(b => System.Windows.Automation.AutomationProperties.GetName(b) == name)
            .RaiseEvent(new RoutedEventArgs(System.Windows.Controls.Primitives.ButtonBase.ClickEvent));
        Press(paused, "Play"); Press(paused, "Next");
        Check(fake.Commands.SequenceEqual(new[] { "toggle s1", "next s1" }), "the home state's buttons control the last song: " + string.Join(", ", fake.Commands));
        fake.Sessions = Array.Empty<MediaSessionSnapshot>();
        var silent = Music(); silent.Start(); Pump(100);
        settings.UpdateMusic(m => m.LastAppId = "Spotify.exe");
        var first = Open("Music, first day", silent);
        IsHome("Music, first day", "Play it", "Open Spotify", "Connect Last.fm");
        Press(first, "Open Spotify");
        Check(opened.Contains("Spotify.exe"), "Open Spotify opens Spotify");

        // Antigravity
        var antigravity = (IPodCardModule)ModuleRegistry.Get(AntigravityModule.ModuleId)!;
        var state = PetStateManager.Instance;
        state.ResetToReady();
        Open("Antigravity, first day", antigravity);
        IsHome("Antigravity, first day", "No tasks yet", "Open Antigravity");
        var task = new ConversationModel { Id = "c1", Project = "landing-page", ChatName = "Fix the login bug", LastTaskFinishedTime = DateTime.UtcNow.AddHours(-2.5) };
        state.Conversations.Add(task);
        Open("Antigravity, last task", antigravity);
        IsHome("Antigravity, last task", "landing-page", "Fix the login bug", "Finished 2 hours ago", "Open project");
        state.Conversations.Remove(task);

        // Pomodoro
        var pomodoro = new PomodoroModule();
        Open("Pomodoro, ready", pomodoro);
        IsCard<PomodoroCardView>("Pomodoro, ready", 100, h => h == 122);
        pomodoro.ShowDemo(PomodoroDemoKind.FocusRunning);
        Open("Pomodoro, running", pomodoro);
        IsCard<PomodoroCardView>("Pomodoro, running", 100, h => h == 109);

        // Downloads and Screenshots, from made-up folders
        string folder = Path.Combine(Path.GetTempPath(), "pod-drawer-files");
        var utc = DateTime.UtcNow;
        DownloadsModule Downloads(params (string Name, long Bytes, double Hours)[] files)
        {
            var map = files.ToDictionary(f => Path.Combine(folder, f.Name), f => f);
            return new DownloadsModule(new DownloadsServices { ResolveFolder = () => folder, FolderExists = _ => true, FileExists = map.ContainsKey, Enumerate = _ => map.Keys,
                Length = p => map[p].Bytes, CreatedUtc = p => utc.AddHours(-map[p].Hours), UtcNow = () => utc, OpenFolder = opened.Add, Reveal = _ => { },
                ShowToast = (_, _, _, _, _) => { }, RemoveToast = _ => { }, UseWatcher = false, UseSystemEvents = false, UseToastRouting = false });
        }
        int captures = 0;
        ScreenshotsModule Screenshots(int count)
        {
            var paths = Enumerable.Range(0, count).Select(i => Path.Combine(folder, $"shot{i}.png")).ToArray();
            return new ScreenshotsModule(new ScreenshotsServices { ResolveFolder = () => folder, FolderExists = _ => true, FileExists = paths.Contains, Enumerate = _ => paths,
                CreatedUtc = p => utc.AddMinutes(-2 - Array.IndexOf(paths, p)), Length = _ => 100, Decode = p => new ScreenshotImage(ScreenshotsModule.DemoImage(Array.IndexOf(paths, p)), 1920, 1080),
                LaunchScreenClip = () => captures++, HideAod = () => { }, OpenFolder = _ => { }, UseWatcher = false, UseSystemEvents = false });
        }
        AgyPet.Modules.Files.FilesModule Files(DownloadsModule downloads, int screenshots) => new(downloads, Screenshots(screenshots));
        FilesDrawerView Drawer(string name) => (FilesDrawerView)circles[name].OpenView!;
        void ToScreenshots(string name) { var c = circles[name]; ((AgyPet.Modules.Files.FilesModule)c.Module).ShowInDrawer(AgyPet.Modules.Files.FilesSide.Screenshots); c.Refresh(); window.UpdateLayout(); Pump(150); c.Refresh(); c.Tick(default); }
        (settings.DownloadsEnabled, settings.ScreenshotsEnabled) = (true, true);
        var threeFiles = Downloads(("installer.exe", 78_600_000, .2), ("image.jpeg", 3_400_000, 1), ("document.pdf", 12_600_000, 25));
        var files = Open("Files, downloads", Files(threeFiles, 3));
        IsCard<FilesDrawerView>("Files, downloads", 200, h => h is > 100 and < 200);
        Check(Drawer("Files, downloads").Rows.Select(r => (r.FileName, r.Type, r.Value)).SequenceEqual(new[] { ("installer", "exe", "12 min"), ("image", "jpeg", "1 h"), ("document", "pdf", "1 d") }) is var rowsRight && rowsRight,
            "the three newest: " + string.Join(", ", Drawer("Files, downloads").Rows.Select(r => $"{r.FileName}.{r.Type} {r.Value}")));
        Press(files, "Open folder");
        Check(opened.Contains(folder), "Open folder opens it");
        Open("Files, screenshots", Files(threeFiles, 3)); ToScreenshots("Files, screenshots");
        Check(Drawer("Files, screenshots") is { Pictures.Count: 3, Rows.Count: 0 } && circles["Files, screenshots"].Height is > 100 and < 200, $"three pictures ({circles["Files, screenshots"].Height} high)");
        Press(circles["Files, screenshots"], "Capture");
        Check(captures == 1, "Capture starts a capture");
        Open("Files, first day", Files(Downloads(), 0));
        Check(Drawer("Files, first day").Note.StartsWith("Your next download") && Drawer("Files, first day").Buttons.Single().Label == "Open folder", "nothing yet");
        Open("Files, no screenshots", Files(Downloads(), 0)); ToScreenshots("Files, no screenshots");
        Check(Drawer("Files, no screenshots").Note.StartsWith("Your next screenshot"), "no screenshots yet");
        settings.DownloadsEnabled = false;
        Open("Files, screenshots only", Files(threeFiles, 3)); Pump(150);
        Check(Drawer("Files, screenshots only") is { Pictures.Count: 3 } only && !only.Switch.IsVisible, "with Downloads off there's nothing to switch");
        settings.DownloadsEnabled = true;

        // Wi-Fi
        SystemModule Wifi(Windows.Networking.Connectivity.NetworkConnectivityLevel level) => new(new SystemServices { UseSystemEvents = false, IsLocked = () => false, IsGame = () => false }, new CaptivePortalServices { ReadNetwork = () => new NetworkSnapshot(level, "id", "KIET", true),
            Probe = _ => Task.FromResult(PortalProbeResult.Portal(new Uri("http://gateway.kiet.edu/login"))), OpenUri = opened.Add, Disconnect = () => true, UseSystemEvents = false, UseNetworkEvents = false });
        foreach (var (name, level) in new[] { ("Wi-Fi, online", Windows.Networking.Connectivity.NetworkConnectivityLevel.InternetAccess),
            ("Wi-Fi, offline", Windows.Networking.Connectivity.NetworkConnectivityLevel.None), ("Wi-Fi, sign in", Windows.Networking.Connectivity.NetworkConnectivityLevel.ConstrainedInternetAccess) })
        {
            var wifi = Wifi(level);
            wifi.Start(); Pump(500);
            Open(name, wifi);
        }
        IsHome("Wi-Fi, online", "KIET", "Online", "Networks");
        IsHome("Wi-Fi, offline", "Not connected", "Networks");
        IsCard<SystemCardView>("Wi-Fi, sign in", 200, h => h is >= 129 and <= 130);
        Press(circles["Wi-Fi, online"], "Networks");
        Check(opened.Contains("ms-availablenetworks:"), "Networks opens Windows' network list");

        // Scrobbling has no circle of its own: its status is at the bottom of Music's.
        using (var rig = new ScrobblerTests.Rig(connected: true))
        {
            Check(!typeof(IPodModuleAccess).IsAssignableFrom(typeof(ScrobblerModule)), "no circle and no card for the scrobbler");
            scrobbler = rig.Module;
            var connected = Music(); connected.Start(); Pump(100);
            Open("Music, Last.fm on", connected);
            IsHome("Music, Last.fm on", "Play it", "Last.fm is on");
            Press(circles["Music, Last.fm on"], "Last.fm is on");
            Check(rig.Opened?.ToString() == "https://www.last.fm/user/listener", "the status opens the profile");
        }

        state.DemoPresets.ShowWorkingCollapsedDemo();
        Open("Antigravity, working", antigravity);
        IsCard<PillContentView>("Antigravity, working", 200, h => h >= 61);
        Check(!state.IsExpanded, "without expanding the automatic card");

        // Stretched only, and a whole row opening frame by frame.
        PodLauncherView Row(string? stretched, bool open, double width)
        {
            var row = new PodLauncherView { Width = width, Height = open ? 260 : 46, VerticalAlignment = VerticalAlignment.Top };
            var modules = new[] { "Music, last song", "Files, downloads", "Pomodoro, ready", "Wi-Fi, online", "Antigravity, working" }.Select(n => circles[n].Module).ToArray();
            row.ShowModules(modules); row.Refresh();
            Check(row.Stretched == row.Circles[0] && row.RestWidth == row.TargetWidth, "The row stands around its leftmost pill, whatever that mod has to show");
            if (stretched != null) row.Stretch(stretched, open);
            row.Tick();
            var shell = new Border { Background = Brushes.Black, CornerRadius = PodVisualSpec.ShellCorners, Width = row.CurrentWidth, Height = 46,
                HorizontalAlignment = HorizontalAlignment.Left, VerticalAlignment = VerticalAlignment.Top };
            sheet.Children.Add(new Grid { Width = width, Margin = new Thickness(12, 0, 12, 20), Children = { shell, row } });
            return row;
        }
        foreach (string id in new[] { "music", "files", "pomodoro", "system", "antigravity" }) Row(id, false, 440);
        settings.CurrentConfig.AnimationMode = AnimationMode.Reduced;
        window.UpdateLayout();
        foreach (int ms in new[] { 40, 100, 180, 260, 340 })
        {
            var row = Row(null, true, 440);
            window.UpdateLayout();
            typeof(PodLauncherView).GetField("_entryClock", System.Reflection.BindingFlags.Instance | System.Reflection.BindingFlags.NonPublic)!.SetValue(row, new System.Diagnostics.Stopwatch());
            row.Opacity = 1;
            row.Stretch("files", open: true); row.Tick();
            Pump(ms); row.Tick();
            ((Border)((Grid)row.Parent).Children[0]).Width = row.CurrentWidth;
        }
        settings.CurrentConfig.AnimationMode = AnimationMode.Off;

        sheet.Measure(new Size(1160, double.PositiveInfinity));
        int height = (int)Math.Ceiling(sheet.DesiredSize.Height);
        window.Height = height + 60; window.UpdateLayout(); Pump(200);
        var bitmap = new RenderTargetBitmap(1160 * 2, height * 2, 192, 192, PixelFormats.Pbgra32);
        bitmap.Render(sheet);
        var encoder = new PngBitmapEncoder();
        encoder.Frames.Add(BitmapFrame.Create(bitmap));
        using (var file = File.Create("obj/drawer-states.png")) encoder.Save(file);
        state.ResetToReady();
        pomodoro.StopDemo();
        window.Close();
        Console.WriteLine($"Drawer: {circles.Count} states passed; saved to obj/drawer-states.png.");
    }
}
