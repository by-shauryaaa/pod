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
        var shell = (Border)window.FindName("ShellBorder"); var card = window.GetCard("files")!;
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

        var files = (AgyPet.Modules.Files.FilesModule)ModuleRegistry.Get("files")!;
        var downloads = files.Downloads;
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
                    var view = ((FilesCardView)card.ActiveView).Screenshots;
                    bool isExp = kind is ScreenshotsDemoKind.OneExpanded or ScreenshotsDemoKind.Expanded or ScreenshotsDemoKind.SeveralExpanded or ScreenshotsDemoKind.Privacy;
                    bool several = kind is ScreenshotsDemoKind.Several or ScreenshotsDemoKind.SeveralExpanded or ScreenshotsDemoKind.Many;
                    Check(card.Width == 200 && shell.Width == 249, $"{kind}: Large card beside Antigravity Mini ({card.Width}, {shell.Width})");
                    double height = !isExp ? 40 : several ? 182 : 210;
                    Check(Math.Abs(card.Height - height) <= 1, $"{kind}: height {card.Height}, expected {height}");
                    Check(card.Applied.CardColor == ScreenshotsModule.Surface, "turquoise surface");
                    if (kind == ScreenshotsDemoKind.Privacy)
                    {
                        Check(view.Title == "Screenshot" && view.Detail == "Hidden" && view.InfoText == "", "privacy hides names and dimensions");
                    }
                    Check(view.CopyTextVisible == !several, $"{kind}: Copy text shows for one screenshot only");
                    if (kind == ScreenshotsDemoKind.NoText) Check(view.CopyText.Label == "No text found", "no-text notice on the button");
                    if (kind == ScreenshotsDemoKind.Many) Check(view.InfoText == "7 images", "batch count");
                    Save(kind.ToString());
                }
            }
            index++;
            if (index == kinds.Length)
            {
                module.StopDemo(); window.OpenModuleDrawer(); window.SelectDrawerModule("files"); clock.Restart(); return;
            }
            if (index == kinds.Length + 1)
            {
                var drawer = (PodLauncherView)typeof(MainWindow).GetField("_launcherView", System.Reflection.BindingFlags.Instance | System.Reflection.BindingFlags.NonPublic)!.GetValue(window)!;
                Check(drawer.OpenCircle is { ShowsCard: true, Width: 200, Height: > 70, OpenView: FilesDrawerView } && card.Visibility != Visibility.Visible, "idle Files opens from the drawer");
                window.CloseModuleDrawer();
                var settings = new AgyPet.Views.PodSettings.PodSettingsWindow(); settings.NavigateTo("screenshots"); settings.Show(); settings.UpdateLayout(); settings.Close();
                window.AodView.CollapseExpanded(); // Cards wait while a pill is open.
                downloads.ShowDemo(AgyPet.Modules.Downloads.DownloadsDemoKind.Single); module.ShowDemo(ScreenshotsDemoKind.One); clock.Restart(); return;
            }
            if (index == kinds.Length + 2)
            {
                if (clock.Elapsed.TotalSeconds < 1.5) { index--; return; } // The drawer closes first; index was already advanced above.
                // A download and a screenshot at once: one card, and the other as a circle beside it.
                var circle = window.GetCard("files-circle")!;
                Check(((FilesCardView)card.ActiveView).Side == AgyPet.Modules.Files.FilesSide.Screenshots && card.Width == 200 && circle is { Width: 40, Height: 40, IsVisible: true }, $"the screenshot in front, the download as a circle ({files.Presentation}; {card.Applied}; {card.Width}, {circle.Width} × {circle.Height})");
                double gap = circle.TranslatePoint(new Point(), shell).X - card.TranslatePoint(new Point(), shell).X - 200;
                Check(gap is >= 2 and <= 4, $"right beside each other ({gap})");
                Save("both"); files.Swap(); clock.Restart(); return;
            }
            if (index == kinds.Length + 3)
            {
                Check(((FilesCardView)card.ActiveView).Side == AgyPet.Modules.Files.FilesSide.Downloads && card.Applied.CardColor == AgyPet.Modules.Downloads.DownloadsModule.DownloadingSurface, "a click on the circle swaps them");
                Save("both-swapped"); downloads.StopDemo(); module.StopDemo();
                timer.Stop(); window.Close(); return;
            }
            module.ShowDemo(kinds[index]); clock.Restart();
        };
        timer.Start(); app.Run(window);
        Check(index == kinds.Length + 3, $"Screenshots UI sequence finished ({index})");
        Console.WriteLine("Screenshots UI: geometry, privacy, Copy text, drawer and Settings page passed.");
    }
}
