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
using AgyPet.Modules.Downloads;
using AgyPet.State;

static partial class Program
{
    static void RunUiDownloadsTest()
    {
        var app = CreateTestApp();
        ((AgyPet.Modules.Calendar.CalendarModule)ModuleRegistry.Get("calendar")!).UseServices(
            new AgyPet.Modules.Calendar.CalendarServices { Secrets = new AgyPet.Security.MemorySecretStore(), UseSystemEvents = false });
        var module = (DownloadsModule)ModuleRegistry.Get("downloads")!;
        module.UseServices(new DownloadsServices { ResolveFolder = () => Path.Combine(Path.GetTempPath(), "pod-downloads-ui"),
            FolderExists = _ => false, UseWatcher = false, UseSystemEvents = false, UseToastRouting = false,
            ShowToast = (_, _, _, _, _) => { }, RemoveToast = _ => { }, OpenFolder = _ => { }, Reveal = _ => { } });
        SettingsService.Instance.DownloadsEnabled = true;
        SettingsService.Instance.EnableAntigravity = true;
        PetStateManager.Instance.ResetToReady();
        var window = CreateQuietPod();
        var shell = (Border)window.FindName("ShellBorder"); var card = window.GetCard("files")!;
        var kinds = Enum.GetValues<DownloadsDemoKind>();
        int index = -1;
        var clock = System.Diagnostics.Stopwatch.StartNew();
        var timer = new DispatcherTimer { Interval = TimeSpan.FromMilliseconds(50) };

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
            using var output = File.Create("obj/downloads-" + name + ".png"); encoder.Save(output);
        }

        app.MainWindow = window;
        timer.Tick += (_, _) =>
        {
            if (clock.Elapsed.TotalSeconds > 6) { timer.Stop(); window.Close(); return; }
            if (clock.Elapsed.TotalSeconds < .4 || window.IsAnimating) return;
            if (index >= 0 && index < kinds.Length)
            {
                var kind = kinds[index];
                if (kind is DownloadsDemoKind.RecentMiniCollapsed or DownloadsDemoKind.RecentMiniExpanded)
                {
                    if (kind == DownloadsDemoKind.RecentMiniExpanded)
                    {
                        Check(window.AodView.IsAnyMiniExpanded, "recent mini expanded");
                        Save("recent-mini-expanded");
                    }
                }
                else
                {
                    var view = ((FilesCardView)card.ActiveView).Downloads;
                    bool expanded = kind is DownloadsDemoKind.Expanded or DownloadsDemoKind.ExpandedMany or DownloadsDemoKind.Privacy;
                    Check(card.Width == 200 && Math.Abs(shell.Width - 249) <= 1, $"{kind}: Large card beside Antigravity Mini ({card.Width}, {shell.Width})");
                    Check(view.Tile.Shown == (kind switch { DownloadsDemoKind.Privacy => -1, DownloadsDemoKind.Paused => SystemShapes.Pause,
                        DownloadsDemoKind.Finished or DownloadsDemoKind.FinishedSeveral => SystemShapes.DownloadDone, _ => SystemShapes.Download }), $"{kind}: icon matches status ({view.Tile.Shown})");
                    if (!expanded)
                    {
                        double top = view.TitleText.TranslatePoint(new Point(0, 0), card).Y;
                        double bottom = view.DetailText.TranslatePoint(new Point(0, view.DetailText.ActualHeight), card).Y;
                        Check(top >= 4 && bottom <= 36 && Math.Abs((top + bottom) / 2 - 20) <= 1, $"{kind}: both lines sit in the middle of the card ({top}–{bottom} of 40)");
                    }
                    if (kind is DownloadsDemoKind.Finished or DownloadsDemoKind.FinishedSeveral)
                        Check(card.Applied.CardColor == DownloadsModule.FinishedSurface, "chartreuse finished surface");
                    else
                        Check(card.Applied.CardColor == DownloadsModule.DownloadingSurface, "white downloading surface");

                    if (kind == DownloadsDemoKind.Privacy)
                    {
                        Check(!view.Title.Contains("Holiday") && !view.Rows.Any(r => r.IsVisible && r.FileName.Contains("Holiday")), $"privacy hides names ({view.Title})");
                    }
                    Save(kind.ToString());
                }
            }
            index++;
            if (index == kinds.Length)
            {
                module.ShowDemo(DownloadsDemoKind.Finished); ((AgyPet.Modules.Files.FilesModule)ModuleRegistry.Get("files")!).SetHovered(true);
                window.OpenModuleDrawer();
                var pointer = (DispatcherTimer)typeof(MainWindow).GetField("_launcherPointerTimer", System.Reflection.BindingFlags.Instance | System.Reflection.BindingFlags.NonPublic)!.GetValue(window)!;
                pointer.Stop();
                card.RaiseEvent(new System.Windows.Input.MouseEventArgs(System.Windows.Input.Mouse.PrimaryDevice, 0)
                    { RoutedEvent = System.Windows.Input.Mouse.MouseLeaveEvent });
                clock.Restart(); return;
            }
            if (index == kinds.Length + 1)
            {
                if (clock.Elapsed.TotalMilliseconds < AgyPet.Controls.PodVisualSpec.PodLeaveDelayMs + 200) { index--; return; } // index was already advanced above.
                Check(module.Presentation.Visibility == CardVisibility.Normal, "leaving the card releases hover even while the drawer blocks expansion");
                module.StopDemo(); window.SelectDrawerModule("files"); clock.Restart(); return;
            }
            if (index == kinds.Length + 2)
            {
                var drawer = (PodLauncherView)typeof(MainWindow).GetField("_launcherView", System.Reflection.BindingFlags.Instance | System.Reflection.BindingFlags.NonPublic)!.GetValue(window)!;
                Check(drawer.OpenCircle is { ShowsCard: true, Width: 200, Height: > 70, OpenView: FilesDrawerView } && card.Visibility != Visibility.Visible, "idle Files opens in the drawer without activating the card");
                window.CloseModuleDrawer();
                var settings = new AgyPet.Views.PodSettings.PodSettingsWindow(); settings.NavigateTo("downloads"); settings.Show(); settings.UpdateLayout(); settings.Close();
                timer.Stop(); window.Close(); return;
            }
            module.ShowDemo(kinds[index]); clock.Restart();
        };
        timer.Start(); app.Run(window);
        Check(index == kinds.Length + 2, $"Downloads UI sequence finished ({index})");
        Console.WriteLine("Downloads UI: geometry, icons, privacy, drawer and Settings page passed.");
    }
    private static System.Collections.Generic.IEnumerable<T> Descendants<T>(DependencyObject root) where T : DependencyObject
    {
        for (int i = 0; i < VisualTreeHelper.GetChildrenCount(root); i++)
        {
            var child = VisualTreeHelper.GetChild(root, i); if (child is T typed) yield return typed;
            foreach (var descendant in Descendants<T>(child)) yield return descendant;
        }
    }
}
