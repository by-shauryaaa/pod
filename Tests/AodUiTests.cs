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
using AgyPet.Modules.Minis;
using AgyPet.Native;
using AgyPet.State;

static partial class Program
{
    static void RunUiAodTest()
    {
        var app = CreateTestApp();
        ((AgyPet.Modules.Calendar.CalendarModule)AgyPet.Modules.ModuleRegistry.Get("calendar")!).UseServices(
            new AgyPet.Modules.Calendar.CalendarServices { Secrets = new AgyPet.Security.MemorySecretStore(), UseSystemEvents = false });

        var s = SettingsService.Instance;
        s.EnableAntigravity = false;
        s.UpdateAod(a => { a.Enabled = true; a.Trigger = AodTrigger.Always; a.Minis.Clear(); a.Minis[BatteryMini.Id] = false; });
        PetStateManager.Instance.ResetToReady();

        // The longest realistic text fits the mini's text column at common display scales.
        var geist = new Typeface((FontFamily)app.Resources["Geist"], FontStyles.Normal, FontWeights.Medium, FontStretches.Normal);
        var geistSemiBold = new Typeface((FontFamily)app.Resources["Geist"], FontStyles.Normal, FontWeights.SemiBold, FontStretches.Normal);
        foreach (double scale in new[] { 1.0, 1.25, 1.5 })
        {
            string longest = DateTimeMini.Format(new DateTime(2026, 9, 30, 12, 59, 0), System.Globalization.CultureInfo.GetCultureInfo("en-US"));
            double width = new FormattedText(longest, System.Globalization.CultureInfo.InvariantCulture, FlowDirection.LeftToRight, geistSemiBold,
                PodVisualSpec.MiniFontSize, Brushes.Black, scale).WidthIncludingTrailingWhitespace;
            Check(width + 36 <= PodVisualSpec.MiniMaxWidth, $"\"{longest}\" text width + 36 <= 200 at {scale * 100}% ({width + 36:0.0} <= 200)");

            foreach (string title in new[] { "Capture", "Recent Screenshots", "Recent Downloads" })
            {
                double textWidth = new FormattedText(title, System.Globalization.CultureInfo.InvariantCulture, FlowDirection.LeftToRight, geistSemiBold,
                    PodVisualSpec.MiniFontSize, Brushes.Black, scale).WidthIncludingTrailingWhitespace;
                double miniWidth = PodVisualSpec.MiniPaddingX * 2 + PodVisualSpec.MiniIconSize + PodVisualSpec.MiniIconGap + textWidth;
                Check(miniWidth <= PodVisualSpec.MiniMaxWidth, $"{title} fits within 200 DIP at {scale * 100}% ({miniWidth:0.0})");
            }
        }

        var window = CreateQuietPod();
        var aod = window.AodView;
        int step = 0;
        var clock = System.Diagnostics.Stopwatch.StartNew();
        var timer = new DispatcherTimer { Interval = TimeSpan.FromMilliseconds(50) };

        void Save(string name)
        {
            window.UpdateLayout();
            var bitmap = new System.Windows.Media.Imaging.RenderTargetBitmap((int)Math.Ceiling(window.Width * 2), (int)Math.Ceiling(window.Height * 2), 192, 192, PixelFormats.Pbgra32);
            var backdrop = new DrawingVisual();
            using (var drawing = backdrop.RenderOpen()) drawing.DrawRectangle(Brushes.WhiteSmoke, null, new Rect(0, 0, window.Width, window.Height));
            bitmap.Render(backdrop);
            bitmap.Render(window);
            double left = Math.Max(0, Canvas.GetLeft(aod) - 12);
            var crop = new Int32Rect((int)(left * 2), 0, (int)(Math.Min(window.Width - left, aod.Width + 24) * 2), 120);
            var encoder = new System.Windows.Media.Imaging.PngBitmapEncoder();
            encoder.Frames.Add(System.Windows.Media.Imaging.BitmapFrame.Create(new System.Windows.Media.Imaging.CroppedBitmap(bitmap, crop)));
            Directory.CreateDirectory("obj");
            using var output = File.Create("obj/aod-" + name + ".png");
            encoder.Save(output);
        }

        void Next() { step++; clock.Restart(); }

        timer.Tick += (_, _) =>
        {
            if (clock.Elapsed.TotalSeconds > 6) { timer.Stop(); window.Close(); return; }
            if (clock.Elapsed.TotalSeconds < 0.5 || window.IsAnimating) return;
            switch (step)
            {
                case 0:
                    window.RefreshAod();
                    Next();
                    break;
                case 1:
                    Check(window.IsAodShowing && aod.Visibility == Visibility.Visible && aod.Opacity > 0.99, "AOD shows with nothing else");
                    Check(aod.ActualHeight == 32, $"AOD shell height is 32 ({aod.ActualHeight})");
                    var mini = aod.Minis.Single();
                    Check(mini.ActualWidth <= 200 && mini.ActualHeight == 26 && mini.Provider.MiniId == DateTimeMini.Id, $"dynamic Date & time mini ({mini.ActualWidth}×{mini.ActualHeight})");
                    Check(Math.Abs(aod.ActualWidth - (mini.ActualWidth + 54)) <= 2, $"shell width is mini width + 54 ({aod.ActualWidth} vs {mini.ActualWidth + 54})");
                    Check(mini.Text == DateTimeMini.Format(DateTime.Now, System.Globalization.CultureInfo.CurrentCulture), "shows the current date and time");
                    Check(window.Visibility == Visibility.Visible, "pod window shown for the AOD");
                    // expand_content 8 from the left, then 3, the mini, 3, more_horiz, 8 from the right; both 16 × 16
                    // and centred (each within a pixel of layout rounding).
                    var more = aod.MoreButton;
                    var expand = aod.ExpandButton;
                    var moreAt = more.TranslatePoint(new Point(0, 0), aod);
                    var expandAt = expand.TranslatePoint(new Point(0, 0), aod);
                    var miniAt = mini.TranslatePoint(new Point(0, 0), aod);
                    Check(more.ActualWidth == 16 && more.ActualHeight == 16 && expand.ActualWidth == 16 && expand.ActualHeight == 16,
                        $"shell buttons are 16×16 ({expand.ActualWidth}×{expand.ActualHeight}, {more.ActualWidth}×{more.ActualHeight})");
                    Check(Math.Abs(expandAt.X - 8) < 1 && Math.Abs(miniAt.X - 27) < 1 && Math.Abs(expandAt.Y - 8) < 1,
                        $"expand button sits at the far left, before the mini ({expandAt.X:0.#},{expandAt.Y:0.#}; mini at {miniAt.X:0.#})");
                    Check(Math.Abs(moreAt.X - (miniAt.X + mini.ActualWidth + 3)) < 1 && Math.Abs(aod.ActualWidth - (moreAt.X + 16) - 8) < 1 && Math.Abs(moreAt.Y - 8) < 1,
                        $"more button sits at the far right ({moreAt.X:0.#},{moreAt.Y:0.#} in a {aod.ActualWidth:0.#} shell; mini {miniAt.X:0.##}+{mini.ActualWidth:0.##}; expand {expandAt.X:0.##})");
                    Save("datetime");

                    // The Edge light mini: grey while off, lit while on; clicking it turns the light on and off.
                    s.UpdateAod(a => a.Minis[EdgeLightMini.Id] = true);
                    window.Dispatcher.Invoke(() => { }, DispatcherPriority.Background);
                    window.RefreshAod();
                    var lightMini = aod.Minis.Single(m => m.Provider.MiniId == EdgeLightMini.Id);
                    Check(!window.IsEdgeLightShowing && lightMini.Provider.MiniPresentation.Surface == EdgeLightMini.OffSurface, "Edge light mini starts grey");
                    Save("edgelight-off");
                    lightMini.Provider.OnMiniClicked();
                    window.RefreshAod();
                    Check(window.IsEdgeLightShowing && ((EdgeLightMini)lightMini.Provider).IsLightOn, "clicking the mini turns the light on");
                    Check(lightMini.Provider.MiniPresentation.Surface == s.EdgeLight.Color, "the mini lights up in the light's colour");
                    Save("edgelight-on");
                    lightMini.Provider.OnMiniClicked();
                    Check(!window.IsEdgeLightShowing && !((EdgeLightMini)lightMini.Provider).IsLightOn, "clicking again turns it off");
                    s.UpdateAod(a => a.Minis[EdgeLightMini.Id] = false);
                    window.Dispatcher.Invoke(() => { }, DispatcherPriority.Background);
                    window.RefreshAod();

                    // The expand button opens the full-screen clock (one at a time).
                    expand.RaiseEvent(new RoutedEventArgs(System.Windows.Controls.Primitives.ButtonBase.ClickEvent));
                    var clock = window.ClockFullscreen;
                    Check(clock != null && clock.IsVisible, "expand button opens the full-screen clock");
                    expand.RaiseEvent(new RoutedEventArgs(System.Windows.Controls.Primitives.ButtonBase.ClickEvent));
                    Check(ReferenceEquals(window.ClockFullscreen, clock), "a second click reuses the same clock window");
                    clock!.Close();
                    Check(window.ClockFullscreen == null, "closing the clock clears it");

                    // Clicking it swaps the AOD for the All modules drawer (needs an enabled card module).
                    s.UpdatePomodoro(p => p.Enabled = true);
                    window.Dispatcher.Invoke(() => { }, DispatcherPriority.Background);
                    more.RaiseEvent(new RoutedEventArgs(System.Windows.Controls.Primitives.ButtonBase.ClickEvent));
                    window.RefreshAod();
                    Check(window.IsModuleDrawerOpen && !window.IsAodShowing, "more button opens the drawer in place of the AOD");
                    window.CloseModuleDrawer();
                    s.UpdatePomodoro(p => p.Enabled = false);
                    window.Dispatcher.Invoke(() => { }, DispatcherPriority.Background);
                    window.RefreshAod();
                    Check(window.IsAodShowing, "AOD comes back after the drawer closes");

                    BatteryStatus.Reader = () => new BatteryReading(true, 100, true, true, null, TimeSpan.FromHours(1) + TimeSpan.FromMinutes(20));
                    s.UpdateAod(a => { a.Minis[BatteryMini.Id] = true; a.Minis[DateTimeMini.Id] = true; });
                    window.Dispatcher.Invoke(() => { }, DispatcherPriority.Background);
                    window.RefreshAod();
                    Check(aod.MiniCount == 2, "Date & time and Battery minis both shown");
                    var bMini = aod.Minis.FirstOrDefault(m => m.Provider.MiniId == BatteryMini.Id);
                    Check(bMini != null && bMini.ActualWidth <= 200, $"Battery mini fits within 200 DIP ({bMini?.ActualWidth})");
                    Check(bMini!.Text == "100%" && bMini.SecondaryText == "1 h 20 min to full", $"Battery text correct ({bMini.Text} {bMini.SecondaryText})");
                    Check(bMini.Background is SolidColorBrush bBrush && bBrush.Color == PodVisualSpec.Malachite, "Battery surface is Malachite while charging");
                    Save("battery");
                    s.UpdateAod(a => a.Minis[BatteryMini.Id] = false);
                    window.Dispatcher.Invoke(() => { }, DispatcherPriority.Background);
                    window.RefreshAod();

                    s.EnableAntigravity = true;
                    PetStateManager.Instance.ShowWorkingCollapsedDemo();
                    Next();
                    break;
                case 2:
                    Check(!window.IsAodShowing && aod.Visibility == Visibility.Collapsed, "a card takes over from the AOD");
                    // Touching the top centre swaps the card out for the AOD until the peek ends.
                    var agCard = window.GetCard("antigravity")!;
                    window.TouchTopEdge();
                    window.RefreshAod();
                    Check(window.IsAodShowing, "a top-edge touch shows the AOD over a card");
                    Check(agCard.Opacity == 0, "the card hides at once while the AOD is over it"); // hit-testing is off for the whole test window
                    window.Aod.EndPeek();
                    window.RefreshAod();
                    Check(!window.IsAodShowing && agCard.Opacity == 1, "the card comes back when the peek ends");
                    s.UpdateAod(a => a.OverCards = false);
                    window.TouchTopEdge();
                    window.RefreshAod();
                    Check(!window.IsAodShowing && agCard.Opacity == 1, "with the setting off a touch leaves the card alone");
                    s.UpdateAod(a => a.OverCards = true);
                    PetStateManager.Instance.ShowApprovalDemo();
                    window.Dispatcher.Invoke(() => { }, DispatcherPriority.Background);
                    window.TouchTopEdge();
                    window.RefreshAod();
                    Check(!window.IsAodShowing, "an approval is never covered by the AOD");
                    s.EnableAntigravity = false;
                    PetStateManager.Instance.ResetToReady();
                    window.RefreshAod();
                    Next();
                    break;
                case 3:
                    window.RefreshAod();
                    Check(window.IsAodShowing, "AOD returns when the card goes");
                    // Opacity, burn-in and pause act on the real pod.
                    s.UpdateAod(a => a.Opacity = 60);
                    window.Dispatcher.Invoke(() => { }, DispatcherPriority.Background);
                    Check(Math.Abs(aod.Opacity - 0.6) < 0.02, $"AOD opacity follows the setting (got {aod.Opacity:0.00})");
                    s.UpdateAod(a => a.Opacity = 100);
                    window.Dispatcher.Invoke(() => { }, DispatcherPriority.Background);
                    window.StepBurnIn();
                    Check(window.BurnInOffset != default, "burn-in protection shifts the AOD");
                    PodPause.PauseIndefinitely();
                    window.RefreshAod(); // the app's pause handler does this; the test window skips Loaded
                    Check(window.IsPodHidden() && window.Visibility != Visibility.Visible, "Pause the pod hides it");
                    PodPause.Resume();
                    window.RefreshAod();
                    Check(!window.IsPodHidden() && window.Visibility == Visibility.Visible, "resuming shows it again");
                    s.UpdateAod(a => a.Trigger = AodTrigger.TrayIcon);
                    Next();
                    break;
                case 4:
                    Check(!window.IsAodShowing, "tray trigger hides it until clicked");
                    window.Aod.TogglePeek();
                    Next();
                    break;
                case 5:
                    Check(window.IsAodShowing && aod.Opacity > 0.99, "tray click floats it down");
                    window.Aod.TogglePeek();
                    Next();
                    break;
                case 6:
                    Check(!window.IsAodShowing && window.Visibility != Visibility.Visible, "second click hides the AOD and the pod");
                    s.UpdateAod(a => { a.Trigger = AodTrigger.Always; a.Minis[DateTimeMini.Id] = false; a.Minis[BatteryMini.Id] = false; });
                    Next();
                    break;
                case 7:
                    Check(!window.IsAodShowing && aod.MiniCount == 0, "no enabled minis, no AOD");
                    s.UpdateAod(a => { a.Minis.Clear(); a.Minis[BatteryMini.Id] = false; });
                    Next();
                    break;
                case 8:
                    Check(window.IsAodShowing, "mini switched back on");
                    s.AodEnabled = false;
                    var settings = new AgyPet.Views.SettingsWindow();
                    settings.NavigateTo("aod");
                    settings.Show(); settings.UpdateLayout();
                    Check(settings.AodEnableSwitch.IsChecked == false && !settings.AodOptionsEnabled, "options greyed out while AOD is off");
                    Check(settings.AodMiniSwitches.Count() == MiniRegistry.Providers.Count && settings.AodMiniSwitches.First().IsChecked == true, "minis listed, Date & time on");
                    Check(settings.AodTriggerBox.Items.Count == 3 && settings.AodTriggerBox.SelectedIndex == 0, "three triggers, Always selected");
                    s.AodEnabled = true;
                    settings.Dispatcher.Invoke(() => { }, DispatcherPriority.Background);
                    Check(settings.AodOptionsEnabled, "options enabled with AOD on");
                    settings.AodTriggerBox.SelectedIndex = 2;
                    Check(s.Aod.Trigger == AodTrigger.TopCentre, "choosing a trigger saves it");

                    // Gear button appears for minis with options (DateTimeMini & BatteryMini have options)
                    var dtGear = settings.GetMiniGearButton(DateTimeMini.Id);
                    Check(dtGear != null, "gear button exists for Date & time mini");
                    var battGear = settings.GetMiniGearButton(BatteryMini.Id);
                    Check(battGear != null, "gear button exists for Battery mini");
                    var noOptMini = MiniRegistry.Providers.FirstOrDefault(p => p.MiniOptions.Count == 0);
                    if (noOptMini != null)
                        Check(settings.GetMiniGearButton(noOptMini.MiniId) == null, "no gear for mini without options");

                    // Panel opens and closes on gear click (§9.3)
                    Check(settings.ActiveMiniOptionsPanel == null, "panel initially closed");
                    dtGear!.RaiseEvent(new RoutedEventArgs(System.Windows.Controls.Primitives.ButtonBase.ClickEvent));
                    settings.Dispatcher.Invoke(() => { }, DispatcherPriority.Background);
                    Check(settings.ActiveMiniOptionsPanel != null, "panel opened on gear click");
                    Check(settings.ExpandedMiniOptionsId == DateTimeMini.Id, "expanded mini is datetime");

                    // Preview MiniView updates when an option changes
                    var preview = settings.ActiveMiniOptionsPreview;
                    Check(preview != null, "preview MiniView rendered on black shell");
                    string initialPreviewText = preview!.Text;

                    var combos = settings.ActiveMiniOptionsPanel!.Children.OfType<Border>()
                        .Select(b => b.Child as Grid)
                        .Where(g => g != null)
                        .SelectMany(g => g!.Children.OfType<ComboBox>())
                        .ToList();
                    var dateFormatCombo = combos.FirstOrDefault();
                    Check(dateFormatCombo != null, "dateFormat combo box found");
                    dateFormatCombo!.SelectedIndex = 4; // "dddd"
                    settings.Dispatcher.Invoke(() => { }, DispatcherPriority.Background);
                    Check(preview.Text != initialPreviewText, $"preview text updated ({initialPreviewText} -> {preview.Text})");

                    // Click gear again to close
                    dtGear = settings.GetMiniGearButton(DateTimeMini.Id);
                    dtGear!.RaiseEvent(new RoutedEventArgs(System.Windows.Controls.Primitives.ButtonBase.ClickEvent));
                    settings.Dispatcher.Invoke(() => { }, DispatcherPriority.Background);
                    Check(settings.ActiveMiniOptionsPanel == null, "panel closed on second gear click");

                    settings.Close();
                    timer.Stop();
                    window.Close();
                    step = 99;
                    return;
            }
        };

        timer.Start();
        app.Run(window);
        Check(step == 99, $"AOD UI sequence finished (stopped at step {step})");
        Console.WriteLine("AOD UI: text fit at three scales, 200×32 shell with one 146×26 Date & time mini between the expand button (full-screen clock) and the more button (drawer), card takeover and return, AOD over a card on a top-edge touch, tray peek, mini switch, Settings page greying, triggers and minis passed.");
    }
}
