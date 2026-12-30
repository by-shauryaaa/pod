using System;
using System.Collections.Concurrent;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using System.Net;
using System.Net.Http;
using System.Net.Http.Headers;
using System.Security.Cryptography;
using System.Threading;
using System.Threading.Tasks;
using System.Windows;
using System.Windows.Automation;
using System.Windows.Controls;
using System.Windows.Media;
using System.Windows.Media.Imaging;
using System.Windows.Threading;
using AgyPet.Config;
using AgyPet.Controls;
using AgyPet.Modules.Dictation;
using AgyPet.Native;
using AgyPet.Utils;
using AgyPet.Views.PodSettings;

// The way from a fresh install to the first dictation: downloading the model, the settings page, the drawer card and the mini.
static partial class DictationTests
{
    // A website that has the model, with the ways it can go wrong. Nothing here touches the internet.
    sealed class Website(byte[] file) : HttpMessageHandler
    {
        public readonly List<long> AskedFrom = new();
        public Func<int, long?> DropsAt = _ => null; // per request: close the connection at this byte
        public long HangsAt = long.MaxValue;
        public bool Offline, NoResume;
        public HttpStatusCode? Error;
        public byte[]? Page; // something else entirely, like a Wi-Fi sign-in page

        protected override Task<HttpResponseMessage> SendAsync(HttpRequestMessage request, CancellationToken ct)
        {
            if (Offline) throw new HttpRequestException("No such host is known");
            long from = NoResume ? 0 : request.Headers.Range?.Ranges.First().From ?? 0;
            int number = AskedFrom.Count;
            AskedFrom.Add(request.Headers.Range?.Ranges.First().From ?? 0);
            if (Error is { } code) return Task.FromResult(new HttpResponseMessage(code));
            if (Page != null) return Task.FromResult(new HttpResponseMessage(HttpStatusCode.OK) { Content = new ByteArrayContent(Page) });
            var body = new StreamContent(new Wire(file, from, DropsAt(number) ?? long.MaxValue, HangsAt), 4096);
            body.Headers.ContentLength = file.Length - from;
            if (from > 0) body.Headers.ContentRange = new ContentRangeHeaderValue(from, file.Length - 1, file.Length);
            return Task.FromResult(new HttpResponseMessage(from > 0 ? HttpStatusCode.PartialContent : HttpStatusCode.OK) { Content = body });
        }
    }

    sealed class Wire(byte[] file, long at, long dropsAt, long hangsAt) : Stream
    {
        private long _at = at;
        public override async ValueTask<int> ReadAsync(Memory<byte> into, CancellationToken ct = default)
        {
            if (_at >= hangsAt) await Task.Delay(Timeout.Infinite, ct);
            if (_at >= dropsAt) throw new HttpIOException(HttpRequestError.ResponseEnded);
            int n = (int)new[] { into.Length, 4096, file.Length - _at, dropsAt - _at, hangsAt - _at }.Min();
            file.AsMemory((int)_at, n).CopyTo(into);
            _at += n;
            return n;
        }
        public override Task<int> ReadAsync(byte[] b, int o, int c, CancellationToken ct) => ReadAsync(b.AsMemory(o, c), ct).AsTask();
        public override int Read(byte[] b, int o, int c) => throw new NotSupportedException();
        public override bool CanRead => true; public override bool CanSeek => false; public override bool CanWrite => false;
        public override long Length => throw new NotSupportedException();
        public override long Position { get => throw new NotSupportedException(); set => throw new NotSupportedException(); }
        public override void Flush() { }
        public override long Seek(long o, SeekOrigin s) => throw new NotSupportedException();
        public override void SetLength(long v) => throw new NotSupportedException();
        public override void Write(byte[] b, int o, int c) => throw new NotSupportedException();
    }

    static readonly byte[] SmallFile = Enumerable.Range(0, 200_000).Select(i => (byte)(i * 31 >> 3)).ToArray();
    static SpeechModel Small => ModelStore.Cohere with { FileName = "small.gguf", FileSize = SmallFile.Length, Repository = "test/small", Sha256 = Convert.ToHexStringLower(SHA256.HashData(SmallFile)) };

    // pod's folders and the shared one moved somewhere empty, as on a fresh install.
    static IDisposable FreshPc(out string local)
    {
        string root = Path.Combine(Path.GetTempPath(), "pod-setup-" + Guid.NewGuid().ToString("N")), oldLocal = AppDataStore.LocalDir, oldShared = ModelStore.SharedRoot;
        AppDataStore.LocalDir = local = Path.Combine(root, "local");
        ModelStore.SharedRoot = Path.Combine(root, "shared");
        Directory.CreateDirectory(local);
        return new Undo(() => { (AppDataStore.LocalDir, ModelStore.SharedRoot) = (oldLocal, oldShared); Directory.Delete(root, true); });
    }
    sealed class Undo(Action undo) : IDisposable { public void Dispose() => undo(); }

    static void SetupTests()
    {
        // The shortcut box
        static (ShortcutRecorder R, List<bool> Kept) Press(params int[] keys) // negative: let go
        {
            var r = new ShortcutRecorder();
            return (r, keys.Select(k => r.Handle(Math.Abs(k), k > 0)).ToList());
        }
        const int caps = 0x14, ctrl = 0xA2, win = 0x5B, shift = 0xA0, space = 0x20, a = 0x41, esc = 0x1B, enter = 0x0D;
        var (r1, k1) = Press(caps, -caps); Check(r1 is { IsChosen: true, IsOver: true } && r1.Pressed.ToString() == "CapsLock" && k1.All(k => k), "Caps Lock by itself, and nobody else gets it");
        var (r2, _) = Press(ctrl, win, -win); Check(r2 is { IsChosen: true, IsOver: false } && r2.Pressed.ToString() == "Ctrl+Win", "two modifiers, chosen at the first release but not over until all are up");
        r2.Handle(ctrl, false); Check(r2.IsOver, "now it is");
        var (r3, _) = Press(ctrl, shift, space, space, space, -space, a, -shift, -ctrl, -a); Check(r3.IsOver && r3.Pressed.ToString() == "Ctrl+Shift+Space", "repeats and late keys change nothing");
        var (r4, _) = Press(esc, -esc); Check(r4 is { IsCancelled: true, IsChosen: false, IsOver: true }, "Esc keeps the old one");
        var (r5, k5) = Press(-enter, caps, -caps); Check(!k5[0] && r5.Pressed.ToString() == "CapsLock", "the Enter that opened the box is let through");
        foreach (var (text, shown) in new[] { ("CapsLock", "Caps Lock"), ("Ctrl+Shift+Space", "Ctrl + Shift + Space"), ("Ctrl+Win", "Ctrl + Win"), ("Alt+D1", "Alt + 1"), ("Scroll", "Scroll Lock"), ("F8", "F8") })
            Check(DictationShortcut.TryParse(text, out var s, out _) && s.Display == shown, $"{text} is shown as {shown}, not {s.Display}");
        foreach (var (x, y, clash) in new[] { ("CapsLock", "CapsLock", true), ("Ctrl+Win", "Ctrl+Win+Space", true), ("Ctrl+Shift+Space", "Ctrl+Shift", true), ("CapsLock", "Ctrl+Win", false), ("F8", "F9", false), ("CapsLock", "", false) })
            Check(DictationShortcut.Clash(x, y) == clash, $"{x} and {y} {(clash ? "would set each other off" : "are fine together")}");
        var settings = new DictationSettings(); Check(settings is { Microphone: "", OffInFullScreen: false, KeepReady: false }, "the extras are off at first");

        DownloadTests().GetAwaiter().GetResult();

        // Uninstalling closes pod and its engine first, and no other program.
        using (FreshPc(out string local))
        {
            System.Diagnostics.Process Run(string name)
            {
                string exe = Path.Combine(local, name, "podcopy.exe"); Directory.CreateDirectory(Path.GetDirectoryName(exe)!);
                File.Copy(Path.Combine(Environment.SystemDirectory, "ping.exe"), exe, true);
                return System.Diagnostics.Process.Start(new System.Diagnostics.ProcessStartInfo(exe, "-n 60 127.0.0.1") { CreateNoWindow = true, RedirectStandardOutput = true })!;
            }
            using var mine = Run("pod"); using var other = Run("elsewhere"); Thread.Sleep(200);
            Check(!mine.HasExited && !other.HasExited, "both run");
            AppDataStore.CloseOtherCopies(Path.Combine(local, "pod", "podcopy.exe"));
            bool right = mine.WaitForExit(1000) && !other.HasExited;
            other.Kill(); other.WaitForExit(2000); Thread.Sleep(100);
            Check(right, "closes only the copies of that one program");
        }
    }

    static async Task DownloadTests()
    {
        using var fresh = FreshPc(out string local);
        var posts = new ConcurrentQueue<Action>();
        void Run() { while (posts.TryDequeue(out var p)) p(); }
        async Task Until(Func<bool> done, string what)
        {
            for (int i = 0; i < 500 && !done(); i++) { await Task.Delay(10); Run(); }
            Check(done(), what);
        }
        string own = Path.Combine(local, "models", "small.gguf"), part = own + ".part";
        ModelDownload New(Website web, long free = long.MaxValue) => new(Small, posts.Enqueue, new HttpClient(web)) { FreeSpace = _ => free, Silence = TimeSpan.FromMilliseconds(400), RetryAfter = TimeSpan.FromMilliseconds(5) };
        void Clean() { foreach (string f in new[] { own, part }) File.Delete(f); }
        async Task<ModelDownload> Fetch(Website web, long free = long.MaxValue)
        {
            var d = New(web, free); d.Start();
            Check(d.State == ModelState.Downloading, "says so at once");
            await Until(() => d.State is ModelState.Ready or ModelState.Missing, "a download ends");
            return d;
        }

        var web = new Website(SmallFile); var d = New(web);
        Check(d is { State: ModelState.Missing, Saved: 0 } && web.AskedFrom.Count == 0, "nothing is fetched until you ask");
        d = await Fetch(web);
        Check(d is { State: ModelState.Ready, IsOwn: true, Problem: DownloadProblem.None, Percent: 100 } && File.ReadAllBytes(own).SequenceEqual(SmallFile) && !File.Exists(part), "the whole file, under its own name");
        d.Start(); Check(d.State == ModelState.Ready && web.AskedFrom.Count == 1, "it isn't fetched twice");
        Check(New(new(SmallFile)).State == ModelState.Ready, "and is found after a restart");
        Check(await d.DeleteAsync() && d is { State: ModelState.Missing, Saved: 0 } && !File.Exists(own), "deleting gives the space back");

        // Interrupted
        web = new(SmallFile) { DropsAt = n => n < 3 ? (n + 1) * 40_000 : null };
        d = await Fetch(web);
        Check(d.State == ModelState.Ready && web.AskedFrom.SequenceEqual([0L, 40_000, 80_000, 120_000]) && File.ReadAllBytes(own).SequenceEqual(SmallFile), "a connection that keeps dropping carries on by itself where it was");
        Clean(); web = new(SmallFile) { HangsAt = 90_000 }; d = New(web); d.Start();
        await Until(() => new FileInfo(part) is { Exists: true, Length: > 0 } || d.Saved > 0, "something arrives"); d.Stop();
        Check(d.State == ModelState.Missing && d.Problem == DownloadProblem.None, "Cancel stops it");
        d.Start(); d.Stop(); web.HangsAt = long.MaxValue; d.Start(); await Until(() => d.State == ModelState.Ready, "impatient clicking still ends in a good file");
        Check(File.ReadAllBytes(own).SequenceEqual(SmallFile), "byte for byte");
        Clean(); web = new(SmallFile) { HangsAt = 90_000 }; d = await Fetch(web);
        Check(d is { State: ModelState.Missing, Problem: DownloadProblem.NoInternet, Percent: 45 } && File.Exists(part), $"silence means the connection is gone, and what arrived is kept ({d.Problem}, {d.Percent}%)");
        Check(DictationModule.Describe(d) == ("No internet", "45% is saved. It carries on from there.") && DictationModule.DownloadLabel(d) == "Try again", "it says so");
        d = New(new(SmallFile)); Check(d is { Saved: 90_000, State: ModelState.Missing } && DictationModule.DownloadLabel(d) == "Carry on", "also after a restart");
        web = new(SmallFile); d = await Fetch(web); Check(d.State == ModelState.Ready && web.AskedFrom[0] == 90_000, "and then it asks only for the rest");
        Clean(); File.WriteAllBytes(part, SmallFile[..50_000]); web = new(SmallFile) { NoResume = true }; d = await Fetch(web);
        Check(d.State == ModelState.Ready && File.ReadAllBytes(own).SequenceEqual(SmallFile), "a website that can't carry on starts over");

        // Trouble
        Clean(); d = await Fetch(new(SmallFile) { Offline = true });
        Check(d is { Problem: DownloadProblem.NoInternet, Saved: 0 } && DictationModule.Describe(d).Detail == "Check your connection and try again.", "no internet at all");
        web = new(SmallFile); d = await Fetch(web, free: 150_000_000);
        Check(d.Problem == DownloadProblem.NotEnoughSpace && web.AskedFrom.Count == 0 && DictationModule.Describe(d) is ("Not enough space", var space) && space.Contains("200 MB") && space.Contains("150 MB free"), $"a full disk is noticed before anything is fetched ({DictationModule.Describe(d).Detail})");
        byte[] broken = SmallFile.ToArray(); broken[123_456] ^= 1;
        d = await Fetch(new(broken));
        Check(d is { Problem: DownloadProblem.Damaged, Saved: 0, State: ModelState.Missing } && !File.Exists(own) && !File.Exists(part), "one wrong bit and the file is gone, never loaded");
        Check(DictationModule.DownloadLabel(d) == $"Download {Small.Size}", "and it offers a new download");
        d.Start(); await Until(() => d.State == ModelState.Missing, "again"); Check(d.Problem == DownloadProblem.Damaged, "each time");
        d = await Fetch(new(SmallFile) { Page = "<html>Sign in to the Wi-Fi</html>"u8.ToArray() }); Check(d is { Problem: DownloadProblem.Unavailable, Saved: 0 } && !File.Exists(part), "a sign-in page isn't mistaken for the model");
        d = await Fetch(new(SmallFile) { Error = HttpStatusCode.NotFound }); Check(d.Problem == DownloadProblem.Unavailable, "gone from the website");
        web = new(SmallFile) { Error = HttpStatusCode.ServiceUnavailable }; d = await Fetch(web); Check(d.Problem == DownloadProblem.Unavailable && web.AskedFrom.Count == 2, "a website in trouble is asked twice, not forever");
        Directory.Delete(Path.Combine(local, "models"), true); File.WriteAllText(Path.Combine(local, "models"), "in the way");
        d = await Fetch(new(SmallFile)); Check(d.Problem == DownloadProblem.CannotSave, "a folder that can't be written"); File.Delete(Path.Combine(local, "models"));

        // A copy another app keeps is used and never deleted.
        string shared = Path.Combine(ModelStore.SharedRoot, Small.SharedFolder, "snapshots", "x"); Directory.CreateDirectory(shared);
        File.WriteAllBytes(Path.Combine(shared, "small.gguf"), SmallFile);
        d = New(new(SmallFile)); Check(d is { State: ModelState.Ready, IsOwn: false } && DictationModule.Describe(d).Detail.StartsWith("Uses the copy another app"), "another app's copy will do");
        Check(await d.DeleteAsync() && d.State == ModelState.Ready && File.Exists(Path.Combine(shared, "small.gguf")), "and stays");

        // Erase everything and uninstall: only this folder, although pod's own program sits right next to it.
        Directory.CreateDirectory(ModelStore.Folder); File.WriteAllBytes(own, SmallFile); File.WriteAllBytes(part, [1]); File.WriteAllText(Path.Combine(local, "AgyPet.exe"), "pod");
        var held = new FileStream(own, FileMode.Open, FileAccess.Read, FileShare.Read); // as the engine does until it has quit
        _ = Task.Delay(600).ContinueWith(_ => held.Dispose());
        await ModelStore.DeleteAllAsync();
        Check(!Directory.Exists(ModelStore.Folder) && File.Exists(Path.Combine(local, "AgyPet.exe")), "deletes the models, waiting for the engine to let go, and leaves pod alone");
    }

    static void Pump(double ms)
    {
        var frame = new DispatcherFrame();
        var timer = new DispatcherTimer(DispatcherPriority.Send) { Interval = Ms(ms) };
        timer.Tick += (_, _) => { timer.Stop(); frame.Continue = false; };
        timer.Start();
        Dispatcher.PushFrame(frame);
    }
    static bool PumpUntil(Func<bool> done, double ms) { var w = System.Diagnostics.Stopwatch.StartNew(); while (!done() && w.ElapsedMilliseconds < ms) Pump(20); return done(); }
    internal static IEnumerable<T> Below<T>(DependencyObject root) where T : DependencyObject
    {
        for (int i = 0; i < VisualTreeHelper.GetChildrenCount(root); i++)
        {
            var child = VisualTreeHelper.GetChild(root, i);
            if (child is T match) yield return match;
            foreach (var deeper in Below<T>(child)) yield return deeper;
        }
    }
    static void Save(FrameworkElement what, string file, double scale = 1.5)
    {
        var image = new RenderTargetBitmap((int)Math.Ceiling(what.ActualWidth * scale), (int)Math.Ceiling(what.ActualHeight * scale), 96 * scale, 96 * scale, PixelFormats.Pbgra32);
        image.Render(what);
        var png = new PngBitmapEncoder(); png.Frames.Add(BitmapFrame.Create(image));
        using var stream = File.Create(file); png.Save(stream);
    }

    // One part of a page, wherever it sits.
    static void Part(FrameworkElement what, string file, Brush behind)
    {
        what.BringIntoView(); Pump(100);
        var box = new Rect(what.RenderSize); var copy = new DrawingVisual();
        using (var draw = copy.RenderOpen()) { draw.DrawRectangle(behind, null, box); draw.DrawRectangle(new VisualBrush(what), null, box); }
        var image = new RenderTargetBitmap((int)(box.Width * 1.5), (int)(box.Height * 1.5), 144, 144, PixelFormats.Pbgra32); image.Render(copy);
        var png = new PngBitmapEncoder(); png.Frames.Add(BitmapFrame.Create(image)); using var stream = File.Create(file); png.Save(stream);
    }

    // The settings page and the drawer card in every state, clicked and photographed: --ui-dictation-setup. Pictures go to obj.
    public static void SetupUi()
    {
        using var fresh = FreshPc(out _);
        SynchronizationContext.SetSynchronizationContext(new DispatcherSynchronizationContext(Dispatcher.CurrentDispatcher));
        var module = (DictationModule)AgyPet.Modules.ModuleRegistry.Get(DictationModule.ModuleId)!;
        var web = new Website(SmallFile);
        // The size people will see, with a file small enough to fetch at once.
        long free = long.MaxValue;
        module.CreateDownload = (_, post) => new ModelDownload(Small, post, new HttpClient(web)) { FreeSpace = _ => free, Silence = Ms(1500), RetryAfter = Ms(5) };
        FakeMic mic = null!; module.CreateMic = _ => mic = new FakeMic();
        module.CreatePlayers = () => new FakePlayers(); int room = 0; module.MakeRoom = () => room++;
        var live = SettingsService.Instance;
        live.DeveloperMode = true; live.UpdateDictation(d => { d.Enabled = false; d.Shortcut = "F24"; });
        live.CurrentConfig.AnimationMode = AnimationMode.Off;
        module.Start();
        var mini = module.Minis.Single(); int miniChanged = 0; mini.MiniPresentationChanged += (_, _) => miniChanged++;

        var window = new PodSettingsWindow { WindowStartupLocation = WindowStartupLocation.Manual, Left = -9000, Top = 0, Width = 1000, Height = 1500, ShowActivated = false, ShowInTaskbar = false };
        window.Show(); window.NavigateTo("dictation"); Pump(200);
        var circle = new DrawerCircle(module); var stage = new Window { Content = new Grid { Background = Brushes.LightGray, Children = { circle } }, Left = -9000, Top = 0, Width = 260, Height = 300, ShowActivated = false, ShowInTaskbar = false };
        circle.HorizontalAlignment = HorizontalAlignment.Left; circle.VerticalAlignment = VerticalAlignment.Top; stage.Show(); circle.Open(true);
        module.PresentationChanged += (_, _) => { circle.Refresh(); circle.Tick(default); };
        var pictures = new WrapPanel { Width = 900, Background = Brushes.LightGray };
        string PageText() => string.Join("|", Below<TextBlock>(window.CurrentPage!).Where(t => t.IsVisible).Select(t => t.Text));
        string DrawerText() => string.Join("|", Below<FrameworkElement>(circle).Where(t => t.IsVisible).Select(t => t is TextBlock b ? b.Text : (t as MovingText)?.Text).OfType<string>());
        Button? On(DependencyObject root, string label) => Below<Button>(root).FirstOrDefault(b => b.IsVisible && (b.Content as string == label || b.Content is TextBlock t && t.Text == label || b.Content is MovingText m && m.Text == label || AutomationProperties.GetName(b) == label));
        void Click(DependencyObject root, string label) { var b = On(root, label); Check(b != null, $"there is a {label} button"); b!.RaiseEvent(new RoutedEventArgs(System.Windows.Controls.Primitives.ButtonBase.ClickEvent)); Pump(30); }
        void Shot(string name, params string[] says)
        {
            Pump(150); circle.Refresh(); circle.Tick(default); stage.UpdateLayout(); window.UpdateLayout(); Pump(30);
            string page = PageText(), drawer = DrawerText();
            Check(page.Contains(says[0]), $"{name}: the page says \"{says[0]}\": {page[..Math.Min(400, page.Length)]}");
            Check(says.Skip(1).All(drawer.Contains), $"{name}: the drawer says {string.Join(" and ", says.Skip(1))}: {drawer}");
            foreach (var b in Below<Button>(circle).Where(b => b.IsVisible)) { var box = b.TransformToAncestor(circle).TransformBounds(new Rect(b.RenderSize)); Check(box.Right <= circle.Width + .5 && box.Bottom <= circle.Height + .5, $"{name}: a button sticks out of the drawer card"); }
            var copy = new RenderTargetBitmap(400, 440, 192, 192, PixelFormats.Pbgra32); copy.Render((FrameworkElement)stage.Content);
            pictures.Children.Add(new StackPanel { Margin = new Thickness(8), Children = { new TextBlock { Text = name }, new Image { Source = copy, Width = 200, Height = 220 } } });
            Save(window.CurrentPage!, $"obj/dictation-page-{name}.png", 1);
        }
        try
        {
            // Off, then on, then the button: that is all it should take.
            Check(module.Session == null && !mini.MiniPresentation.Visible, "off, there is nothing");
            var sw = Below<CheckBox>(window.CurrentPage!).First(c => AutomationProperties.GetName(c) == "Enable Dictation"); sw.IsChecked = true; sw.RaiseEvent(new RoutedEventArgs(System.Windows.Controls.Primitives.ButtonBase.ClickEvent)); Pump(50);
            Check(live.DictationEnabled && module.Session == null && web.AskedFrom.Count == 0, "switched on, it waits for the download without starting one");
            Shot("first", "Download the speech model", "Talk to type", "Hold F24 and talk", $"Download {Small.Size}");
            web.HangsAt = 84_000; Click(window.CurrentPage!, $"Download {Small.Size}"); PumpUntil(() => On(circle, "Cancel") != null, 2000);
            var cancel = On(circle, "Cancel"); Shot("downloading", "Downloading", "Getting ready", "%"); Check(On(circle, "Cancel") == cancel, "Cancel is the same button at every percent");
            Check(PumpUntil(() => module.Download.State == ModelState.Missing, 5000), "it gives up"); Shot("nointernet", "No internet", "No internet", "42% is saved", "Try again");
            var again = module.Download; Click(circle, "Try again"); Click(circle, "Cancel"); Shot("paused", "Download paused", "Download paused", "Carry on");
            free = 100_000_000; module.Download.Start(); Pump(300); Shot("nospace", "Not enough space", "Not enough space", "free"); free = long.MaxValue;
            byte[] broken = SmallFile.ToArray(); broken[5] ^= 1; File.Delete(ModelStore.OwnPath(Small) + ".part"); web = new Website(broken); live.UpdateDictation(d => d.Model = "parakeet"); live.UpdateDictation(d => d.Model = "cohere");
            Check(module.Download != again, "another model has its own download");
            module.Download.Start(); PumpUntil(() => module.Download.Problem != DownloadProblem.None, 3000); Shot("damaged", "The download was damaged", "Damaged file", $"Download {Small.Size}");
            web = new Website(SmallFile) { Error = HttpStatusCode.NotFound }; live.UpdateDictation(d => d.Model = "parakeet"); live.UpdateDictation(d => d.Model = "cohere");
            module.Download.Start(); PumpUntil(() => module.Download.Problem != DownloadProblem.None, 3000); Shot("unavailable", "Can\u2019t download it right now", "Can\u2019t download", "Try again");
            web.Error = null; Click(circle, "Try again"); Check(PumpUntil(() => module.Session != null, 3000), "the moment it is there, dictation works, without a restart");
            Check(mini.MiniPresentation is { Visible: true, Text: "Dictate" } && miniChanged == 1, "and the mini appears"); Shot("ready", "Ready", "Say something", "Hold F24", "Talk");
            live.UpdateDictation(d => d.HandsFreeShortcut = ""); module.Remember("Can you send me the two files before lunch? I want to check them too."); Shot("lastwords", "Ready", "Last words", "before lunch", "Talk");
            live.PrivacyMode = true; Pump(50); Shot("hidden", "Ready", "Last words", "Hidden by Privacy mode"); Check(!DrawerText().Contains("lunch"), "Privacy mode hides the last text"); live.PrivacyMode = false;

            // Too old a processor: no download, also when another app's copy is here
            var canRun = ModelDownload.CanRun; ModelDownload.CanRun = () => false; live.UpdateDictation(_ => { });
            Check(module.Session == null && !mini.MiniPresentation.Visible, "an old processor never starts the engine"); Shot("oldprocessor", "Can\u2019t run on this PC", "Can\u2019t run here", "newer processor");
            int asked = web.AskedFrom.Count; module.Download.Start(); Pump(100); Check(web.AskedFrom.Count == asked && On(window.CurrentPage!, "Try again") == null, "nor downloads anything");
            ModelDownload.CanRun = canRun; live.UpdateDictation(_ => { }); Check(module.Session != null, "and back"); miniChanged = 1;

            // Talk
            Click(circle, "Talk"); var session = module.Session!;
            Check(session is { Phase: DictationPhase.Listening, IsHandsFree: true } && room == 1 && mic.Id == 1, "Talk closes the drawer and listens with nothing held");
            Pump(200); module.OnCardClicked(); Check(session.Phase == DictationPhase.Listening, "the second half of a double click doesn't stop it");
            mini.OnMiniClicked(); Check(session.Phase == DictationPhase.Listening && mic.Id == 1, "nor does another click on the mini");
            var copies = new List<string>(); module.CopyInstead = text => { copies.Add(text); return Task.FromResult(true); };
            Pump(400); module.OnCardClicked(); Check(session.Phase == DictationPhase.Working, "a later click on the mouth does"); session.Cancel(); session.Stop();
            mini.OnMiniClicked(); Check(session.Phase == DictationPhase.Listening && room == 2, "the mini starts the same way"); session.Stop();

            // What becomes of the text, and the list in the drawer
            var paste = PasteResult.Pasted; module.PasteInstead = _ => paste;
            DictationOutcome Say(string text, bool faint = false) { var said = module.Session!.Deliver(new(text, default, default, false, 20, TooFaint: faint)); Check(PumpUntil(() => said.IsCompleted, 3000), "delivered"); return said.Result; }
            Check(Say("First one.") == DictationOutcome.Pasted && copies.Count == 0, "typed text leaves the clipboard alone"); paste = PasteResult.Nowhere;
            Check(Say("Nowhere to type.") == DictationOutcome.Copied && copies.Single() == "Nowhere to type.", "text that couldn't be typed is copied");
            Check(Say("We are idiots.", faint: true) == DictationOutcome.Held && copies.Count == 1, "but not when the words are probably wrong");
            live.UpdateDictation(d => d.CopyUnpasted = false); Check(Say("Can you book the table for eight people on Friday evening?") == DictationOutcome.Held && copies.Count == 1, "nor with the switch off");
            Shot("recent", "Copy text that couldn\u2019t be typed", "Last words", "eight people", "Earlier", "We are idiots.", "Nowhere to type.", "First one.", "Clear");
            foreach (var part in Below<TextBlock>(window.CurrentPage!).Where(t => t.Text == "Copy text that couldn\u2019t be typed").Take(1)) { DependencyObject up = part; while (up is not StackPanel) up = VisualTreeHelper.GetParent(up); up = VisualTreeHelper.GetParent(up); while (up is not StackPanel) up = VisualTreeHelper.GetParent(up); Part((FrameworkElement)up, "obj/dictation-text-settings.png", Brushes.Black); }
            stage.Height = 640; Pump(100); Save(circle, "obj/dictation-recent.png", 2);
            Click(circle, "Copy: Nowhere to type."); Check(copies.Count == 2 && copies[1] == "Nowhere to type." && On(circle, "Copied: Nowhere to type.") != null, "each one can be copied again"); Pump(1600); Check(On(circle, "Copied: Nowhere to type.") == null, "the check mark goes away");
            live.UpdateDictation(d => { d.Look = DictationLook.Lines; d.KeepReady = !d.KeepReady; }); Check(module.LastText!.StartsWith("Can you book"), "changing a setting keeps the list"); live.UpdateDictation(d => { d.Look = DictationLook.BigMouth; d.KeepReady = !d.KeepReady; });
            for (int i = 1; i <= 12; i++) module.Remember($"Number {i}."); Pump(50); Check(DrawerText().Contains("Number 3.") && !DrawerText().Contains("Number 2."), "it keeps the last 10");
            live.PrivacyMode = true; Pump(50); Check(!DrawerText().Contains("Number"), "Privacy mode hides them all"); live.PrivacyMode = false;
            live.UpdateDictation(d => d.KeepRecent = false); Pump(50); Check(module.LastText == "Number 12." && !DrawerText().Contains("Number 11."), "off, only the last one stays"); live.UpdateDictation(d => { d.KeepRecent = true; d.CopyUnpasted = true; });
            Click(circle, "Clear"); Check(module.LastText == null && DrawerText().Contains("Say something"), "Clear forgets everything");

            // The shortcut box, with real key presses that no other app gets.
            const byte caps = 0x14, ctrl = 0x11, winKey = 0x5B, a = 0x41, esc = 0x1B, f9 = 0x78, p = 0x50, alt = 0x12;
            var boxes = Below<ShortcutBox>(window.CurrentPage!).ToArray();
            string Choose(ShortcutBox box, params byte[] keys)
            {
                box.Begin(); Check(box.IsRecording, "it listens");
                foreach (byte k in keys) { keybd_event(k, 0, 0, 0); Pump(30); }
                foreach (byte k in keys.Reverse()) { keybd_event(k, 0, 2, 0); Pump(30); }
                Check(PumpUntil(() => !box.IsRecording, 1000), "and stops when the keys are up");
                return PageText();
            }
            bool capitals = KeyHook.CapitalsOn;
            Choose(boxes[0], f9); Check(live.Dictation.Shortcut == "F9", "F9");
            string said = Choose(boxes[0], a); Check(live.Dictation.Shortcut == "F9" && said.Contains("Add Ctrl, Alt or Shift. Nothing changed."), "A alone is refused, with the reason");
            Choose(boxes[0], esc); Check(live.Dictation.Shortcut == "F9", "Esc changes nothing");
            Choose(boxes[1], ctrl, winKey); Check(live.Dictation.HandsFreeShortcut == "Ctrl+Win", "Ctrl + Win for hands-free, and Start stays shut");
            said = Choose(boxes[0], ctrl, winKey); Check(live.Dictation.Shortcut == "F9" && said.Contains("Too close"), "the same one can't do both");
            live.PrivacyHotkey = "Alt+P"; said = Choose(boxes[0], alt, p); Check(live.Dictation.Shortcut == "F9" && said.Contains("Privacy mode shortcut"), "pod's own other shortcut is refused"); live.PrivacyHotkey = "";
            Choose(boxes[0], caps); Check(live.Dictation.Shortcut == "CapsLock" && KeyHook.CapitalsOn == capitals, "Caps Lock, without switching capitals");
            boxes[0].Begin(); Pump(100); Save(window.CurrentPage!, "obj/dictation-page-recording.png", 1); keybd_event(esc, 0, 0, 0); Pump(30); keybd_event(esc, 0, 2, 0); Pump(100);
            Click(window.CurrentPage!, "Clear the hands-free shortcut"); Check(live.Dictation.HandsFreeShortcut == "", "Clear");
            live.UpdateDictation(d => d.Shortcut = "F24"); Pump(50); Click(window.CurrentPage!, "Reset the dictation shortcut to Caps Lock"); Check(live.Dictation.Shortcut == "CapsLock", "Reset");
            live.UpdateDictation(d => d.Shortcut = "F24");

            // Looks and microphones
            var lines = Below<RadioButton>(window.CurrentPage!).First(b => AutomationProperties.GetName(b) == "Look: Lines"); lines.IsChecked = true; lines.RaiseEvent(new RoutedEventArgs(System.Windows.Controls.Primitives.ButtonBase.ClickEvent)); Check(live.Dictation.Look == DictationLook.Lines, "the look");
            var microphones = MicCapture.Microphones(); Check(microphones.All(m => m.Id.Length > 0 && m.Name.Length > 0), "microphones have names"); Console.WriteLine($"{microphones.Count} microphone(s) listed");
            var list = Below<ComboBox>(window.CurrentPage!).First(c => AutomationProperties.GetName(c) == "Microphone"); Check(PumpUntil(() => list.Items.Count == microphones.Count + 1, 3000), "all of them can be picked");

            // The word lists
            TextBox Box(string name) => Below<TextBox>(window.CurrentPage!).First(b => AutomationProperties.GetName(b) == name);
            void Type(string name, string text) { Box(name).Text = text; Pump(20); }
            Type("Add to My words", "Kavya, NuGet, sherpa-onnx, Visual Studio"); Click(window.CurrentPage!, "Add to My words");
            Check(live.Dictation.Words.SequenceEqual(["Kavya", "NuGet", "sherpa-onnx", "Visual Studio"]) && Box("Add to My words").Text == "", "several words at once");
            Type("Add to My words", "nuget"); Click(window.CurrentPage!, "Add to My words"); Check(live.Dictation.Words.Count == 4 && live.Dictation.Words[^1] == "nuget", "new capitals take the old one's place");
            Type("Add to My words", "pod"); Click(window.CurrentPage!, "Add to My words"); Check(PageText().Contains("use Always replace"), "it says what a short word can't do");
            Type("Add to My words", "!!"); Click(window.CurrentPage!, "Add to My words"); Check(live.Dictation.Words.Count == 5 && PageText().Contains("Use letters"), "only symbols are refused");
            Type("Add to My words", ""); Check(!PageText().Contains("Use letters"), "the message goes when you type again"); Click(window.CurrentPage!, "Remove pod"); Check(!live.Dictation.Words.Contains("pod"), "a word goes with its button");
            foreach (var (from, to) in new[] { ("sherpa on x", "sherpa-onnx"), ("my address", "221B Baker Street, London, a long address that has to be cut off somewhere in this row"), ("Sherpa On X", "sherpa-onnx!") })
            { Type("When it hears", from); Type("Write this instead", to); Click(window.CurrentPage!, "Add to Always replace"); }
            Check(live.Dictation.Replacements.Select(r => r.To).SequenceEqual(["221B Baker Street, London, a long address that has to be cut off somewhere in this row", "sherpa-onnx!"]), "the same words again replace the old rule");
            Type("When it hears", "half"); Click(window.CurrentPage!, "Add to Always replace"); Check(live.Dictation.Replacements.Count == 2 && Box("When it hears").Text == "half", "half a rule isn't added, and isn't lost"); Type("When it hears", "");
            Check(session.Fix("Uh, ask Cavya about Sherpa on X.") == "Ask Kavya about sherpa-onnx!.", "the next dictation already uses them: " + session.Fix("Uh, ask Cavya about Sherpa on X."));
            var section = Below<StackPanel>(window.CurrentPage!).First(p => p.Tag as string == "words"); live.Theme = "Dark"; Pump(150); Part(section, "obj/dictation-words-dark.png", Brushes.Black); live.Theme = "Light"; Pump(150); Part(section, "obj/dictation-words.png", Brushes.White);
            Click(window.CurrentPage!, "Remove Sherpa On X"); Check(live.Dictation.Replacements.Count == 1, "a rule goes with its button");

            // Delete, with the mod running
            Check(module.DeleteModelAsync() is var deleting && PumpUntil(() => deleting.IsCompleted, 5000) && deleting.Result, "deletes the model");
            Check(module.Session == null && !File.Exists(ModelStore.OwnPath(Small)) && !mini.MiniPresentation.Visible && miniChanged == 2, "and everything that needs it steps back"); Shot("deleted", "Download the speech model", "Talk to type");

            live.Theme = "Dark"; Pump(200); Save(window.CurrentPage!, "obj/dictation-page-dark.png", 1);
            window.NavigateTo("overview"); Pump(200); Check(PageText().Contains("Needs a download"), "the Overview tile says what is missing"); Save(window.CurrentPage!, "obj/dictation-overview.png", 1);
            live.DeveloperMode = false; Pump(200); Check(PageText().Contains("Dictation") && SettingsSearchIndex.Available.Any(e => e.PageId == "dictation") && module.IsEnabled, "it is there for everyone, without Developer mode");
            window.NavigateTo("dictation"); Pump(200); Check(window.CurrentPage?.Id == "dictation" && !PageText().Contains("Speech model to test with"), "its page opens, without the testing section");
            live.DeveloperMode = true; Pump(200); Check(window.CurrentPage?.Id == "dictation" && PageText().Contains("Speech model to test with"), "which Developer mode adds");

            var board = new Window { Content = pictures, SizeToContent = SizeToContent.WidthAndHeight, Left = -9000, Top = 0, ShowActivated = false, ShowInTaskbar = false }; board.Show(); Pump(200); Save(pictures, "obj/dictation-drawer.png", 1.5); board.Close();
            Console.WriteLine("Dictation setup: page, drawer, mini, shortcut box and deleting passed; pictures are in obj/dictation-*.png.");
        }
        finally { module.Stop(); window.Close(); stage.Close(); }
    }

    // Everything for real, once: a fresh pod, the download from the website, and the first dictation: --ui-dictation-first <AgyPet.exe> <16 kHz mono wav>
    public static void FirstDictation(string exe, string wav, Func<AgyPet.MainWindow> createPod)
    {
        using var fresh = FreshPc(out _);
        SynchronizationContext.SetSynchronizationContext(new DispatcherSynchronizationContext(Dispatcher.CurrentDispatcher));
        var module = (DictationModule)AgyPet.Modules.ModuleRegistry.Get(DictationModule.ModuleId)!;
        float[] pcm = ReadWav(wav); string pasted = "";
        module.CreateMic = post => new RecordedMic(pcm, post); module.CreatePlayers = () => new FakePlayers();
        module.PasteInstead = text => { pasted = text; return PasteResult.Pasted; };
        module.EngineCommand = () => new System.Diagnostics.ProcessStartInfo(exe, AgyPet.Modules.Dictation.Engine.EngineProtocol.Command);
        var live = SettingsService.Instance; live.DeveloperMode = true; live.AodEnabled = true;
        live.UpdateDictation(d => { d.Enabled = true; d.Shortcut = "F24"; }); live.UpdateAod(a => a.Minis["dictation.talk"] = true);
        var pod = createPod(); pod.Show(); module.Start();
        var window = new PodSettingsWindow { WindowStartupLocation = WindowStartupLocation.Manual, Left = -9000, Top = 0, Width = 1000, Height = 760, ShowActivated = false, ShowInTaskbar = false };
        window.Show(); window.NavigateTo("dictation"); Pump(300);
        void Shot(string name) { window.UpdateLayout(); Pump(60); Save((FrameworkElement)window.Content, $"obj/dictation-real-{name}.png", 1); }
        try
        {
            var d = module.Download; Check(d.State == ModelState.Missing, "nothing here yet"); Shot("first");
            var clock = System.Diagnostics.Stopwatch.StartNew();
            d.Start(); Check(PumpUntil(() => d.Percent >= 20 || d.Problem != DownloadProblem.None, 400_000) && d.Problem == DownloadProblem.None, $"the download runs ({d.Problem})"); Shot("downloading");
            long kept = d.Saved; d.Stop(); Pump(500); Shot("paused"); Check(d.Saved >= kept, "cancelled, it keeps its part"); d.Start();
            int slowest = 0; var beat = System.Diagnostics.Stopwatch.StartNew();
            Check(PumpUntil(() => { slowest = Math.Max(slowest, (int)beat.ElapsedMilliseconds); beat.Restart(); return d.State is ModelState.Ready or ModelState.Missing; }, 540_000) && d.State == ModelState.Ready, $"the real file arrives and matches its checksum ({d.Problem}, {d.Percent}%)");
            Console.WriteLine($"Downloaded and checked in {clock.Elapsed.TotalSeconds:F0} s, stopped and carried on once at {kept / 1e6:F0} MB. pod was never busy for more than {slowest} ms."); Shot("ready");

            pod.TouchTopEdge(); Pump(300); Check(pod.IsAodShowing, "the always-on display is up");
            var minis = Below<MiniView>(pod).Where(m => m.IsVisible).Select(AutomationProperties.GetName).ToArray(); Save((FrameworkElement)pod.Content, "obj/dictation-real-aod.png", 2);
            var waited = System.Diagnostics.Stopwatch.StartNew();
            module.Minis.Single().OnMiniClicked(); Pump(700);
            Check(!pod.IsAodShowing && module.Session is { Phase: DictationPhase.Listening, IsHandsFree: true } && Card(pod).Opacity == 1, "the mini swaps the always-on display for the mouth"); Save((FrameworkElement)pod.Content, "obj/dictation-real-mouth.png", 2);
            module.OnCardClicked(); Check(PumpUntil(() => pasted.Length > 0, 20_000), "the first words arrive");
            Console.WriteLine($"First dictation: \"{pasted}\" (minis: {string.Join(", ", minis)})");

            // Keep ready holds the engine; deleting lets go of it, although it has the file open.
            Check(module.LastText == pasted, "the drawer has it"); live.UpdateDictation(s => s.KeepReady = true); Pump(300);
            var delete = module.DeleteModelAsync(); Check(PumpUntil(() => delete.IsCompleted, 10_000) && delete.Result && !File.Exists(ModelStore.OwnPath(ModelStore.Cohere)), "deleted while the engine was running");
            Console.WriteLine("Fresh install to first dictation passed.");
        }
        finally { module.Stop(); window.Close(); pod.Close(); }
    }
}
