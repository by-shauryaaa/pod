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
using AgyPet.Modules.CaptivePortal;
using AgyPet.State;

static partial class Program
{
    static void RunUiCaptivePortalTest()
    {
        var app = CreateTestApp();
        ((AgyPet.Modules.Calendar.CalendarModule)ModuleRegistry.Get("calendar")!).UseServices(
            new AgyPet.Modules.Calendar.CalendarServices { Secrets = new AgyPet.Security.MemorySecretStore(), UseSystemEvents = false });

        var module = (CaptivePortalModule)ModuleRegistry.Get("captiveportal")!;
        module.UseServices(new CaptivePortalServices
        {
            UseSystemEvents = false,
            UseNetworkEvents = false,
            Clock = () => TimeSpan.Zero,
            ReadNetwork = () => new NetworkSnapshot(Windows.Networking.Connectivity.NetworkConnectivityLevel.None, "", "Network", false),
            Probe = _ => System.Threading.Tasks.Task.FromResult(PortalProbeResult.Fallback()),
            OpenUri = _ => { }
        });

        SettingsService.Instance.CaptivePortalEnabled = true;
        SettingsService.Instance.EnableAntigravity = true;
        PetStateManager.Instance.ResetToReady();

        var window = CreateQuietPod();
        var shell = (Border)window.FindName("ShellBorder");
        var card = window.GetCard("captiveportal")!;
        var kinds = Enum.GetValues<CaptivePortalDemoKind>();
        int index = -1;
        var clock = System.Diagnostics.Stopwatch.StartNew();
        var timer = new DispatcherTimer { Interval = TimeSpan.FromMilliseconds(50) };

        void Save(string name)
        {
            window.UpdateLayout();
            var bitmap = new System.Windows.Media.Imaging.RenderTargetBitmap((int)Math.Ceiling(window.Width), (int)Math.Ceiling(window.Height), 96, 96, PixelFormats.Pbgra32);
            var backdrop = new DrawingVisual();
            using (var drawing = backdrop.RenderOpen()) drawing.DrawRectangle(Brushes.WhiteSmoke, null, new Rect(0, 0, window.Width, window.Height));
            bitmap.Render(backdrop);
            bitmap.Render(window);

            double left = Math.Max(0, Canvas.GetLeft(shell) - 12);
            var crop = new Int32Rect((int)left, 0, (int)Math.Min(window.Width - left, shell.Width + 24), (int)Math.Min(window.Height, card.Height + 28));
            var encoder = new System.Windows.Media.Imaging.PngBitmapEncoder();
            encoder.Frames.Add(System.Windows.Media.Imaging.BitmapFrame.Create(new System.Windows.Media.Imaging.CroppedBitmap(bitmap, crop)));

            Directory.CreateDirectory("obj");
            using var output = File.Create("obj/captiveportal-" + name + ".png");
            encoder.Save(output);
        }

        // 1. Standalone CaptivePortalCardView layout tests
        var standalone = new CaptivePortalCardView();
        standalone.Apply(PortalState.SignInNeeded, "KIET", "gateway.kiet.edu", false, false);
        standalone.Measure(new Size(150, double.PositiveInfinity));
        standalone.Arrange(new Rect(0, 0, 150, 40));
        standalone.UpdateLayout();

        Check(standalone.Width == 150, "Card view is 150 wide");
        Check(standalone.Subtitle == "KIET", "Normal subtitle displays network name");
        Check(standalone.Title == "Sign in to Wi-Fi", "Normal title displays Sign in to Wi-Fi");

        // Titles fit the 102-wide text column; button labels fit the 134 body less the style padding.
        var semiBold = new Typeface((FontFamily)app.Resources["Geist"], FontStyles.Normal, FontWeights.SemiBold, FontStretches.Normal);
        var medium = new Typeface((FontFamily)app.Resources["Geist"], FontStyles.Normal, FontWeights.Medium, FontStretches.Normal);
        double Measure(string text, Typeface type, double size, double scale) =>
            new FormattedText(text, System.Globalization.CultureInfo.InvariantCulture, FlowDirection.LeftToRight, type, size, Brushes.Black, scale).WidthIncludingTrailingWhitespace;
        foreach (double scale in new[] { 1.0, 1.25, 1.5 })
        {
            foreach (var title in new[] { "Sign in to Wi-Fi", "Signing in…", "Connected" })
                Check(Measure(title, semiBold, 12, scale) <= CaptivePortalCardView.TextColumnWidth + 0.5, $"{title} fits at {scale * 100}% DPI");
            foreach (var label in new[] { "Disconnect", "Hide" })
                Check(Measure(label, semiBold, 10, scale) <= CaptivePortalCardView.BodyWidth - 12, $"{label} button fits at {scale * 100}% DPI");
            Check(Measure("Windows sign-in page", medium, 10, scale) <= CaptivePortalCardView.BodyWidth - 12, $"Fallback host fits at {scale * 100}% DPI");
        }

        // Expanded measurement: 5 + 26 + 6 + description + 6 + 24 + 8.
        foreach (var state in new[] { PortalState.SignInNeeded, PortalState.SigningIn })
        {
            standalone.Apply(state, "KIET", "Windows sign-in page", true, false);
            standalone.Measure(new Size(150, double.PositiveInfinity));
            standalone.Arrange(new Rect(0, 0, 150, standalone.DesiredSize.Height));
            standalone.UpdateLayout();
            Check(standalone.DesiredSize.Height >= 90 && standalone.DesiredSize.Height <= 130, $"{state} expanded height is within target bounds ({standalone.DesiredSize.Height})");
        }
        Check(standalone.ExpandedTitle == "Signing in…" && standalone.DisconnectLabel == "Disconnect", "Signing in shows the full title and Disconnect");

        // Previews of the view alone on its surface, independent of where the pod window sits.
        void SaveView(string name, PortalState state, bool expanded)
        {
            var view = new CaptivePortalCardView();
            view.Apply(state, "KIET", "Windows sign-in page", expanded, false);
            var surface = new Border
            {
                Width = 150, CornerRadius = PodVisualSpec.CardCorners, Child = view,
                Background = new SolidColorBrush(state == PortalState.Connected ? CaptivePortalModule.ConnectedSurface : CaptivePortalModule.Surface)
            };
            surface.Measure(new Size(150, double.PositiveInfinity));
            double height = expanded ? surface.DesiredSize.Height : PodVisualSpec.CardHeightCollapsed;
            surface.Arrange(new Rect(0, 0, 150, height));
            surface.UpdateLayout();
            var bitmap = new System.Windows.Media.Imaging.RenderTargetBitmap(300, (int)Math.Ceiling(height * 2), 192, 192, PixelFormats.Pbgra32);
            bitmap.Render(surface);
            var encoder = new System.Windows.Media.Imaging.PngBitmapEncoder();
            encoder.Frames.Add(System.Windows.Media.Imaging.BitmapFrame.Create(bitmap));
            Directory.CreateDirectory("obj");
            using var output = File.Create("obj/captiveportal-view-" + name + ".png");
            encoder.Save(output);
        }
        SaveView("SignIn", PortalState.SignInNeeded, false);
        SaveView("SignInExpanded", PortalState.SignInNeeded, true);
        SaveView("SigningIn", PortalState.SigningIn, false);
        SaveView("SigningInExpanded", PortalState.SigningIn, true);
        SaveView("Connected", PortalState.Connected, false);

        void SaveMini(string name, AgyPet.Modules.Minis.MiniPresentation pres)
        {
            var pill = new Border
            {
                Height = PodVisualSpec.MiniHeight,
                CornerRadius = new CornerRadius(10),
                Background = new SolidColorBrush(pres.Surface),
                Padding = new Thickness(6, 0, 8, 0)
            };
            var stack = new StackPanel { Orientation = Orientation.Horizontal, VerticalAlignment = VerticalAlignment.Center };
            var iconPath = new System.Windows.Shapes.Path
            {
                Data = pres.Icon,
                Width = PodVisualSpec.MiniIconSize,
                Height = PodVisualSpec.MiniIconSize,
                Stretch = Stretch.Uniform,
                Fill = Brushes.Black,
                VerticalAlignment = VerticalAlignment.Center
            };
            var textBlock = new TextBlock
            {
                Text = pres.Text,
                FontSize = 12,
                FontWeight = FontWeights.SemiBold,
                Foreground = Brushes.Black,
                Margin = new Thickness(4, 0, 0, 0),
                VerticalAlignment = VerticalAlignment.Center
            };
            textBlock.SetResourceReference(TextBlock.FontFamilyProperty, "Geist");
            stack.Children.Add(iconPath);
            stack.Children.Add(textBlock);
            pill.Child = stack;

            pill.Measure(new Size(200, double.PositiveInfinity));
            pill.Arrange(new Rect(0, 0, pill.DesiredSize.Width, PodVisualSpec.MiniHeight));
            pill.UpdateLayout();

            int w = (int)Math.Ceiling(pill.DesiredSize.Width);
            int h = (int)Math.Ceiling(PodVisualSpec.MiniHeight);
            var bitmap = new System.Windows.Media.Imaging.RenderTargetBitmap(w * 2, h * 2, 192, 192, PixelFormats.Pbgra32);
            bitmap.Render(pill);
            var encoder = new System.Windows.Media.Imaging.PngBitmapEncoder();
            encoder.Frames.Add(System.Windows.Media.Imaging.BitmapFrame.Create(bitmap));
            Directory.CreateDirectory("obj");
            using var output = File.Create("obj/captiveportal-" + name + ".png");
            encoder.Save(output);
        }

        app.MainWindow = window;

        timer.Tick += (_, _) =>
        {
            if (clock.Elapsed.TotalSeconds > 8) { timer.Stop(); window.Close(); return; }
            if (clock.Elapsed.TotalSeconds < 0.4 || window.IsAnimating) return;

            if (index >= 0 && index < kinds.Length)
            {
                var kind = kinds[index];
                if (kind is CaptivePortalDemoKind.MiniConnected or CaptivePortalDemoKind.MiniNotConnected)
                {
                    var mini = module.Mini;
                    var pres = mini.MiniPresentation;
                    Check(pres.Visible, $"{kind}: Mini is visible");
                    if (kind == CaptivePortalDemoKind.MiniConnected)
                    {
                        Check(pres.Surface == PodVisualSpec.Malachite, "MiniConnected uses Malachite");
                        Check(pres.Icon == MaterialSymbols.Wifi, "MiniConnected uses wifi");
                        Check(pres.Text == "KIET", "MiniConnected shows KIET");
                    }
                    else
                    {
                        Check(pres.Surface == PodVisualSpec.Canary, "MiniNotConnected uses Canary");
                        Check(pres.Icon == MaterialSymbols.WifiOff, "MiniNotConnected uses wifi_off");
                        Check(pres.Text == "Not connected", "MiniNotConnected shows Not connected");
                    }
                    SaveMini(kind.ToString(), pres);
                }
                else
                {
                    var view = (CaptivePortalCardView)card.ActiveView;
                    bool expanded = kind == CaptivePortalDemoKind.SignInExpanded;

                    Check(card.Width == 150 && shell.Width == 199, $"{kind}: Medium card beside Antigravity Mini (card={card.Width}, shell={shell.Width})");

                    if (kind == CaptivePortalDemoKind.Connected)
                    {
                        Check(card.Applied.CardColor == CaptivePortalModule.ConnectedSurface, "Connected state uses green surface");
                    }
                    else
                    {
                        Check(card.Applied.CardColor == CaptivePortalModule.Surface, "Sign-in states use canary surface");
                    }

                    if (kind == CaptivePortalDemoKind.Privacy)
                    {
                        Check(view.Subtitle == "Wi-Fi", "Privacy mode shows generic Wi-Fi label");
                        Check(string.IsNullOrEmpty(view.DisplayHost), "Privacy mode hides host");
                    }

                    Save(kind.ToString());
                }
            }

            index++;
            if (index == kinds.Length)
            {
                module.ShowDemo(CaptivePortalDemoKind.SignIn);
                window.OpenModuleDrawer();
                clock.Restart();
                return;
            }

            if (index == kinds.Length + 1)
            {
                window.SelectDrawerModule("captiveportal");
                clock.Restart();
                return;
            }

            if (index == kinds.Length + 2)
            {
                var drawer = (PodLauncherView)typeof(MainWindow).GetField("_launcherView", System.Reflection.BindingFlags.Instance | System.Reflection.BindingFlags.NonPublic)!.GetValue(window)!;
                Check(drawer.AccessView is CaptivePortalCardView && drawer.OpenCircle!.Width == 150, "sign-in needed: the drawer opens the mod's own card");
                window.CloseModuleDrawer();

                var settings = new AgyPet.Views.PodSettings.PodSettingsWindow();
                settings.NavigateTo("captiveportal");
                settings.Show();
                settings.UpdateLayout();
                settings.Close();

                timer.Stop();
                window.Close();
                return;
            }

            module.ShowDemo(kinds[index]);
            clock.Restart();
        };

        try
        {
            timer.Start();
            app.Run(window);
        }
        finally
        {
            SettingsService.Instance.CaptivePortalEnabled = false;
            module.Stop();
        }

        Check(index == kinds.Length + 2, $"CaptivePortal UI sequence finished ({index})");
        Console.WriteLine("CaptivePortal UI: Medium geometry, Amber/Green surfaces, text fitting at three DPI scales, expanded layout, privacy, drawer and Settings page passed.");
    }
}
