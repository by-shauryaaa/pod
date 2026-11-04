using System;
using System.IO;
using System.Linq;
using System.Threading.Tasks;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Media;
using System.Windows.Threading;
using AgyPet;
using AgyPet.Config;
using AgyPet.Controls;
using AgyPet.Modules;
using AgyPet.Modules.Music;
using AgyPet.Modules.Scrobbler;
using AgyPet.State;

static partial class Program
{
    // dotnet run --project Tests -- --ui-scrobbler: the flash in the real pod window, previews in obj/scrobbler-*.png.
    static void RunUiScrobblerTest()
    {
        var app = CreateTestApp();
        ((AgyPet.Modules.Calendar.CalendarModule)ModuleRegistry.Get("calendar")!).UseServices(
            new AgyPet.Modules.Calendar.CalendarServices { Secrets = new AgyPet.Security.MemorySecretStore(), UseSystemEvents = false });
        var module = (ScrobblerModule)ModuleRegistry.Get(ScrobblerModule.ModuleId)!;
        var secrets = new AgyPet.Security.MemorySecretStore();
        module.UseServices(new ScrobblerServices { Secrets = secrets, UseSystemEvents = false,
            CreateSource = _ => Task.FromResult<IMediaSource?>(null), Http = new System.Net.Http.HttpClient(new ApprovingLastFm()),
            OpenBrowser = _ => { }, Delay = (_, _) => Task.CompletedTask });
        SettingsService.Instance.ScrobblerEnabled = true;
        SettingsService.Instance.EnableAntigravity = true;
        PetStateManager.Instance.ResetToReady();
        var window = CreateQuietPod();
        module.Start(); // the quiet pod skips Loaded, which starts the modules
        var shell = (Border)window.FindName("ShellBorder"); var card = window.GetCard(ScrobblerModule.ModuleId)!;
        var clock = System.Diagnostics.Stopwatch.StartNew();
        var timer = new DispatcherTimer { Interval = TimeSpan.FromMilliseconds(50) };
        int step = 0;
        AgyPet.Views.SettingsWindow? settings = null;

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
            using var output = File.Create("obj/scrobbler-" + name + ".png"); encoder.Save(output);
        }

        void SaveSettings(Window target, string name)
        {
            target.UpdateLayout();
            var bitmap = new System.Windows.Media.Imaging.RenderTargetBitmap((int)target.ActualWidth, (int)target.ActualHeight, 96, 96, PixelFormats.Pbgra32);
            bitmap.Render(target);
            var encoder = new System.Windows.Media.Imaging.PngBitmapEncoder();
            encoder.Frames.Add(System.Windows.Media.Imaging.BitmapFrame.Create(bitmap));
            using var output = File.Create("obj/scrobbler-" + name + ".png"); encoder.Save(output);
        }

        void CheckFlash(string name, string title)
        {
            var view = (ScrobbleFlashView)card.ActiveView;
            Check(card.Width == 150 && Math.Abs(card.Height - 40) <= 1, $"{name}: Medium 150 × 40 card ({card.Width} × {card.Height})");
            Check(shell.Width == 40 + 3 + 150 + 6, $"{name}: beside Antigravity's Mini ({shell.Width})");
            Check(view.Title == title, $"{name}: title");
            var texts = Descendants<TextBlock>(view).ToArray();
            Check(texts.Length == 2 && texts[0].Text == "Scrobbled" && texts.All(t => t.ActualWidth <= 134.5), $"{name}: two lines inside the 134 DIP column");
            Check(!Descendants<System.Windows.Shapes.Path>(view).Any() && !Descendants<Image>(view).Any(), $"{name}: no icon or logo");
            Check(card.Applied.CardColor == ScrobblerModule.Surface, $"{name}: neutral surface");
        }

        timer.Tick += (_, _) =>
        {
            if (clock.Elapsed.TotalSeconds > 8) { timer.Stop(); window.Close(); return; }
            if (clock.Elapsed.TotalSeconds < .4 || window.IsAnimating) return;
            switch (step)
            {
                case 0:
                    Check(card.Visibility != Visibility.Visible && module.Presentation.Visibility == CardVisibility.Hidden, "hidden until something is scrobbled");
                    module.ShowDemo("Hoppípolla", "Sigur Rós");
                    break;
                case 1:
                    CheckFlash("flash", "Hoppípolla");
                    Save("flash");
                    module.ShowDemo("A Very Long Song Title That Cannot Possibly Fit In The Medium Card", "Artist");
                    break;
                case 2:
                    CheckFlash("long", "A Very Long Song Title That Cannot Possibly Fit In The Medium Card");
                    Save("long");
                    break;
                case 3:
                    // The 2 s flash has run out by now (each step waits at least 0.4 s plus the morphs).
                    if (module.Presentation.Visibility != CardVisibility.Hidden) return;
                    window.OpenModuleDrawer();
                    var launcher = (PodLauncherController)typeof(MainWindow).GetField("_launcher", System.Reflection.BindingFlags.Instance | System.Reflection.BindingFlags.NonPublic)!.GetValue(window)!;
                    Check(!launcher.EnabledModules.Any(m => m.Id == ScrobblerModule.ModuleId), "not in the drawer");
                    window.CloseModuleDrawer();
                    // Settings page: not connected → validation → connect → connected → disconnect.
                    settings = new AgyPet.Views.SettingsWindow(); settings.NavigateTo("scrobbler"); settings.Show(); settings.UpdateLayout();
                    Check(!settings.ScrobblerShowsConnected && settings.ScrobblerKeyBox.IsVisible, "setup shown while not connected");
                    settings.ScrobblerKeyBox.Text = "not a key";
                    settings.ScrobblerConnectClick();
                    Check(settings.ScrobblerMessage.Contains("32 characters"), "pasted key validated");
                    SaveSettings(settings, "settings-setup");
                    settings.ScrobblerKeyBox.Text = " 0123456789abcdef0123456789abcdef ";
                    settings.ScrobblerSecretBox.Password = "fedcba9876543210fedcba9876543210";
                    settings.ScrobblerConnectClick();
                    break;
                case 4:
                    if (!settings!.ScrobblerShowsConnected) return;
                    Check(module.Username == "listener" && settings.ScrobblerMessage == "" && settings.ScrobblerSecretBox.Password == "", "connected, secret box cleared");
                    Check(AgyPet.Modules.Scrobbler.LastFm.LastFmCredentials.LoadSession(secrets) != null, "session stored");
                    var texts = Descendants<TextBlock>(settings).Select(t => t.Text).ToArray();
                    Check(texts.Contains("Connected as @listener") && texts.Any(t => t.StartsWith("When connected, the title")), "account and privacy lines");
                    Check(texts.Contains("Scrobbler") && texts.Contains("Scrobbler States"), "Modules card and Demo section");
                    Check(module.State == ScrobblerState.Unavailable && texts.Contains("Media sessions are unavailable"), "status line follows the module");
                    SaveSettings(settings, "settings-connected");
                    module.Disconnect(forgetKey: true);
                    settings.NavigateTo("scrobbler"); settings.UpdateLayout();
                    Check(!settings.ScrobblerShowsConnected && secrets.List("agPod/").Count == 0, "disconnect forgets everything");
                    settings.Close();
                    timer.Stop(); window.Close(); return;
            }
            step++; clock.Restart();
        };
        timer.Start(); app.Run(window);
        module.Stop();
        Check(step == 4, $"Scrobbler UI sequence finished ({step})");
        Console.WriteLine("Scrobbler UI: hidden at rest, Medium flash geometry beside Antigravity, text column, no icon, long title, hide after 2 s, drawer exclusion "
            + "and the Settings page (validation, connect, connected view, disconnect) passed.");
    }

    // Approves at once: a token, then a session.
    sealed class ApprovingLastFm : System.Net.Http.HttpMessageHandler
    {
        protected override async Task<System.Net.Http.HttpResponseMessage> SendAsync(System.Net.Http.HttpRequestMessage request, System.Threading.CancellationToken cancel)
        {
            string body = await request.Content!.ReadAsStringAsync(cancel);
            string json = body.Contains("method=auth.getToken") ? "{\"token\":\"tok\"}"
                : body.Contains("method=auth.getSession") ? "{\"session\":{\"name\":\"listener\",\"key\":\"sk\"}}"
                : "{\"error\":6,\"message\":\"unexpected\"}";
            return new System.Net.Http.HttpResponseMessage(System.Net.HttpStatusCode.OK) { Content = new System.Net.Http.StringContent(json) };
        }
    }
}
