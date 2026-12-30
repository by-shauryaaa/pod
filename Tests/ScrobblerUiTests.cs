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
    // dotnet run --project Tests -- --ui-scrobbler: the Sweep on the closed Music card in the real pod window, frame by frame in obj/sweep-*.png.
    static void RunUiScrobblerTest()
    {
        var app = CreateTestApp();
        ((AgyPet.Modules.Calendar.CalendarModule)ModuleRegistry.Get("calendar")!).UseServices(
            new AgyPet.Modules.Calendar.CalendarServices { Secrets = new AgyPet.Security.MemorySecretStore(), UseSystemEvents = false });
        var module = (MusicModule)ModuleRegistry.Get(MusicModule.ModuleId)!;
        module.UseServices(new MusicServices { UseSystemEvents = false, CreateSource = _ => Task.FromResult<IMediaSource?>(new FakeMediaSource()), ListOutputs = () => [], SwitchOutput = _ => false, Scrobbler = () => null });
        SettingsService.Instance.MusicEnabled = true;
        SettingsService.Instance.EnableAntigravity = true;
        PetStateManager.Instance.ResetToReady();
        var window = CreateQuietPod();
        module.Start(); // the quiet pod skips Loaded, which starts the modules
        var card = window.GetCard(MusicModule.ModuleId)!;
        // The controls' clock stands still for each frame, so a slow computer gives the same pictures.
        double now = 0; var time = MotionElement.Time; MotionElement.Time = () => now;
        var clock = System.Diagnostics.Stopwatch.StartNew();
        double[] frames = [150, 340, 480, 700, 1100, 2300, 2450, 2590];
        int step = 0; bool wordSeen = false;

        void Save(string name)
        {
            window.UpdateLayout();
            const int scale = 3;
            var bitmap = new System.Windows.Media.Imaging.RenderTargetBitmap((int)Math.Ceiling(window.Width) * scale, (int)Math.Ceiling(window.Height) * scale, 96 * scale, 96 * scale, PixelFormats.Pbgra32);
            bitmap.Render(window);
            var at = card.TranslatePoint(new Point(0, 0), window);
            var crop = new Int32Rect((int)(at.X - 6) * scale, (int)Math.Max(0, at.Y - 4) * scale, 212 * scale, 48 * scale);
            var encoder = new System.Windows.Media.Imaging.PngBitmapEncoder();
            encoder.Frames.Add(System.Windows.Media.Imaging.BitmapFrame.Create(new System.Windows.Media.Imaging.CroppedBitmap(bitmap, crop)));
            using var output = File.Create("obj/sweep-" + name + ".png"); encoder.Save(output);
        }

        var timer = new DispatcherTimer { Interval = TimeSpan.FromMilliseconds(15) };
        double started = 0;
        timer.Tick += (_, _) =>
        {
            double real = clock.Elapsed.TotalMilliseconds;
            if (real > 15000) { timer.Stop(); window.Close(); return; }
            var view = (MusicCardView)card.ActiveView;
            if (step == 0)
            {
                if (real < 300) return;
                module.ShowDemo(MusicDemoKind.Playing); step++; clock.Restart(); return;
            }
            if (step == 1)
            {
                if (real < 600 || window.IsAnimating) return;
                Check(view.Artist == "Fontaines D.C." && view.Album == "Romance" && !view.IsSweeping, "the song, as always");
                now = 10000; started = real; module.ShowDemo(MusicDemoKind.Scrobbled);
                Check(view.IsSweeping == true && view.SweepsStarted == 1, "the Sweep starts on the card that can be seen");
                step++; return;
            }
            int frame = step - 2;
            if (frame < frames.Length)
            {
                // The words follow the real clock, the drawing follows the test's.
                if (real - started < frames[frame] + 20) return;
                now = 10000 + frames[frame]; card.UpdateLayout();
                foreach (var part in Descendants<MotionElement>(view)) part.InvalidateVisual();
                view.UpdateLayout();
                if (frames[frame] is > 500 and < 2500) { wordSeen = true; Check(view.Artist == "Scrobbled" && view.Album == "" && view.Title == "Motorcycle Boy", $"the card says so ({view.Artist})"); }
                Save(frames[frame].ToString("0000")); step++; return;
            }
            if (view.IsSweeping) return;
            now = 20000; Check(view.Artist == "Fontaines D.C." && view.Album == "Romance", "and then the song again"); Save("after");
            module.ShowDemo(MusicDemoKind.Scrobbled); Check(view.IsSweeping, "again"); module.ShowDemo(MusicDemoKind.NoArt);
            Check(!((MusicCardView)card.Layers.First(l => l != view)).IsSweeping, "another song doesn't inherit it");
            step = 100; timer.Stop(); window.Close();
        };
        timer.Start(); app.Run(window);
        module.Stop(); MotionElement.Time = time;
        Check(step == 100 && wordSeen, $"Scrobbler UI sequence finished ({step})");
        Console.WriteLine("Scrobbler UI: the Sweep on the closed Music card, its words, and what comes after it passed.");
    }
}
