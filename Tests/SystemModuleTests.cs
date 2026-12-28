using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using System.Threading.Tasks;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Media;
using System.Windows.Media.Imaging;
using AgyPet.Config;
using AgyPet.Controls;
using AgyPet.Modules;
using AgyPet.Modules.SystemMod;
using AgyPet.Native;
using AgyPet.State;

static partial class SystemTests
{
    sealed class Rig
    {
        public TimeSpan Now = S(1000);
        public bool Locked, Game;
        public Point Pointer = new(500, 10);
        public BatteryReading Battery = new(true, 80, false, false, null, null);
        public readonly List<string> Opened = new();
        public readonly SystemModule Module;

        public Rig(Func<TimeSpan>? clock = null)
        {
            Module = new SystemModule(Services(clock));
        }

        public SystemServices Services(Func<TimeSpan>? clock = null) => new()
        {
            Clock = clock ?? (() => Now), ReadBattery = () => Battery, ReadAirplane = () => false, IsLocked = () => Locked, IsGame = () => Game,
            Pointer = () => Pointer, OpenUri = Opened.Add, UseSystemEvents = false
        };

        public void After(double seconds) { Now += S(seconds); Module.Tick(); }
        public PopKind? Kind => Module.Current?.Kind;
    }

    static void Module()
    {
        var settings = SettingsService.Instance;
        settings.SystemModEnabled = false;
        var rig = new Rig();
        var m = rig.Module;
        m.Start();
        Check(!m.Watch.IsListening && !m.IsTimerRunning, "switched off, it listens to nothing");
        settings.SystemModEnabled = true;
        Check(m.Watch.IsListening && !m.IsTimerRunning, "switched on, it listens without a timer");
        _ = new SystemServices().Pointer(); // the real one works

        m.Watch.OnKey(SystemSignals.CapsLock, true);
        Check(rig.Kind == PopKind.CapsOn && m.Presentation is { Visibility: CardVisibility.Normal, Width: 81 } && m.IsTimerRunning, "Caps Lock shows");
        m.SetHovered(true);
        Check(!m.IsOpen, "under a pointer lying still it stays short");
        rig.Pointer = new(504, 11); m.SetHovered(true);
        Check(m.IsOpen && m.Presentation.Width == 150 && !m.IsTimerRunning, "moving over it opens and holds it");
        rig.After(20); Check(rig.Kind == PopKind.CapsOn, "for as long as you point");
        m.SetHovered(false); Check(rig.Kind == null && m.Presentation.Visibility == CardVisibility.Hidden && !m.IsTimerRunning, "then it leaves");
        m.Watch.OnKey(SystemSignals.CapsLock, false); m.OnCardClicked();
        Check(rig.Kind == null && rig.Opened.Count == 0, "clicking a key card only closes it");

        rig.Battery = rig.Battery with { OnAc = true, Charging = true }; m.Watch.OnPower(false);
        Check(rig.Kind == null && m.IsTimerRunning, "a power change settles first");
        rig.After(.4);
        Check(rig.Kind == PopKind.PluggedIn && m.Current!.Time == null, "then plugged in shows, with no time yet");
        rig.Battery = rig.Battery with { ToFull = TimeSpan.FromMinutes(38) };
        rig.Pointer = new(600, 10); m.SetHovered(true);
        Check(m.Current!.Words(false, false).Detail == "38 min to full", "opening it asks for the time again");
        m.OnCardClicked();
        Check(rig.Kind == null && rig.Opened.SequenceEqual(new[] { "ms-settings:powersleep" }), "a click closes it and opens power settings");
        m.SetHovered(false);

        // Windows 11 24H2: energy saver can be on while plugged in, where the battery reading says it isn't.
        m.Watch.OnSaver(true, first: true); rig.After(1); Check(rig.Kind == null, "energy saver that was on already says nothing");
        m.Watch.OnSaver(false, first: false); rig.After(.5); Check(rig.Kind == null, "nor does turning it off");
        m.Watch.OnSaver(true, first: false); rig.After(.5); Check(rig.Kind == PopKind.Saver, "turning it on does, plugged in too"); rig.After(5);
        m.Watch.OnPower(false); rig.After(.5); Check(rig.Kind == null, "once");
        m.Watch.OnSaver(false, first: false); rig.After(.5);

        rig.Locked = true; m.Watch.OnKey(SystemSignals.CapsLock, true); Check(rig.Kind == null, "nothing while locked");
        rig.Battery = new(true, 28, false, false, null, null); m.Watch.OnPower(false); rig.After(.5); Check(rig.Kind == null, "not even a low battery");
        rig.Locked = false; m.OnSessionChanged(); Check(rig.Kind == PopKind.BatteryLow, "which shows after unlocking");
        rig.Locked = true; m.OnSessionChanged(); Check(rig.Kind == null, "locking clears what's up");
        rig.Locked = false; rig.Game = true; m.Watch.OnKey(SystemSignals.CapsLock, true); Check(rig.Kind == null, "nothing during a game");
        rig.Game = false;

        m.Watch.OnKey(SystemSignals.CapsLock, true); settings.UpdateSystemMod(s => s.CapsLock = false);
        Check(rig.Kind == null, "switching one off closes it");
        m.Watch.OnKey(SystemSignals.CapsLock, true); Check(rig.Kind == null, "and it doesn't come back");
        settings.UpdateSystemMod(s => s.CapsLock = true);

        m.Watch.OnAirplane(false); m.Watch.OnAirplane(true); Check(rig.Kind == PopKind.PlaneOn, "airplane mode");
        rig.After(3);
        m.Watch.OnUpdate(false); m.Watch.OnUpdate(true); m.Watch.OnUpdate(true); Check(rig.Kind == PopKind.Update, "an update");
        rig.After(3); Check(rig.Kind == null, "once");

        m.ShowDemo(PopKind.PluggedIn); m.OnCardClicked(); Check(rig.Opened.Count == 1, "a preview opens nothing");
        m.ShowDemo(PopKind.SignIn, open: true);
        Check(m.Presentation is { Visibility: CardVisibility.Expanded, Width: 200, HoldsPointerCriticalUi: true }, "the open sign-in card stands still");
        m.StopDemo(); Check(rig.Kind == null, "a preview can be stopped");

        m.Watch.OnKey(SystemSignals.NumLock, true); m.Stop();
        Check(rig.Kind == null && !m.Watch.IsListening && !m.IsTimerRunning, "pausing pod stops everything");
        settings.SystemModEnabled = false;
    }
}

static partial class Program
{
    // The card in the real pod, next to another mod: dotnet run --project Tests -- --ui-system
    static void RunUiSystemTest()
    {
        static void Check(bool ok, string message) { if (!ok) throw new Exception("System UI: " + message); }
        var app = CreateTestApp();
        ((AgyPet.Modules.Calendar.CalendarModule)ModuleRegistry.Get("calendar")!).UseServices(
            new AgyPet.Modules.Calendar.CalendarServices { Secrets = new AgyPet.Security.MemorySecretStore(), UseSystemEvents = false });
        var settings = SettingsService.Instance;
        settings.CurrentConfig.AnimationMode = AnimationMode.FollowWindows;
        settings.SystemModEnabled = settings.EnableAntigravity = true;
        PetStateManager.Instance.ResetToReady();
        var rig = new SystemTests.UiRig();
        var module = (SystemModule)ModuleRegistry.Get(SystemModule.ModuleId)!;
        module.UseServices(rig.Services);
        module.Start();
        var window = CreateQuietPod();
        var card = window.GetCard(SystemModule.ModuleId)!;
        var shell = (Border)window.FindName("ShellBorder");
        var strip = new StackPanel { Background = Brushes.WhiteSmoke };
        Exception? error = null;

        void Shoot(string label)
        {
            window.UpdateLayout();
            var bitmap = new RenderTargetBitmap((int)Math.Ceiling(window.Width * 2), (int)Math.Ceiling(window.Height * 2), 192, 192, PixelFormats.Pbgra32);
            bitmap.Render(window);
            double left = Math.Max(0, Canvas.GetLeft(shell) - 8);
            var crop = new CroppedBitmap(bitmap, new Int32Rect((int)(left * 2), 0, (int)Math.Min(bitmap.PixelWidth - left * 2, 560), (int)Math.Min(window.Height * 2, card.Height * 2 + 24)));
            crop.Freeze();
            var row = new StackPanel { Orientation = Orientation.Horizontal, Margin = new Thickness(0, 4, 0, 0) };
            row.Children.Add(new TextBlock { Text = label, Width = 190, FontSize = 11, Margin = new Thickness(6, 14, 0, 0) });
            row.Children.Add(new Image { Source = crop, Width = crop.PixelWidth / 2.0, Stretch = Stretch.Uniform });
            strip.Children.Add(row);
        }
        SystemCardView View() => (SystemCardView)card.ActiveView;
        // Both copies: neither may ask for frames.
        bool Still() => card.Layers.All(v => !((SystemCardView)v).IsMoving);

        window.Loaded += async (_, _) =>
        {
            try
            {
                await Task.Delay(500);
                double rest = window.Width;
                Check(card.Visibility == Visibility.Collapsed && Still(), "nothing to begin with");

                foreach (var kind in Enum.GetValues<PopKind>())
                {
                    module.ShowDemo(kind);
                    await Task.Delay(kind == PopKind.CapsOn ? 380 : 330);
                    if (kind == PopKind.CapsOn) { Check(View().IsMoving || card.IsMorphing, "it moves"); Shoot("Caps on, on its way"); }
                    Check(Math.Abs(card.TargetWidth - module.Presentation.Width!.Value) < .01, $"{kind} is as wide as its words need");
                    Check(((SolidColorBrush)card.Background).Color == PopSpec.For(kind).Card || card.IsMorphing, $"{kind} has its colour at once");
                }
                Check(card.Layers.All(v => ((SystemCardView)v).Look is null || ReferenceEquals(((SystemCardView)v).Look!.Value.Pop, module.Current) || v.Opacity == 0), "no ghost of the pop-up before");
                await Task.Delay(1400);
                Check(Still(), "frames stop when the animation is over");
                Shoot("Update, at rest");

                module.ShowDemo(PopKind.PluggedIn); await Task.Delay(1300);
                rig.Pointer = new Point(100, 5); module.SetHovered(true); await Task.Delay(120); Shoot("Plugged in, opening");
                await Task.Delay(400); Check(card.Width == 182 && Still(), "open at 182"); Shoot("Plugged in, open");
                module.SetHovered(false); await Task.Delay(100);
                Check(Still(), "it's still while it leaves"); await Task.Delay(400);
                Check(card.Visibility == Visibility.Collapsed, "gone");
                Check(card.Layers.All(v => ((SystemCardView)v).Look is null), "a hidden card keeps nothing");

                module.ShowDemo(PopKind.Mic); await Task.Delay(500); Check(View().IsMoving, "the dot blinks");
                module.StopDemo(); await Task.Delay(60);
                Check(Still(), "cancelled halfway, frames stop at once");
                await Task.Delay(400);
                Check(Still() && card.Visibility == Visibility.Collapsed && !module.IsTimerRunning, "and nothing is left running");

                module.ShowDemo(PopKind.SignIn); await Task.Delay(700); Shoot("Sign in");
                rig.Pointer = new Point(140, 9); module.SetHovered(true); await Task.Delay(700);
                Check(card.Height is >= 129 and <= 130 && card.Width == 200, $"the open sign-in card is 200 x 129 ({card.Width} x {card.Height})");
                Check(View().SignIn is { Host: "login.kiet.edu", OffersDisconnect: true }, "it says where, and offers Disconnect");
                Shoot("Sign in, open");
                settings.PrivacyMode = true; window.UpdateLayout();
                Check(View().SignIn!.Host == "" && View().Look!.Value.Title == "Wi-Fi", "privacy hides the network and its page"); await Task.Delay(400); Shoot("Sign in, open, private");
                settings.PrivacyMode = false;
                module.SetHovered(false); await Task.Delay(500);

                settings.CurrentConfig.AnimationMode = AnimationMode.Off;
                module.ShowDemo(PopKind.NumOff); await Task.Delay(80);
                Check(Still(), "animations off: no frames at all"); Shoot("Num off, animations off");
                module.StopDemo(); await Task.Delay(80);
                Check(window.Width == rest, "pod's window never changed size");
            }
            catch (Exception ex) { error = ex; }
            finally
            {
                strip.Measure(new Size(800, double.PositiveInfinity));
                strip.Arrange(new Rect(strip.DesiredSize));
                var sheet = new RenderTargetBitmap((int)strip.DesiredSize.Width * 2, (int)strip.DesiredSize.Height * 2, 192, 192, PixelFormats.Pbgra32);
                sheet.Render(strip);
                Directory.CreateDirectory("obj");
                using (var file = File.Create("obj/system-pod.png")) new PngBitmapEncoder { Frames = { BitmapFrame.Create(sheet) } }.Save(file);
                window.Close();
            }
        };
        app.Run(window);
        settings.CurrentConfig.AnimationMode = AnimationMode.FollowWindows;
        settings.SystemModEnabled = false;
        module.Stop();
        if (error != null) throw error;
        Console.WriteLine("System UI: every pop-up in the pod, colours, widths, opening, sign-in card, privacy, frames stopping and animations off passed; saved to obj/system-pod.png.");
    }
}

static partial class SystemTests
{
    // For the real pod window: real time, everything else pretended.
    public sealed class UiRig
    {
        private readonly System.Diagnostics.Stopwatch _clock = System.Diagnostics.Stopwatch.StartNew();
        public Point Pointer;
        public readonly List<string> Opened = new();
        public SystemServices Services => new()
        {
            Clock = () => _clock.Elapsed, ReadBattery = () => new(true, 80, false, false, null, null), ReadAirplane = () => false, IsLocked = () => false,
            IsGame = () => false, Pointer = () => Pointer, OpenUri = Opened.Add, UseSystemEvents = false
        };
    }
}
