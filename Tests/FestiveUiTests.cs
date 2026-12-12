using System;
using System.Linq;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Media;
using AgyPet.Config;
using AgyPet.Controls.Festive;
using AgyPet.Modules.Music;

// --ui-festive: the real lights, snowman, Santa and fireworks over the desktop (docs/ultra-festive-plan.md), about 50 s.
// --render-festive <folder>: stills, without showing a window.
static partial class Program
{
    static void RunUiFestiveTest(string[] args)
    {
        var app = CreateTestApp();
        var settings = SettingsService.Instance;
        settings.UpdateSnow(s => s.Schedule = SnowSchedule.Off);
        settings.UpdateFestive(f => { f.Schedule = FestiveSchedule.ChristmasWeek; f.Lights = f.Snowman = f.Santa = f.LightsForSongs = true; });
        MediaTrack? playing = null;
        var offset = new DateTime(2026, 11, 5, 12, 0, 0) - DateTime.Now;
        var window = CreateQuietPod();
        window.FestiveSongOverride = () => playing;
        window.FestiveNow = () => DateTime.Now + offset;

        AgyPet.Views.FestiveOverlayWindow? Overlay(string title) => Application.Current.Windows.OfType<AgyPet.Views.FestiveOverlayWindow>().FirstOrDefault(w => w.Title == title);
        bool Showing(string title) => Overlay(title)?.IsVisible == true;
        bool shots = args.Contains("--shots");
        int phase = 0;
        var cpu = TimeSpan.Zero;
        var clock = System.Diagnostics.Stopwatch.StartNew();
        var timer = new System.Windows.Threading.DispatcherTimer { Interval = TimeSpan.FromMilliseconds(200) };
        void Next(int p) { phase = p; clock.Restart(); }
        timer.Tick += (_, _) =>
        {
            try
            {
                double t = clock.Elapsed.TotalSeconds;
                switch (phase)
                {
                    case 0 when t > 2:
                        Check(!Showing("agPod lights") && !Showing("agPod snowman"), "nothing festive in November");
                        playing = MediaTrack.Create("Hells Bells", "AC/DC", "Back in Black");
                        Next(1); break;
                    case 1 when t > 2:
                        Check(!Showing("agPod lights"), "no lights for Hells Bells");
                        playing = MediaTrack.Create("Last Christmas", "Wham!", "");
                        Next(2); break;
                    case 2 when t > 5:
                        Check(Showing("agPod lights") && window.Lights.Bulbs.Count(b => b.Bright > .3) > 20, "lights for a Christmas song, even in November");
                        Check(!Showing("agPod snowman"), "and only the lights");
                        Check(Overlay("agPod lights")!.IsClickThrough, "the lights never take the pointer");
                        playing = null;
                        Next(3); break;
                    case 3 when t > 8:
                        Check(!Showing("agPod lights"), "the lights go when the song ends");
                        offset = new DateTime(2026, 12, 24, 14, 59, 57) - DateTime.Now;
                        Next(4); break;
                    case 4 when t > 8:
                        Check(Showing("agPod lights") && Showing("agPod snowman"), "lights and a snowman on Christmas Eve");
                        Check(Showing("agPod sky") && window.Sky.SantaFlying, "Santa on the hour");
                        Check(Overlay("agPod snowman")!.IsClickThrough && Overlay("agPod sky")!.IsClickThrough, "nothing takes the pointer");
                        if (shots) { SaveVisual(Overlay("agPod sky")!, "santa-live.png"); SaveVisual(Overlay("agPod lights")!, "lights-live.png"); SaveVisual(Overlay("agPod snowman")!, "snowman-live.png"); }
                        Next(5); break;
                    case 5 when t > 12:
                        Check(!Showing("agPod sky"), "Santa has gone, and his window with him");
                        window.Snowman.StandNow(0, 300);
                        cpu = System.Diagnostics.Process.GetCurrentProcess().TotalProcessorTime;
                        Next(6); break;
                    case 6 when t > 8:
                        double used = (System.Diagnostics.Process.GetCurrentProcess().TotalProcessorTime - cpu).TotalSeconds / t / Environment.ProcessorCount;
                        Console.WriteLine($"Lights and snowman use {used:P1} of the CPU.");
                        Check(used < .05, $"the lights and snowman are cheap ({used:P1})");
                        offset = new DateTime(2026, 12, 31, 23, 59, 50) - DateTime.Now;
                        Next(7); break;
                    case 7 when t > 6:
                        int lit = window.Lights.Bulbs.Count(b => b.Bright > .3);
                        Check(lit is > 0 and < 12, $"the last lights are going out ({lit})");
                        Next(8); break;
                    case 8 when t > 8.5:
                        Check(Showing("agPod sky") && window.Sky.Sparks.Count > 100, "fireworks at midnight");
                        if (shots) SaveVisual(Overlay("agPod sky")!, "fireworks-live.png");
                        playing = MediaTrack.Create("Doctor Doom", "Alan Silvestri", "Avengers: Doomsday");
                        Next(20); break;
                    case 20 when t > 3:
                        Check(window.ActiveCinema == CinemaTheme.Doomsday && Showing("agPod aurora") && !Showing("agPod lights"), "Doomsday song switches exclusively to aurora + pod runes");
                        playing = MediaTrack.Create("Dream of Arrakis", "Hans Zimmer", "Dune");
                        Next(21); break;
                    case 21 when t > 3:
                        Check(window.ActiveCinema == CinemaTheme.Dune && !Showing("agPod aurora") && window.SpiceStorm.Opacity > .4, "Dune song switches exclusively to spice storm");
                        playing = null;
                        settings.UpdateFestive(f => { f.Schedule = FestiveSchedule.Off; });
                        settings.CurrentConfig.AnimationMode = AnimationMode.Off;
                        Next(9); break;
                    case 9 when t > 2:
                        Check(!Showing("agPod sky") && !Showing("agPod lights") && !Showing("agPod snowman") && !Showing("agPod aurora"), "animations off clears the lot");
                        Console.WriteLine("--ui-festive passed.");
                        timer.Stop(); window.Close(); app.Shutdown(); break;
                }
            }
            catch (Exception ex)
            {
                Console.WriteLine("FAILED: " + ex.Message);
                timer.Stop(); window.Close(); app.Shutdown(1);
            }
        };
        timer.Start();
        window.Show();
        app.Run();
    }

    static void RenderFestiveStills(string dir)
    {
        CreateTestApp();
        System.IO.Directory.CreateDirectory(dir);
        Brush desk = new LinearGradientBrush(Color.FromRgb(0x1E, 0x2A, 0x44), Color.FromRgb(0x6F, 0x86, 0xA8), 0);

        var sheet = new StackPanel { Background = desk, Width = 900 };
        var lights = new LightString(4);
        lights.Resize(900);
        for (int i = 0; i < 400; i++) lights.Step(1 / 30.0, true, null);
        sheet.Children.Add(new LightsLayer { Lights = lights, Width = 900, Height = LightString.StripHeight });

        var bottom = new Grid { Width = 900, Height = 130 };
        var trees = new TaskbarFestiveModel(4);
        trees.GroundAt = _ => 6;
        trees.Resize(900);
        for (int i = 0; i < 30 * 40; i++) trees.Step(1 / 30.0, true, null, hurry: true);
        trees.AddLandedGift(230, 11, 0);
        trees.AddLandedGift(640, 10.5, 2);
        trees.AddLandedGift(450, 11, 1);
        trees.Step(1 / 30.0, true, (450, 10, 0, 0));
        for (int i = 0; i < 4; i++) trees.Step(1 / 30.0, true, null);
        bottom.Children.Add(new TaskbarFestiveLayer { Model = trees, Width = 900, Height = 130 });
        for (int k = 0; k <= SnowmanModel.MaxWorry; k++)
        {
            var man = new SnowmanModel(2);
            man.Resize(900);
            man.StandNow(k, 80 + k * 170);
            for (int i = 0; i < 30; i++) man.Step(1 / 30.0, true, k == 2 ? (80 + k * 170 + 60.0, 60, 5, 0) : null);
            bottom.Children.Add(new SnowmanLayer { Model = man, Width = 900, Height = 130 });
        }
        sheet.Children.Add(bottom);

        var row = new Grid { Width = 900, Height = 130 };
        var roll = new SnowmanModel(9);
        roll.Resize(900);
        while (roll.Built < 2 || roll.Phase != SnowmanPhase.Rolling) roll.Step(1 / 30.0, true, null);
        for (int i = 0; i < 60; i++) roll.Step(1 / 30.0, true, null);
        row.Children.Add(new SnowmanLayer { Model = roll, Width = 900, Height = 130 });
        var fall = new SnowmanModel(2);
        fall.Resize(900);
        fall.StandNow(2, 520);
        fall.Step(1 / 30.0, true, (520, 40, 800, 0));
        for (int i = 0; i < 8; i++) fall.Step(1 / 30.0, true, null);
        row.Children.Add(new SnowmanLayer { Model = fall, Width = 900, Height = 130 });
        sheet.Children.Add(row);

        var sky = new SkyShow(1);
        sky.Resize(900, 330);
        sky.FlySanta();
        while (sky.Santa < .5) sky.Step(1 / 30.0);
        var skyLayer = new SkyLayer { Show = sky, Width = 900, Height = 330 };
        skyLayer.Refresh();
        sheet.Children.Add(skyLayer);
        SavePng(sheet, 900, 66 + 130 * 2 + 330, 2, System.IO.Path.Combine(dir, "festive.png"));

        var night = new SkyShow(2);
        night.Resize(900, 500);
        night.StartFireworks(SkyLayer.YearPoints(2027, 900, 500));
        for (int i = 0; i < 30 * 5; i++) night.Step(1 / 30.0);
        var dark = new Grid { Background = new SolidColorBrush(Color.FromRgb(0x12, 0x18, 0x2A)), Width = 900, Height = 500 };
        dark.Children.Add(new SkyLayer { Show = night, Width = 900, Height = 500 });
        SavePng(dark, 900, 500, 1, System.IO.Path.Combine(dir, "newyear.png"));
        // The settings page, taller than the window so all of it shows.
        var settings = new AgyPet.Views.PodSettings.PodSettingsWindow();
        settings.NavigateTo("festive");
        var page = (FrameworkElement)settings.CurrentPage!;
        var host = new Border { Resources = settings.Resources, Background = Brushes.White, Padding = new Thickness(16) };
        for (DependencyObject? parent = VisualTreeHelper.GetParent(page) ?? page.Parent; parent != null; parent = null)
            if (parent is ContentControl c) c.Content = null; else if (parent is ContentPresenter cp) cp.Content = null; else if (parent is Panel pa) pa.Children.Remove(page); else if (parent is Decorator d) d.Child = null;
        host.Child = page;
        SavePng(host, 730, 1250, 1, System.IO.Path.Combine(dir, "settings.png"));

        // Doomsday preview still: volumetric aurora + pod circular runes on dark desktop.
        var doomHost = new Grid { Background = new SolidColorBrush(Color.FromRgb(0x0B, 0x11, 0x1C)), Width = 900, Height = 200 };
        var aurModel = new AuroraModel();
        aurModel.Resize(900);
        for (int i = 0; i < 60; i++) aurModel.Step(1 / 30.0, true, null);
        var aurLayer = new AuroraLayer { Model = aurModel, Width = 900, Height = AuroraModel.StripHeight, VerticalAlignment = VerticalAlignment.Top };
        aurLayer.Refresh();
        doomHost.Children.Add(aurLayer);
        var podCanvas = new Canvas { Width = 900, Height = 100, VerticalAlignment = VerticalAlignment.Top, Margin = new Thickness(0, 22, 0, 0) };
        var runes = new DoomRunesLayer();
        runes.Update(1.0, true, 340, 220, false, false);
        Canvas.SetTop(runes, -8);
        podCanvas.Children.Add(runes);
        var shell = new Border { Width = 220, Height = 46, CornerRadius = new CornerRadius(23), Background = new SolidColorBrush(Color.FromRgb(0x15, 0x17, 0x1B)) };
        Canvas.SetLeft(shell, 340);
        podCanvas.Children.Add(shell);
        doomHost.Children.Add(podCanvas);
        SavePng(doomHost, 900, 200, 2, System.IO.Path.Combine(dir, "doomsday.png"));
        Console.WriteLine("Festive stills saved to " + dir);
    }
}
