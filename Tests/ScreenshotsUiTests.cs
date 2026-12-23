using System;
using System.IO;
using System.Linq;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Media;
using System.Windows.Threading;
using AgyPet;
using AgyPet.Config;
using AgyPet.Controls;
using AgyPet.Modules;
using AgyPet.Modules.Screenshots;
using AgyPet.State;

static partial class Program
{
    static void RunUiScreenshotsTest()
    {
        var app = CreateTestApp();
        ((AgyPet.Modules.Calendar.CalendarModule)ModuleRegistry.Get("calendar")!).UseServices(
            new AgyPet.Modules.Calendar.CalendarServices { Secrets = new AgyPet.Security.MemorySecretStore(), UseSystemEvents = false });
        var module = (ScreenshotsModule)ModuleRegistry.Get(ScreenshotsModule.ModuleId)!;
        module.UseServices(new ScreenshotsServices { ResolveFolder = () => Path.Combine(Path.GetTempPath(), "pod-screenshots-ui"),
            FolderExists = _ => false, CreateFolder = () => { }, UseWatcher = false, UseSystemEvents = false, OpenFolder = _ => { }, Reveal = _ => { },
            RevealMany = (_, _) => { }, SetClipboard = _ => true });
        SettingsService.Instance.ScreenshotsEnabled = true;
        SettingsService.Instance.EnableAntigravity = true;
        PetStateManager.Instance.ResetToReady();
        var window = CreateQuietPod();
        var shell = (Border)window.FindName("ShellBorder"); var card = window.GetCard(ScreenshotsModule.ModuleId)!;
        app.MainWindow = window;

        void Save(string name)
        {
            window.UpdateLayout();
            var bitmap = new System.Windows.Media.Imaging.RenderTargetBitmap((int)Math.Ceiling(window.Width), (int)Math.Ceiling(window.Height), 96, 96, PixelFormats.Pbgra32);
            var backdrop = new DrawingVisual();
            using (var drawing = backdrop.RenderOpen()) drawing.DrawRectangle(Brushes.WhiteSmoke, null, new Rect(0, 0, window.Width, window.Height));
            bitmap.Render(backdrop); bitmap.Render(window);
            double left = Math.Max(0, Canvas.GetLeft(shell) - 12);
            var crop = new Int32Rect((int)left, 0, (int)Math.Min(window.Width - left, shell.Width + 24), (int)Math.Min(window.Height, card.Height + 28));
            var encoder = new System.Windows.Media.Imaging.PngBitmapEncoder();
            encoder.Frames.Add(System.Windows.Media.Imaging.BitmapFrame.Create(new System.Windows.Media.Imaging.CroppedBitmap(bitmap, crop)));
            using var output = File.Create("obj/screenshots-" + name + ".png"); encoder.Save(output);
        }

        // Geometry straight from the Figma export, measured on a standalone view.
        var thumbs = Enumerable.Range(0, 3).ToDictionary(i => "t" + i, i => ScreenshotsModule.DemoImage(i));
        var items = Enumerable.Range(0, 3).Select(i => new ScreenshotItem("t" + i, "", "Screenshot 2026-10-21 143205 with a long tail.png", 1920, 1080, TimeSpan.Zero)).ToArray();
        var standalone = new ScreenshotsCardView();
        var holder = new Window { Content = standalone, Width = 300, Height = 400, ShowInTaskbar = false, WindowStyle = WindowStyle.None, Left = -2000 };
        holder.Show();
        standalone.Width = 200;
        standalone.Apply(new ScreenshotCardState(new ScreenshotSnapshot(ScreenshotForm.One, items[..1], 1), thumbs, true, false, ScreenshotCopied.None, ScreenshotsModule.Surface));
        standalone.Measure(new Size(200, double.PositiveInfinity)); standalone.Arrange(new Rect(0, 0, 200, standalone.DesiredSize.Height)); standalone.UpdateLayout();
        Check(Math.Abs(standalone.DesiredSize.Height - 210) < 1, $"one expanded is 200 x 210 ({standalone.DesiredSize.Height})");
        double Y(FrameworkElement e) => e.TranslatePoint(new Point(0, 0), standalone).Y;
        var preview = standalone.Tiles[0];
        Check(Math.Abs(Y(preview) - 26) < 1 && Math.Abs(preview.ActualWidth - 184) < 1 && Math.Abs(preview.ActualHeight - 120) < 1,
            $"preview 184 x 120 at y = 26 ({preview.ActualWidth} x {preview.ActualHeight} at {Y(preview)})");
        var expanded = (StackPanel)LogicalTreeHelper.GetParent(LogicalTreeHelper.GetParent(standalone.Tiles[0]));
        var files = expanded.Children.OfType<Border>().First();
        Check(Math.Abs(Y(files) - 152) < 1 && Math.Abs(files.ActualHeight - 20) < 1, $"file row 20 high at y = 152 ({files.ActualHeight} at {Y(files)})");
        var buttons = expanded.Children.OfType<Grid>().Last();
        Check(Math.Abs(Y(buttons) - 178) < 1 && buttons.Children.OfType<Button>().All(b => Math.Abs(b.ActualHeight - 24) < 1),
            "buttons 24 high at y = 178");
        Check(Descendants<TextBlock>(standalone.ShowInFolderButton).Single().Foreground is SolidColorBrush { Color: var white } && white == Colors.White,
            "the Show in folder label is white on the black button");
        string name = standalone.Names.Single();
        Check(standalone.CopyTextVisible, "Copy text button visible for one screenshot");
        Check(name.EndsWith(".png") && name.Contains('…'), $"long names keep the extension ({name})");
        Check(standalone.InfoText == "1920x1080" && standalone.NowText == "Just now", "one: header info");
        standalone.Apply(new ScreenshotCardState(new ScreenshotSnapshot(ScreenshotForm.Several, items, 7), thumbs, true, false, ScreenshotCopied.None, ScreenshotsModule.Surface));
        standalone.UpdateLayout(); standalone.InvalidateMeasure(); standalone.Measure(new Size(200, double.PositiveInfinity));
        standalone.Arrange(new Rect(0, 0, 200, standalone.DesiredSize.Height)); standalone.UpdateLayout();
        Check(Math.Abs(standalone.DesiredSize.Height - 210) < 1, $"several expanded is 210 high ({standalone.DesiredSize.Height})");
        Check(standalone.InfoText == "7 images" && !standalone.CopyTextVisible, "several: count, Copy text hidden");
        Check(Descendants<TextBlock>(standalone.Tiles[2]).Any(t => t.Text == "+4" && t.IsVisible), "+N badge on the last tile");
        holder.Close();

        var kinds = Enum.GetValues<ScreenshotsDemoKind>();
        int index = -1;
        var clock = System.Diagnostics.Stopwatch.StartNew();
        var timer = new DispatcherTimer { Interval = TimeSpan.FromMilliseconds(50) };
        timer.Tick += (_, _) =>
        {
            if (clock.Elapsed.TotalSeconds > 6) { timer.Stop(); window.Close(); return; }
            if (clock.Elapsed.TotalSeconds < .4 || window.IsAnimating) return;
            if (index >= 0 && index < kinds.Length)
            {
                var kind = kinds[index];
                if (kind is ScreenshotsDemoKind.RecentMini or ScreenshotsDemoKind.RecentMiniExpanded or ScreenshotsDemoKind.RecentMiniCollapsed or ScreenshotsDemoKind.CaptureMini)
                {
                    if (kind == ScreenshotsDemoKind.RecentMiniExpanded)
                    {
                        Check(window.AodView.IsAnyMiniExpanded, "recent mini is expanded");
                        Save("recent-mini-expanded");
                    }
                }
                else
                {
                    var view = (ScreenshotsCardView)card.ActiveView;
                    bool isExp = kind is ScreenshotsDemoKind.OneExpanded or ScreenshotsDemoKind.Expanded or ScreenshotsDemoKind.SeveralExpanded or ScreenshotsDemoKind.Privacy;
                    bool several = kind is ScreenshotsDemoKind.Several or ScreenshotsDemoKind.SeveralExpanded or ScreenshotsDemoKind.Many;
                    Check(card.Width == 200 && shell.Width == 249, $"{kind}: Large card beside Antigravity Mini ({card.Width}, {shell.Width})");
                    double height = !isExp ? 40 : 210;
                    Check(Math.Abs(card.Height - height) <= 1, $"{kind}: height {card.Height}, expected {height}");
                    Check(card.Applied.CardColor == ScreenshotsModule.Surface, "turquoise surface");
                    if (kind == ScreenshotsDemoKind.Privacy)
                    {
                        var texts = Descendants<TextBlock>(view).Where(t => t.IsVisible).Select(t => t.Text).ToArray();
                        Check(texts.Contains("Screenshot") && !texts.Any(t => t.Contains("2026") || t.Contains("1920")), "privacy hides names and dimensions");
                    }
                    Check(view.CopyTextVisible == !several, $"{kind}: Copy text shows for one screenshot only");
                    if (kind == ScreenshotsDemoKind.NoText) Check(view.Names[0] == "No text found", "no-text notice in the file row");
                    if (kind == ScreenshotsDemoKind.Many) Check(view.InfoText == "7 images", "batch count");
                    Save(kind.ToString());
                }
            }
            index++;
            if (index == kinds.Length)
            {
                module.StopDemo(); window.OpenModuleDrawer(); window.SelectDrawerModule(ScreenshotsModule.ModuleId); clock.Restart(); return;
            }
            if (index == kinds.Length + 1)
            {
                var drawer = (PodLauncherView)typeof(MainWindow).GetField("_launcherView", System.Reflection.BindingFlags.Instance | System.Reflection.BindingFlags.NonPublic)!.GetValue(window)!;
                Check(drawer.OpenCircle is { ShowsCard: false, Width: 200, Height: > 70 } && card.Visibility != Visibility.Visible, "idle Screenshots opens its home state from the drawer");
                window.CloseModuleDrawer();
                var settings = new AgyPet.Views.PodSettings.PodSettingsWindow(); settings.NavigateTo("screenshots"); settings.Show(); settings.UpdateLayout(); settings.Close();
                timer.Stop(); window.Close(); return;
            }
            module.ShowDemo(kinds[index]); clock.Restart();
        };
        timer.Start(); app.Run(window);
        Check(index == kinds.Length + 1, $"Screenshots UI sequence finished ({index})");
        Console.WriteLine("Screenshots UI: Large geometry, Figma positions, 210 height, name trimming, +N badge, privacy, Copy text, drawer and Settings page passed.");
    }
}
