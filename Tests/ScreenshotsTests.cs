using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using System.Threading;
using System.Threading.Tasks;
using System.Windows;
using System.Windows.Media;
using System.Windows.Media.Imaging;
using System.Windows.Threading;
using AgyPet.Config;
using AgyPet.Controls;
using AgyPet.Modules;
using AgyPet.Modules.Screenshots;
using AgyPet.Native;

static class ScreenshotsTests
{
    private static void Check(bool value, string message) { if (!value) throw new Exception("Screenshots: " + message); }
    private static TimeSpan S(double seconds) => TimeSpan.FromSeconds(seconds);
    public static void Run()
    {
        Rules(); Tracker(); Images(); Clipboard(); Module(); CaptureMini(); RecentMini(); RunDispatcher(Watcher); RunDispatcher(TextRecognition);
        Console.WriteLine("Screenshots: rules, settling and batch timings, decoding limits, clipboard formats, on-device text recognition, module actions/privacy/drag hold and real folder watcher tests passed.");
    }

    private static void Rules()
    {
        Check(ScreenshotRules.IsImage("a.PNG") && ScreenshotRules.IsImage("b.jpeg") && ScreenshotRules.IsImage("c.jpg"), "image extensions");
        Check(!ScreenshotRules.IsImage("d.gif") && !ScreenshotRules.IsImage("e.png.tmp") && !ScreenshotRules.IsImage("f"), "other files ignored");
        var now = new DateTime(2026, 10, 21, 12, 0, 0, DateTimeKind.Utc);
        Check(ScreenshotRules.IsFresh(now.AddSeconds(-29), now) && !ScreenshotRules.IsFresh(now.AddMinutes(-5), now), "freshness window");
        Check(ScreenshotRules.DisplayName("C:\\Shots\\Screen\u202eshot.png") == "Screenshot.png", "names are sanitised");
        Check(!ScreenshotRules.IsDirectChild(@"C:\Shots", @"C:\Shots\..\escape.png") && ScreenshotRules.IsDirectChild(@"C:\Shots", @"C:\Shots\a.png"), "containment");
        Check(ScreenshotRules.Dimensions(1920, 1080) == "1920x1080", "dimensions text");
        Check(ScreenshotRules.Ago(S(20)) == "just now" && ScreenshotRules.Ago(S(150)) == "2 min ago", "drawer ages");
    }

    private static void Tracker()
    {
        var t = new ScreenshotTracker();
        Check(t.NextTick(S(0)) == null && t.Snapshot(S(0)).Form == ScreenshotForm.Hidden, "idle has no timer");
        t.Appeared("a.png", S(0));
        Check(t.NextTick(S(0)) == S(0.25) && t.SettlePaths(S(0.1)).Count == 0, "first attempt after the settle delay");
        Check(!t.LengthSample("a.png", 0, S(0.25)), "empty file is not ready");
        Check(!t.LengthSample("a.png", 500, S(0.5)), "a changing length is not ready");
        Check(t.LengthSample("a.png", 500, S(0.75)) && t.NextTick(S(0.75)) == null, "two equal readings are ready; no timer while decoding");
        t.SettleFailed("a.png", S(0.8)); Check(t.NextTick(S(0.8)) == S(1.05), "a failed decode retries");
        t.LengthSample("a.png", 500, S(1.05)); t.LengthSample("a.png", 500, S(1.3));
        var a = t.Settled("a.png", 1920, 1080, S(1.3))!;
        var snap = t.Snapshot(S(1.3));
        Check(snap.Form == ScreenshotForm.One && snap.Items[0] == a && t.NextTick(S(1.3)) == S(6.3), "visible for five seconds");
        t.Appeared("b.png", S(2)); t.LengthSample("b.png", 1, S(2.25)); t.LengthSample("b.png", 1, S(2.5));
        var b = t.Settled("b.png", 800, 600, S(2.5))!;
        Check(t.Snapshot(S(2.5)).Items[0] == b && t.Snapshot(S(2.5)).Count == 2 && t.NextTick(S(2.5)) == S(7.5), "arrival joins the batch, newest first, restarting the time");
        t.SetHeld(true, S(3)); Check(t.Snapshot(S(20)).Form == ScreenshotForm.Several && t.NextTick(S(20)) == null, "hover holds without a timer");
        t.SetHeld(false, S(20)); Check(t.NextTick(S(20)) == S(22), "lingers two seconds after the hover");
        t.Expire(S(22)); Check(t.Snapshot(S(22)).Form == ScreenshotForm.Hidden && t.Batch.Count == 0, "the batch ends when the card hides");
        t.Appeared("c.png", S(30)); t.LengthSample("c.png", 1, S(30.25)); t.LengthSample("c.png", 1, S(30.5)); t.Settled("c.png", 10, 10, S(30.5));
        Check(t.Snapshot(S(30.5)).Count == 1, "the next screenshot starts a new batch");
        for (int i = 0; i < 6; i++) { string p = $"m{i}.png"; t.Appeared(p, S(31)); t.LengthSample(p, 1, S(31.25)); t.LengthSample(p, 1, S(31.5)); t.Settled(p, 10, 10, S(31.5)); }
        Check(t.Snapshot(S(31.5)).Items.Count == 3 && t.Snapshot(S(31.5)).Count == 7 && t.Snapshot(S(31.5)).Items[0].Path == "m5.png", "three items shown, count kept");
        t.Renamed("m5.png", "renamed.png", true, S(32)); Check(t.Snapshot(S(32)).Items[0].DisplayName == "renamed.png", "rename keeps the item");
        t.Renamed("renamed.png", "renamed.txt", false, S(32)); Check(t.Snapshot(S(32)).Count == 6, "rename away drops it");
        foreach (var item in t.Batch.ToArray()) t.Removed(item.Path);
        Check(t.Snapshot(S(32)).Form == ScreenshotForm.Hidden && t.NextTick(S(32)) == null, "an empty batch hides");
        t.Appeared("slow.png", S(40));
        for (double s = 40.25; s < 43.5; s += .25) t.LengthSample("slow.png", (long)(s * 100), S(s));
        Check(t.SettlePaths(S(50)).Count == 0 && t.NextTick(S(50)) == null, "gives up after three seconds");
    }

    private static string WritePng(string path, int width, int height)
    {
        var bitmap = BitmapSource.Create(width, height, 96, 96, PixelFormats.Bgra32, null, new byte[width * height * 4], width * 4);
        var encoder = new PngBitmapEncoder(); encoder.Frames.Add(BitmapFrame.Create(bitmap));
        using var stream = File.Create(path); encoder.Save(stream);
        return path;
    }

    private static void Images()
    {
        string dir = Fixture();
        try
        {
            var image = ScreenshotImages.Decode(WritePng(Path.Combine(dir, "big.png"), 1600, 900));
            Check(image != null && image.Width == 1600 && image.Height == 900 && image.Thumbnail.PixelWidth == ScreenshotImages.ThumbnailWidth
                && image.Thumbnail.IsFrozen, "header size and a frozen small thumbnail");
            var small = ScreenshotImages.Decode(WritePng(Path.Combine(dir, "small.png"), 100, 50));
            Check(small?.Thumbnail.PixelWidth == 100, "small images are not upscaled");
            File.WriteAllBytes(Path.Combine(dir, "empty.png"), Array.Empty<byte>());
            File.WriteAllBytes(Path.Combine(dir, "junk.png"), new byte[] { 1, 2, 3, 4 });
            byte[] full = File.ReadAllBytes(Path.Combine(dir, "big.png"));
            File.WriteAllBytes(Path.Combine(dir, "cut.png"), full[..(full.Length / 2)]);
            Check(ScreenshotImages.Decode(Path.Combine(dir, "empty.png")) == null && ScreenshotImages.Decode(Path.Combine(dir, "junk.png")) == null
                && ScreenshotImages.Decode(Path.Combine(dir, "missing.png")) == null, "unreadable files decode to nothing");
            Check(ScreenshotImages.Decode(Path.Combine(dir, "cut.png")) == null, "a half-written PNG is rejected");
            var jpegEncoder = new JpegBitmapEncoder();
            jpegEncoder.Frames.Add(BitmapFrame.Create(BitmapSource.Create(64, 32, 96, 96, PixelFormats.Bgr32, null, new byte[64 * 32 * 4], 64 * 4)));
            using (var jpeg = File.Create(Path.Combine(dir, "shot.jpg"))) jpegEncoder.Save(jpeg);
            byte[] jpegBytes = File.ReadAllBytes(Path.Combine(dir, "shot.jpg"));
            File.WriteAllBytes(Path.Combine(dir, "cut.jpg"), jpegBytes[..(jpegBytes.Length - 40)]);
            Check(ScreenshotImages.Decode(Path.Combine(dir, "shot.jpg"))?.Width == 64 && ScreenshotImages.Decode(Path.Combine(dir, "cut.jpg")) == null,
                "a finished JPEG decodes and a cut one doesn't");
            using (var writer = new FileStream(Path.Combine(dir, "big.png"), FileMode.Open, FileAccess.ReadWrite, FileShare.ReadWrite))
                Check(ScreenshotImages.Decode(Path.Combine(dir, "big.png")) != null, "reads while another writer shares the file");
            Check(ScreenshotImages.Length(Path.Combine(dir, "big.png")) == full.Length, "length probe");
        }
        finally { RemoveFixture(dir); }
    }

    private static void Clipboard()
    {
        string dir = Fixture();
        try
        {
            string png = WritePng(Path.Combine(dir, "shot.png"), 40, 20);
            var all = ScreenshotClipboard.Files(new[] { png, png + "2" });
            Check(((string[])all.GetData(DataFormats.FileDrop)!).Length == 2 && !all.GetDataPresent(DataFormats.Bitmap), "several go as files");
            Check((string?)ScreenshotClipboard.Text(@"C:\Shots").GetData(DataFormats.UnicodeText) == @"C:\Shots", "folder path as text");
        }
        finally { RemoveFixture(dir); }
    }

    private static void Module()
    {
        string folder = Path.Combine(Path.GetTempPath(), "pod-screenshots-fake");
        var files = new Dictionary<string, (long Length, DateTime Created)>(StringComparer.OrdinalIgnoreCase);
        var clipboard = new List<IDataObject>(); var revealed = new List<string>(); var revealedMany = new List<IReadOnlyList<string>>();
        var openedImages = new List<string>();
        TimeSpan now = S(0); var utc = new DateTime(2026, 10, 21, 12, 0, 0, DateTimeKind.Utc);
        var image = new ScreenshotImage(ScreenshotsModule.DemoImage(0), 1920, 1080);
        var settings = SettingsService.Instance; settings.ScreenshotsEnabled = true;
        var module = new ScreenshotsModule(new ScreenshotsServices { Clock = () => now, UtcNow = () => utc, ResolveFolder = () => folder,
            FolderExists = _ => true, FileExists = files.ContainsKey, CreatedUtc = p => files.TryGetValue(p, out var f) ? f.Created : null,
            Length = p => files.TryGetValue(p, out var f) ? f.Length : null, Decode = p => p.Contains("bad") ? null : image,
            OpenImage = openedImages.Add, Background = work => Task.FromResult(work()), SetClipboard = d => { clipboard.Add(d); return true; },
            RecognizeText = p => Task.FromResult<string?>(p.Contains("blank") ? "" : p.Contains("nolang") ? null : "Hello pod"),
            Reveal = revealed.Add, RevealMany = (_, paths) => revealedMany.Add(paths), OpenFolder = _ => { },
            UseWatcher = false, UseSystemEvents = false });
        void Arrive(string name, DateTime? created = null)
        {
            string path = Path.Combine(folder, name); files[path] = (100, created ?? utc);
            module.ProcessChange(new(FolderChangeKind.Appeared, path));
            now += S(.25); module.ProcessChange(new(FolderChangeKind.Wake)); // A no-op event runs the settle step.
            now += S(.25); module.ProcessChange(new(FolderChangeKind.Wake));
        }
        try
        {
            module.Start();
            Check(module.Presentation.Visibility == CardVisibility.Hidden && !module.IsTimerRunning, "idle: hidden, no timer");
            Arrive("Screenshot (1).png");
            Check(module.Snapshot.Form == ScreenshotForm.One && module.Presentation.Visibility == CardVisibility.Normal
                && module.Presentation.CardColor == ScreenshotsModule.Surface && module.ThumbnailCount == 1, "a new screenshot shows with its thumbnail");
            Check(module.Presentation.ContentKey.StartsWith("Normal|One|1|False|"), "content key");
            Arrive("old.png", utc.AddMinutes(-10)); Check(module.Snapshot.Count == 1, "files moved in with an old creation time are ignored");
            Arrive("bad.png"); Check(module.Snapshot.Count == 1, "undecodable files are never shown");
            module.ProcessChange(new(FolderChangeKind.Appeared, Path.Combine(folder, "..", "escape.png"))); Check(module.Snapshot.Count == 1, "outside the folder ignored");
            Arrive("Screenshot (2).png"); Arrive("Screenshot (3).png");
            Check(module.Snapshot.Form == ScreenshotForm.Several && module.Snapshot.Count == 3, "several in one card");

            module.SetHovered(true);
            Check(module.Presentation.Visibility == CardVisibility.Expanded && module.Presentation.HoldsPointerCriticalUi, "hover expands and holds still");
            module.CopyFolderPath();
            Check((string?)clipboard.Last().GetData(DataFormats.UnicodeText) == folder && module.Copied == ScreenshotCopied.Folder, "the folder icon copies the folder path");
            module.GoToFolder(); Check(revealedMany.Single().Count == 3, "Go to folder selects the batch");
            module.CopyText().Wait(); Check(clipboard.Count == 1, "Copy text is offered for one screenshot only");

            int changed = 0; module.PresentationChanged += (_, _) => changed++;
            settings.PrivacyMode = true;
            Check(changed > 0 && module.Presentation.ContentKey.Contains("|True|"), "privacy mode refreshes the card");
            settings.PrivacyMode = false;

            var view = (ScreenshotsCardView)module.CreateContentView();
            var drag = view.DragData!(module.Snapshot.Items[0].Id)!;
            Check(((string[])drag.GetData(DataFormats.FileDrop)!).Single().EndsWith("(3).png"), "drag carries the file");
            var dragStarted = typeof(ScreenshotsModule).GetMethod("DragStarted", System.Reflection.BindingFlags.Instance | System.Reflection.BindingFlags.NonPublic)!;
            var dragEnded = typeof(ScreenshotsModule).GetMethod("DragEnded", System.Reflection.BindingFlags.Instance | System.Reflection.BindingFlags.NonPublic)!;
            dragStarted.Invoke(module, null); module.SetHovered(false);
            Check(module.Presentation.Visibility == CardVisibility.Expanded && module.IsDragging, "a drag-out keeps the card open after the pointer leaves");
            dragEnded.Invoke(module, new object[] { false });
            Check(module.Presentation.Visibility == CardVisibility.Normal && module.IsTimerRunning, "the drag end releases the card to linger");
            now += S(5.1); module.ProcessChange(new(FolderChangeKind.Wake));
            Check(module.Presentation.Visibility == CardVisibility.Hidden && module.ThumbnailCount == 0 && !module.IsTimerRunning, "hides and drops thumbnails");

            Arrive("gone.png"); files.Remove(Path.Combine(folder, "gone.png"));
            module.OpenItem(module.Snapshot.Items[0].Id); Check(module.Snapshot.Form == ScreenshotForm.Hidden, "a deleted file leaves the batch on use");
            Arrive("live.png");
            module.OpenItem(module.Snapshot.Items[0].Id);
            Check(openedImages.Single().EndsWith("live.png") && module.Snapshot.Form == ScreenshotForm.Hidden, "OpenItem opens newest screenshot image and dismisses");
            openedImages.Clear();
            Arrive("words.png"); module.CopyText().Wait();
            Check((string?)clipboard.Last().GetData(DataFormats.UnicodeText) == "Hello pod" && module.Copied == ScreenshotCopied.Text, "Copy text copies the recognised text");
            module.OnCardClicked(); openedImages.Clear();
            Arrive("blank.png"); module.CopyText().Wait(); Check(module.Copied == ScreenshotCopied.NoText && clipboard.Count == 2, "no text: a notice, clipboard untouched");
            module.OnCardClicked(); openedImages.Clear();
            Arrive("nolang.png"); module.CopyText().Wait(); Check(module.Copied == ScreenshotCopied.TextUnavailable, "no recognition language: a notice");
            module.OnCardClicked(); openedImages.Clear();
            Arrive("click.png"); module.OnCardClicked();
            Check(openedImages.Single().EndsWith("click.png") && module.Snapshot.Form == ScreenshotForm.Hidden, "card click opens the newest and hides");
            Arrive("renamed.png"); module.ProcessChange(new(FolderChangeKind.Removed, Path.Combine(folder, "renamed.png")));
            Check(module.Snapshot.Form == ScreenshotForm.Hidden, "deleted while showing hides the card");

            var access = (AgyPet.Modules.IPodModuleAccess)module;
            Check(access.DrawerCard == null && access.Home is { OpenTitle.Length: > 0 }, "with nothing new the drawer has a home state");
            settings.ScreenshotsEnabled = false;
            Check(module.Presentation.Visibility == CardVisibility.Hidden && !module.IsTimerRunning && module.ThumbnailCount == 0, "disable clears everything");
            settings.ScreenshotsEnabled = true; settings.EnableAntigravity = false; settings.SetupDone = true;
            settings.ResetToDefaults(); Check(settings.ScreenshotsEnabled, "reset keeps the Screenshots setting");
            Check(!settings.EnableAntigravity && settings.SetupDone, "reset doesn't switch Antigravity on or bring setup back");
            settings.EnableAntigravity = true;
        }
        finally { module.Stop(); settings.ScreenshotsEnabled = false; settings.PrivacyMode = false; }
    }

    private static void CaptureMini()
    {
        bool launched = false;
        var mini = new AgyPet.Modules.Screenshots.ScreenshotCaptureMini(() => launched = true);
        Check(mini.MiniId == "screenshots.capture", "mini id");
        Check(!mini.IsExpandable, "capture mini not expandable");
        Check(mini.MiniPresentation.Surface == ScreenshotsModule.Surface, "turquoise surface");
        Check(mini.MiniPresentation.Text == "Capture", "capture text");
        mini.OnMiniClicked();
        Check(launched, "capture clicked calls launcher");
    }

    private static void RecentMini()
    {
        string folder = Path.Combine(Path.GetTempPath(), "pod-screenshots-recent-" + Guid.NewGuid().ToString("N"));
        Directory.CreateDirectory(folder);
        try
        {
            var opened = new List<string>();
            var module = new ScreenshotsModule(new ScreenshotsServices
            {
                ResolveFolder = () => folder,
                UseSystemEvents = false,
                OpenImage = opened.Add,
                OpenFolder = _ => { },
                Reveal = _ => { },
                RevealMany = (_, _) => { },
                SetClipboard = _ => true
            });
            var mini = (AgyPet.Modules.Screenshots.ScreenshotRecentMini)module.Minis.First(m => m.MiniId == "screenshots.recent");
            Check(mini.IsExpandable, "recent mini is expandable");
            Check(mini.MiniPresentation.Surface == ScreenshotsModule.Surface, "turquoise surface");

            for (int i = 0; i < 4; i++)
            {
                string p = WritePng(Path.Combine(folder, $"shot{i}.png"), 100, 100);
                File.SetCreationTimeUtc(p, DateTime.UtcNow.AddMinutes(i));
            }
            File.WriteAllText(Path.Combine(folder, "note.txt"), "not an image");

            var recentPaths = module.GetRecentScreenshotPaths();
            Check(recentPaths.Count == 3, "returns newest 3 images");
            Check(recentPaths[0].EndsWith("shot3.png") && recentPaths[1].EndsWith("shot2.png") && recentPaths[2].EndsWith("shot1.png"), "ordered newest first");

            var view = (AgyPet.Controls.RecentScreenshotsExpandedView)mini.CreateExpandedView()!;
            Check(view.Tiles.Count == 3, "3 tiles in expanded view");
        }
        finally
        {
            RemoveFixture(folder);
        }
    }

    private static IEnumerable<T> Descendants<T>(DependencyObject root) where T : DependencyObject
    {
        if (root is System.Windows.Controls.Panel panel)
            foreach (UIElement child in panel.Children)
            { if (child is T typed) yield return typed; foreach (var d in Descendants<T>(child)) yield return d; }
        else if (root is System.Windows.Controls.Decorator { Child: { } inner })
        { if (inner is T typed) yield return typed; foreach (var d in Descendants<T>(inner)) yield return d; }
    }

    private static void RunDispatcher(Func<Task> body)
    {
        var dispatcher = Dispatcher.CurrentDispatcher; var previous = SynchronizationContext.Current;
        SynchronizationContext.SetSynchronizationContext(new DispatcherSynchronizationContext(dispatcher));
        var frame = new DispatcherFrame(); Exception? error = null;
        dispatcher.BeginInvoke(async () => { try { await body(); } catch (Exception ex) { error = ex; } finally { frame.Continue = false; } });
        Dispatcher.PushFrame(frame); SynchronizationContext.SetSynchronizationContext(previous);
        if (error != null) throw error;
    }

    private static async Task Watcher()
    {
        string folder = Fixture();
        // A new PC: no Screenshots folder yet.
        string fresh = Path.Combine(folder, "Screenshots");
        SettingsService.Instance.ScreenshotsEnabled = true;
        var first = new ScreenshotsModule(new ScreenshotsServices { ResolveFolder = () => fresh, CreateFolder = () => Directory.CreateDirectory(fresh),
            UseSystemEvents = false, OpenFolder = _ => { }, Reveal = _ => { }, RevealMany = (_, _) => { }, SetClipboard = _ => true });
        first.Start();
        WritePng(Path.Combine(fresh, "first.png"), 640, 360);
        for (int i = 0; i < 100 && first.Snapshot.Form == ScreenshotForm.Hidden; i++) await Task.Delay(30);
        Check(first.Snapshot.Form == ScreenshotForm.One, "the very first screenshot on a new PC is shown");
        first.Stop();
        var module = new ScreenshotsModule(new ScreenshotsServices { ResolveFolder = () => folder, UseSystemEvents = false,
            OpenFolder = _ => { }, Reveal = _ => { }, RevealMany = (_, _) => { }, SetClipboard = _ => true });
        SettingsService.Instance.ScreenshotsEnabled = true;
        async Task Wait(Func<bool> predicate, string what)
        {
            var watch = System.Diagnostics.Stopwatch.StartNew();
            while (!predicate()) { if (watch.Elapsed.TotalSeconds > 5) throw new Exception("Screenshots watcher timeout: " + what); await Task.Delay(30); }
        }
        try
        {
            module.Start();
            Check(module.Status.StartsWith("Watching"), "watching the folder");
            // Written in two chunks, as a capture tool might: only the finished file is shown.
            string source = WritePng(Path.Combine(folder, "source.bin"), 1280, 720);
            byte[] bytes = File.ReadAllBytes(source); File.Delete(source);
            string shot = Path.Combine(folder, "Screenshot (7).png");
            using (var stream = new FileStream(shot, FileMode.CreateNew, FileAccess.Write, FileShare.ReadWrite))
            {
                stream.Write(bytes, 0, bytes.Length / 2); stream.Flush();
                await Task.Delay(700);
                Check(module.Snapshot.Form == ScreenshotForm.Hidden, "a half-written file isn't shown");
                stream.Write(bytes, bytes.Length / 2, bytes.Length - bytes.Length / 2);
            }
            await Wait(() => module.Snapshot.Form == ScreenshotForm.One, "screenshot shown");
            Check(module.Snapshot.Items[0].Width == 1280 && module.Snapshot.Items[0].Height == 720, "real dimensions");
            string renamed = Path.Combine(folder, "Renamed.png"); File.Move(shot, renamed);
            await Wait(() => module.Snapshot.Items.FirstOrDefault()?.Path == renamed, "rename followed");
            string moved = Path.Combine(Path.GetTempPath(), "pod-screenshots-moved-" + Guid.NewGuid().ToString("N") + ".png");
            WritePng(moved, 10, 10); File.SetCreationTimeUtc(moved, DateTime.UtcNow.AddHours(-1));
            File.Move(moved, Path.Combine(folder, "moved.png")); await Task.Delay(900);
            Check(module.Snapshot.Count == 1, "a file moved in with an old creation time isn't shown");
            File.Delete(renamed);
            await Wait(() => module.Snapshot.Form == ScreenshotForm.Hidden, "deletion hides");
            await Wait(() => !module.IsTimerRunning, "idle again");
        }
        finally { module.Stop(); SettingsService.Instance.ScreenshotsEnabled = false; RemoveFixture(folder); }
    }

    // Renders real text into a PNG and reads it back with Windows' recogniser.
    private static async Task TextRecognition()
    {
        string dir = Fixture();
        try
        {
            var visual = new DrawingVisual();
            using (var dc = visual.RenderOpen())
            {
                dc.DrawRectangle(Brushes.White, null, new Rect(0, 0, 900, 200));
                dc.DrawText(new FormattedText("Hello pod 2026", System.Globalization.CultureInfo.InvariantCulture, FlowDirection.LeftToRight,
                    new Typeface("Segoe UI"), 64, Brushes.Black, 1), new Point(40, 50));
            }
            var bitmap = new RenderTargetBitmap(900, 200, 96, 96, PixelFormats.Pbgra32); bitmap.Render(visual);
            var encoder = new PngBitmapEncoder(); encoder.Frames.Add(BitmapFrame.Create(bitmap));
            string path = Path.Combine(dir, "text.png");
            using (var stream = File.Create(path)) encoder.Save(stream);
            string? text = await ScreenshotText.RecognizeAsync(path);
            if (text == null) { Console.WriteLine("Screenshots: no OCR language installed; on-device recognition check skipped."); return; }
            Check(text.Contains("Hello") && text.Contains("2026"), $"recognised text ({text})");
        }
        finally { RemoveFixture(dir); }
    }

    private static string Fixture()
    {
        string dir = Path.Combine(Path.GetTempPath(), "pod-screenshots-" + Guid.NewGuid().ToString("N"));
        Directory.CreateDirectory(dir); return dir;
    }
    private static void RemoveFixture(string directory)
    {
        string target = Path.GetFullPath(directory);
        if (!string.Equals(Path.GetDirectoryName(target), Path.TrimEndingDirectorySeparator(Path.GetFullPath(Path.GetTempPath())), StringComparison.OrdinalIgnoreCase)
            || !Path.GetFileName(target).StartsWith("pod-screenshots-", StringComparison.Ordinal))
            throw new InvalidOperationException("Refusing to remove a directory outside the Screenshots test fixture root.");
        Directory.Delete(target, true);
    }
}
