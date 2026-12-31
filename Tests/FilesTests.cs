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
using AgyPet.Modules;
using AgyPet.Modules.Downloads;
using AgyPet.Modules.Files;
using AgyPet.Modules.Screenshots;
using AgyPet.Native;

// Downloads and Screenshots as one mod.
static class FilesTests
{
    private const double Megabyte = 1024 * 1024;
    private static void Check(bool value, string message) { if (!value) throw new Exception("Files: " + message); }
    private static TimeSpan S(double seconds) => TimeSpan.FromSeconds(seconds);

    public static void Run()
    {
        Look(); Switch(); Fronts();
        Console.WriteLine("Files: weights, names and types, the switch, which side is in front, copying the file and the drawer's list passed.");
    }

    private static DownloadRow Row(string name, double megabytes, double speed, DownloadState state = DownloadState.Active) =>
        new(name, "", name, (long)(megabytes * Megabyte), speed * Megabyte, state, null, null);
    private static DownloadSnapshot Snap(DownloadForm form, params DownloadRow[] rows) => new(rows, form, rows.Sum(r => r.Bytes), rows.Sum(r => r.Speed), 0);

    private static void Look()
    {
        double At(double speed) => FilesLook.Weight(Snap(DownloadForm.Active, Row("a.zip", 1, speed)));
        Check(At(0) == 250 && At(12) == 900 && At(99) == 900 && Math.Abs(At(3) - 575) < .1, "250 to 900, heavier the faster it is");
        Check(FilesLook.Weight(Snap(DownloadForm.Paused, Row("a.zip", 1, 0, DownloadState.Paused))) == 150 && FilesLook.Weight(Snap(DownloadForm.Finished)) == 900, "thin while paused, heavy once it's here");
        foreach (var (file, name, type) in new[] { ("Holiday photos.ZIP", "Holiday photos", "zip"), ("archive.tar.gz", "archive.tar", "gz"), ("song.mp3", "song", "mp3"),
            ("README", "README", "file"), (".gitignore", ".gitignore", "file"), ("a.verylongtype", "a.verylongtype", "file"), ("b.c++", "b.c++", "file"), ("x.日本", "x.日本", "file") })
            Check(FilesLook.Split(file) == (name, type), $"{file} is {FilesLook.Split(file)}");
    }

    // Off and on again brings back the ones you had.
    private static void Switch()
    {
        var s = SettingsService.Instance;
        var before = (s.DownloadsEnabled, s.ScreenshotsEnabled);
        foreach (var (downloads, screenshots) in new[] { (true, true), (true, false), (false, true) })
        {
            (s.DownloadsEnabled, s.ScreenshotsEnabled) = (downloads, screenshots);
            Check(s.FilesEnabled, "on while either is");
            s.FilesEnabled = false; Check(!s.FilesEnabled && !s.DownloadsEnabled && !s.ScreenshotsEnabled, "off turns both off");
            s.FilesEnabled = false; s.FilesEnabled = true;
            Check((s.DownloadsEnabled, s.ScreenshotsEnabled) == (downloads, screenshots), "on again: the same as before");
        }
        // Both switched off one by one, then Files on: something has to come on.
        s.CurrentConfig.Files = new(); (s.DownloadsEnabled, s.ScreenshotsEnabled) = (false, false);
        s.FilesEnabled = true; Check(s.DownloadsEnabled && s.ScreenshotsEnabled, "never on with nothing on");
        (s.DownloadsEnabled, s.ScreenshotsEnabled) = before;
    }

    private static void Fronts()
    {
        string folder = Path.Combine(Path.GetTempPath(), "pod-files-fake"), temp = Path.Combine(folder, "photos.zip.part"), done = Path.Combine(folder, "photos.zip");
        var sizes = new Dictionary<string, long>(); var shots = new HashSet<string>(); var clipboard = new List<IDataObject>();
        TimeSpan now = S(0); var utc = new DateTime(2026, 10, 21, 12, 0, 0, DateTimeKind.Utc); int listed = 0;
        var settings = SettingsService.Instance;
        (settings.DownloadsEnabled, settings.ScreenshotsEnabled) = (true, true);
        settings.UpdateDownloads(d => { d.ShowFinished = true; d.NotificationsEnabled = false; });
        var downloads = new DownloadsModule(new DownloadsServices { Clock = () => now, UtcNow = () => utc, ResolveFolder = () => folder, FolderExists = _ => true, FileExists = sizes.ContainsKey,
            ProbeSize = p => sizes.TryGetValue(p, out long n) ? n : null, Length = p => sizes.TryGetValue(p, out long n) ? n : 0, CreatedUtc = _ => utc.AddMinutes(-3),
            Enumerate = _ => { listed++; return sizes.Keys.ToArray(); }, Reveal = _ => { }, OpenFolder = _ => { }, SetClipboard = d => { clipboard.Add(d); return true; },
            ShowToast = (_, _, _, _, _) => { }, RemoveToast = _ => { }, UseSystemEvents = false, UseWatcher = false, UseToastRouting = false });
        var image = new ScreenshotImage(ScreenshotsModule.DemoImage(0), 1920, 1080);
        var screenshots = new ScreenshotsModule(new ScreenshotsServices { Clock = () => now, UtcNow = () => utc, ResolveFolder = () => folder, FolderExists = _ => true, FileExists = shots.Contains,
            CreatedUtc = _ => utc, Length = _ => 100, Decode = _ => image, Background = work => Task.FromResult(work()), Enumerate = _ => shots, OpenImage = _ => { }, Reveal = _ => { },
            RevealMany = (_, _) => { }, OpenFolder = _ => { }, SetClipboard = _ => true, UseWatcher = false, UseSystemEvents = false });
        var files = new FilesModule(downloads, screenshots);
        var circle = new FilesCircleModule(files);
        void Shoot(string name)
        {
            string path = Path.Combine(folder, name); shots.Add(path);
            screenshots.ProcessChange(new(FolderChangeKind.Appeared, path));
            for (int i = 0; i < 2; i++) { now += S(.25); screenshots.ProcessChange(new(FolderChangeKind.Wake)); }
        }
        CardVisibility Shown() => files.Presentation.Visibility;
        try
        {
            downloads.Start(); screenshots.Start();
            Check(Shown() == CardVisibility.Hidden && circle.Presentation.Visibility == CardVisibility.Hidden, "nothing to show");

            // A download, then a screenshot over it.
            sizes[temp] = 0; downloads.ProcessChange(new(FolderChangeKind.Appeared, temp));
            now += S(1); sizes[temp] = 4 << 20; downloads.Evaluate();
            Check(files.Front == FilesSide.Downloads && files.Behind == null && files.Presentation is { Visibility: CardVisibility.Normal, Width: null }, "a download alone");
            Shoot("one.png");
            Check(files.Front == FilesSide.Screenshots && files.Behind == FilesSide.Downloads && files.BehindSince != null, "a new screenshot takes the card, and the download waits");
            Check(files.Presentation.CardColor == ScreenshotsModule.Surface && circle.Presentation is { Width: 40, Visibility: CardVisibility.Normal } waits && waits.CardColor == DownloadsModule.DownloadingSurface, "turquoise, with a white circle beside it");
            circle.OnCardClicked();
            Check(files.Front == FilesSide.Downloads && circle.Presentation.CardColor == ScreenshotsModule.Surface, "clicking the circle swaps them");
            circle.OnCardClicked(); Check(files.Front == FilesSide.Screenshots, "and back");
            now += S(20); screenshots.ProcessChange(new(FolderChangeKind.Wake)); downloads.Evaluate();
            Check(files.Front == FilesSide.Downloads && files.Behind == null && circle.Presentation.Visibility == CardVisibility.Hidden, "the download comes back when the screenshot has gone");

            // Not while you're using the card.
            files.SetHovered(true); Check(Shown() == CardVisibility.Expanded, "pointing at it opens it");
            Shoot("two.png");
            Check(files.Front == FilesSide.Downloads && Shown() == CardVisibility.Expanded && files.Behind == FilesSide.Screenshots, "a screenshot waits while you're on the download");
            files.SetHovered(false);
            Check(files.Front == FilesSide.Screenshots && Shown() == CardVisibility.Normal, "and comes to the front when you leave");
            files.OnCardClicked(); Check(files.Front == FilesSide.Downloads && !screenshots.Snapshot.Items.Any(), "a click goes to the side in front");

            // A drag that ends somewhere else lets the waiting screenshot in too.
            void Drag(string step, params object[] args) => typeof(DownloadsModule).GetMethod(step, System.Reflection.BindingFlags.Instance | System.Reflection.BindingFlags.NonPublic)!.Invoke(downloads, args);
            files.SetHovered(true); Drag("DragStarted"); files.SetHovered(false); Shoot("three.png");
            Check(files.Front == FilesSide.Downloads && Shown() == CardVisibility.Expanded, "a drag keeps the download's card");
            Drag("DragEnded", false); Check(files.Front == FilesSide.Screenshots, "until it's dropped");
            files.OnCardClicked();

            // Landed, copied.
            sizes.Remove(temp); sizes[done] = 8 << 20; downloads.ProcessChange(new(FolderChangeKind.Renamed, done, temp));
            Check(downloads.Landed?.From == DownloadsModule.DownloadingSurface && files.Presentation.CardColor == DownloadsModule.FinishedSurface, "it lands: lime over white");
            string id = downloads.Snapshot.Rows.Single().Id;
            downloads.CopyFile(id);
            Check(((string[])clipboard.Single().GetData(DataFormats.FileDrop)!).Single() == done && downloads.Copied, "Copy file copies the file itself");
            now += S(1.8); downloads.Evaluate(); Check(!downloads.Copied, "and says so for a moment");
            sizes.Remove(done); downloads.CopyFile(id); Check(clipboard.Count == 1 && !downloads.Copied, "not one that's gone");
            sizes[done] = 8 << 20;
            now += S(20); downloads.Evaluate(); Check(Shown() == CardVisibility.Hidden, "then it hides");

            // The drawer.
            Check(files.DrawerSide == FilesSide.Downloads && files.DrawerCard is { Visibility: CardVisibility.Expanded } card && card.CardColor == DownloadsModule.FinishedSurface, "the drawer starts on what happened last");
            var recent = files.Recent();
            Check(recent is { Title: "photos", Detail: "3 min" } && recent.Files.Single() is { Type: "zip" } only && only.Path == done, $"the newest file ({recent.Title}, {recent.Detail})");
            int before = listed; files.Recent(); files.Recent(); Check(listed == before, "the folder isn't read again on every update");
            Shoot("four.png"); Check(files.DrawerSide == FilesSide.Screenshots && files.Recent().Title == "Last one", "a screenshot turns the drawer to its side");
            files.SetDrawerOpen(true); files.ShowInDrawer(FilesSide.Downloads);
            Check(files.DrawerSide == FilesSide.Downloads && files.DrawerSweep is { FromRight: false } sweep && sweep.From == ScreenshotsModule.Surface, "the switch sweeps the colour over");
            Shoot("five.png"); Check(files.DrawerSide == FilesSide.Downloads, "it never switches while you look");
            settings.PrivacyMode = true;
            Check(files.Recent() is { Hidden: true, Title: "Last file" } hidden && hidden.Files.All(f => f.Type == null && f.Name == "File"), "privacy mode hides names in the drawer");
            settings.PrivacyMode = false;
            settings.DownloadsEnabled = false; Check(files.DrawerSide == FilesSide.Screenshots && files.IsEnabled && files.LauncherBrush == null, "with one off, the other is all there is");
            settings.ScreenshotsEnabled = false; Check(!files.IsEnabled && Shown() == CardVisibility.Hidden, "both off: gone");
        }
        finally { downloads.Stop(); screenshots.Stop(); settings.PrivacyMode = false; (settings.DownloadsEnabled, settings.ScreenshotsEnabled) = (false, false); }
    }

    // Every state as a picture, at three times its size, with checks that everything stays inside.
    public static void LookUi()
    {
        var realTime = MotionElement.Time; double ms = 90_000; MotionElement.Time = () => ms;
        SettingsService.Instance.CurrentConfig.AnimationMode = AnimationMode.FollowWindows;
        void Pump(int wait)
        {
            var frame = new DispatcherFrame(); var timer = new DispatcherTimer { Interval = TimeSpan.FromMilliseconds(wait) };
            timer.Tick += (_, _) => { timer.Stop(); frame.Continue = false; }; timer.Start(); Dispatcher.PushFrame(frame);
        }
        var stage = new Canvas { Width = 226, Height = 250, Background = Brushes.Gray, HorizontalAlignment = HorizontalAlignment.Left, VerticalAlignment = VerticalAlignment.Top };
        var window = new Window { Content = stage, Left = -9000, Top = 0, Width = 300, Height = 320, WindowStyle = WindowStyle.None, ShowActivated = false, ShowInTaskbar = false };
        var sheet = new WrapPanel { Width = 6 * 246, Background = Brushes.White };
        double Show(string name, FrameworkElement view, Color colour, bool open, double width = 200)
        {
            view.Measure(new Size(width, double.PositiveInfinity));
            double height = open ? Math.Ceiling(view.DesiredSize.Height) : 40;
            view.Clip = FilesCardView.Rounded(new Size(width, height));
            var surface = new Border { Width = width, Height = height, CornerRadius = new CornerRadius(20), Background = new SolidColorBrush(colour), Child = view };
            var shell = new Border { Background = Brushes.Black, CornerRadius = new CornerRadius(23), Padding = new Thickness(3), Child = surface };
            Canvas.SetLeft(shell, 10); Canvas.SetTop(shell, 6); stage.Children.Clear(); stage.Children.Add(shell); stage.UpdateLayout(); Pump(40);
            foreach (var part in Parts(view).Where(p => p.IsVisible && p is CardButton or FileRow or FileTile or FileType or FileDetail or MovingText or ScreenshotTile && !(p is ScreenshotTile && !open)))
            {
                var box = part.TransformToAncestor(surface).TransformBounds(new Rect(part.RenderSize));
                Check(box.Left >= 4.4 && box.Right <= width - 4.4 && box.Top >= -.5 && box.Bottom <= height - (open ? 7.4 : -.5), $"{name}: {part.GetType().Name} is inside the card ({box} in {width} × {height})");
            }
            double shown = open ? height + 12 : 58, scale = 3;
            var image = new RenderTargetBitmap((int)(226 * scale), (int)(shown * scale), 96 * scale, 96 * scale, PixelFormats.Pbgra32); image.Render(stage);
            sheet.Children.Add(new StackPanel { Margin = new Thickness(6), VerticalAlignment = VerticalAlignment.Top, Children = { new TextBlock { Text = $"{name} ({height})" }, new Image { Source = image, Width = 226, Height = shown } } });
            return height;
        }
        DownloadsCardView Download(string name, DownloadSnapshot s, bool open = false, bool privacy = false, FileMoment? landed = null, bool copied = false)
        {
            var view = new DownloadsCardView(); view.Apply(new(s, open, privacy, landed, copied), false);
            Show(name, view, FilesLook.Surface(s.Form), open); return view;
        }
        ScreenshotsCardView Shot(string name, int count, bool open = false, bool privacy = false, ScreenshotCopied copied = ScreenshotCopied.None, FileMoment? arrived = null, double tall = 1080)
        {
            var items = Enumerable.Range(0, Math.Min(3, count)).Select(i => new ScreenshotItem("t" + i, "", $"Screenshot {i}.png", 1920, (int)tall, TimeSpan.Zero)).ToArray();
            var thumbs = items.Select((item, i) => (item, i)).ToDictionary(x => x.item.Id, x => ScreenshotsModule.DemoImage(x.i));
            var view = new ScreenshotsCardView(); view.Apply(new(new(count == 1 ? ScreenshotForm.One : ScreenshotForm.Several, items, count), thumbs, open, privacy, copied, ScreenshotsModule.Surface, arrived), false);
            double height = Show(name, view, ScreenshotsModule.Surface, open);
            if (open) Check(Math.Abs(height - (count == 1 ? 210 : 182)) <= 1, $"{name}: {height} high");
            return view;
        }
        try
        {
            window.Show();
            DownloadRow zip = Row("Holiday photos.zip", 142, 8.3), exe = Row("pod setup.exe", 71, 2.2), pdf = Row("A very long lease agreement, signed.pdf", 4, .4), jpeg = Row("beach.jpeg", 3, 0, DownloadState.Paused);
            DownloadRow Done(DownloadRow r) => r with { State = DownloadState.Completed, Speed = 0 };
            Download("starting", Snap(DownloadForm.Active, Row("Holiday photos.zip", 0, 0)));
            Check(Download("fast", Snap(DownloadForm.Active, zip)).Type is { Weight: > 750, Text: "zip" }, "fast is heavy");
            Download("slow", Snap(DownloadForm.Active, pdf)); Check(Download("paused", Snap(DownloadForm.Paused, jpeg)).Type.Weight == 150, "paused is thin");
            Download("several", Snap(DownloadForm.Active, zip, exe, pdf)); Download("finished", Snap(DownloadForm.Finished, Done(zip)));
            Download("files finished", Snap(DownloadForm.Finished, Done(zip), Done(exe))); Download("hidden", Snap(DownloadForm.Active, zip), privacy: true);
            Download("no type", Snap(DownloadForm.Active, Row("LICENSE", 1, 1))); Download("long type", Snap(DownloadForm.Finished, Done(Row("movie.crx3backup", 1, 1))));
            foreach (double age in new double[] { 60, 180, 320 }) Download($"landing, {age} ms", Snap(DownloadForm.Finished, Done(zip)), landed: new(ms - age, DownloadsModule.DownloadingSurface));
            foreach (var (name, view) in new[] { ("Downloads circle", FilesSide.Downloads), ("Screenshots circle", FilesSide.Screenshots) })
            { var c = new FilesCircleView(); c.Apply(view, Snap(DownloadForm.Active, zip), false, null); Show(name, c, FilesCircleView.Colour(view, Snap(DownloadForm.Active, zip)), false, 40); }
            Download("open, one", Snap(DownloadForm.Active, zip), true); Download("open, several", Snap(DownloadForm.Active, zip, exe, pdf, jpeg), true);
            var finished = Download("open, finished", Snap(DownloadForm.Finished, Done(zip)), true); Check(finished.BoxType.Text == "zip" && finished.CopyFile.IsVisible && finished.Box.Tilts, "a file to take, or copy");
            Check(Download("open, copied", Snap(DownloadForm.Finished, Done(pdf)), true, copied: true).CopyFile.Label == "Copied", "Copied");
            Download("open, files", Snap(DownloadForm.Finished, Done(zip), Done(exe)), true); Download("open, hidden", Snap(DownloadForm.Finished, Done(zip)), true, privacy: true); Download("open, paused", Snap(DownloadForm.Paused, jpeg), true);
            Shot("one", 1); Shot("seven", 7); Shot("shot hidden", 1, privacy: true); Shot("wide strip", 1, tall: 120); Shot("arriving, 260 ms", 1, arrived: new(ms - 260));
            Shot("shot open", 1, true); Shot("seven open", 7, true); Shot("two open", 2, true); Shot("shot open, hidden", 1, true, privacy: true);
            foreach (var said in Enum.GetValues<ScreenshotCopied>().Skip(1)) Shot($"{said}", 1, true, copied: said);
            sheet.Measure(new Size(sheet.Width, double.PositiveInfinity)); sheet.Arrange(new Rect(sheet.DesiredSize)); sheet.UpdateLayout();
            var all = new RenderTargetBitmap((int)sheet.Width, (int)sheet.ActualHeight, 96, 96, PixelFormats.Pbgra32); all.Render(sheet);
            var encoder = new PngBitmapEncoder(); encoder.Frames.Add(BitmapFrame.Create(all)); using (var file = File.Create("obj/files-look.png")) encoder.Save(file);

            // What moves only asks for frames while it does.
            var mover = new DownloadsCardView(); mover.Apply(new(Snap(DownloadForm.Active, pdf), false, false), false); Show("moving", mover, Colors.White, false); Check(!mover.Type.IsDrawing && !mover.Tile.IsDrawing, "at rest");
            mover.Apply(new(Snap(DownloadForm.Active, zip), false, false), true); Check(mover.Type.IsDrawing, "the weight follows the speed"); ms += 1500; Pump(80); Check(!mover.Type.IsDrawing && !mover.Tile.IsDrawing, "then it rests");
            SettingsService.Instance.CurrentConfig.AnimationMode = AnimationMode.Off;
            mover.Apply(new(Snap(DownloadForm.Finished, Done(zip)), false, false, new(ms, Colors.White)), true); Pump(60);
            Check(!mover.Sweep.Sweeping && !mover.Tile.IsDrawing || !mover.Sweep.IsDrawing, "animations off: no sweep");
            Console.WriteLine($"Files look: {sheet.Children.Count} states inside their cards; saved to obj/files-look.png.");
        }
        finally { MotionElement.Time = realTime; window.Close(); }
    }

    private static IEnumerable<FrameworkElement> Parts(DependencyObject root)
    {
        for (int i = 0; i < VisualTreeHelper.GetChildrenCount(root); i++)
        {
            var child = VisualTreeHelper.GetChild(root, i); if (child is FrameworkElement part) yield return part;
            foreach (var deeper in Parts(child)) yield return deeper;
        }
    }
}
