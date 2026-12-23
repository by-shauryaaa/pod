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
        var shell = (Border)window.FindName("ShellBorder"); var card = window.GetCard("downloads")!;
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

        var standalone = new DownloadsCardView();
        var one = new DownloadRow("x", "", "really-long-invoice-file-name.pdf.exe", 1010L * 1024 * 1024, 999L * 1024, DownloadState.Active, null, null);
        var sizing = new DownloadSnapshot(new[] { one }, DownloadForm.Active, one.Bytes, one.Speed, 11);
        standalone.Apply(sizing, false, false); standalone.Measure(new Size(150, double.PositiveInfinity)); standalone.Arrange(new Rect(0, 0, 150, 40)); standalone.UpdateLayout();
        Check(standalone.Title.EndsWith(".exe") && standalone.Title.Contains('…'), "normal title keeps extension");
        var textProbe = new TextBlock(); textProbe.SetResourceReference(FrameworkElement.StyleProperty, "PodBodyTextStyle");
        app.MainWindow = window;
        string trimmed = standalone.MiddleEllipsis(one.DisplayName, 102, textProbe);
        Check(standalone.MiddleEllipsis("Madvillain - All Caps (Official Audio).mp3", 90, textProbe) is var song && !song.Contains(" …") && !song.Contains("-…"), $"no loose space or dash before the ellipsis ({song})");
        Check(trimmed.EndsWith(".exe") && trimmed.Contains('…'), "middle ellipsis retains the true extension");
        standalone.Apply(sizing with { Rows = Enumerable.Range(0, 4).Select(i => one with { Id = i.ToString() }).ToArray() }, true, false);
        standalone.Measure(new Size(150, double.PositiveInfinity));
        Check(standalone.DesiredSize.Height > 40, "expanded card measures taller than collapsed");
        foreach (double scale in new[] { 1.0, 1.25, 1.5 })
        {
            var type = new Typeface((FontFamily)app.Resources["Geist"], FontStyles.Normal, FontWeights.SemiBold, FontStretches.Normal);
            foreach (string value in new[] { "0.99 GB", "999 KB/s", "Starting", "Paused", "78.6 MB  9.9 MB/s" })
            {
                double size = 10;
                var measured = new FormattedText(value, System.Globalization.CultureInfo.InvariantCulture, FlowDirection.LeftToRight, type, size, Brushes.Black, scale);
                Check(measured.WidthIncludingTrailingWhitespace <= 102, $"{value} fits in 102 at {scale * 100}% DPI ({measured.WidthIncludingTrailingWhitespace})");
            }
        }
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
                    var view = (DownloadsCardView)card.ActiveView;
                    bool expanded = kind is DownloadsDemoKind.Expanded or DownloadsDemoKind.ExpandedMany or DownloadsDemoKind.Privacy;
                    Check(card.Width == 150 && Math.Abs(shell.Width - 199) <= 1, $"{kind}: Medium card beside Antigravity Mini ({card.Width}, {shell.Width})");
                    Check(view.NormalIcon == (kind is DownloadsDemoKind.Finished or DownloadsDemoKind.FinishedSeveral ? MaterialSymbols.DownloadDone : MaterialSymbols.ArrowDownward), "icon matches status");
                    if (!expanded)
                    {
                        double top = view.NormalTitleText.TranslatePoint(new Point(0, 0), card).Y;
                        double bottom = view.NormalSubtitleText.TranslatePoint(new Point(0, view.NormalSubtitleText.ActualHeight), card).Y;
                        Check(top >= 4 && bottom <= 36 && Math.Abs((top + bottom) / 2 - 20) <= 1, $"{kind}: both lines sit in the middle of the card ({top}–{bottom} of 40)");
                    }
                    if (kind is DownloadsDemoKind.Finished or DownloadsDemoKind.FinishedSeveral)
                        Check(card.Applied.CardColor == DownloadsModule.FinishedSurface, "chartreuse finished surface");
                    else
                        Check(card.Applied.CardColor == DownloadsModule.DownloadingSurface, "white downloading surface");

                    if (kind == DownloadsDemoKind.Privacy)
                    {
                        Check(view.Title == "Downloading" || view.Title == "Download finished", "privacy hides names");
                    }
                    Save(kind.ToString());
                }
            }
            index++;
            if (index == kinds.Length)
            {
                module.ShowDemo(DownloadsDemoKind.Finished); module.SetHovered(true);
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
                module.StopDemo(); window.SelectDrawerModule("downloads"); clock.Restart(); return;
            }
            if (index == kinds.Length + 2)
            {
                var drawer = (PodLauncherView)typeof(MainWindow).GetField("_launcherView", System.Reflection.BindingFlags.Instance | System.Reflection.BindingFlags.NonPublic)!.GetValue(window)!;
                Check(drawer.OpenCircle is { ShowsCard: false, Width: 200, Height: > 70 } && card.Visibility != Visibility.Visible, "idle Downloads opens its home state without activating the card");
                window.CloseModuleDrawer();
                var settings = new AgyPet.Views.PodSettings.PodSettingsWindow(); settings.NavigateTo("downloads"); settings.Show(); settings.UpdateLayout(); settings.Close();
                timer.Stop(); window.Close(); return;
            }
            module.ShowDemo(kinds[index]); clock.Restart();
        };
        timer.Start(); app.Run(window);
        Check(index == kinds.Length + 2, $"Downloads UI sequence finished ({index})");
        Console.WriteLine("Downloads UI: Medium geometry, icons, text at three DPI scales, extension-preserving names, privacy, drawer and Settings page passed.");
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
