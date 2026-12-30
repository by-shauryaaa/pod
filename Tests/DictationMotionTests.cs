using System;
using System.IO;
using System.Linq;
using System.Net.Http;
using System.Threading;
using System.Threading.Tasks;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Controls.Primitives;
using System.Windows.Media;
using System.Windows.Media.Imaging;
using System.Windows.Threading;
using AgyPet.Config;
using AgyPet.Controls;
using AgyPet.Modules.Dictation;

static partial class DictationTests
{
    // The icons that move and Wave lips, without a window.
    static void Motion()
    {
        // At rest, a moving icon is the still one pod has always shown.
        foreach (var (name, moving, still) in new (string, int, Geometry)[]
        {
            ("Close", SystemShapes.Close, MaterialSymbols.Close), ("Settings", SystemShapes.Settings, MaterialSymbols.Settings), ("Copy", SystemShapes.Copy, MaterialSymbols.ContentCopy),
            ("Refresh", SystemShapes.Refresh, MaterialSymbols.Refresh), ("Check", SystemShapes.Check, MaterialSymbols.Check), ("Error", SystemShapes.Error, MaterialSymbols.Error)
        })
        {
            var (weight, fill, turn) = MovingIcon.At(moving, 700);
            var shape = new StreamGeometry(); ShapeBlend.WriteIcon(shape, moving, weight, fill, 960);
            int apart = 0, inside = 0;
            for (int x = 4; x < 960; x += 8)
                for (int y = 4; y < 960; y += 8)
                {
                    bool was = still.FillContains(new Point(x, y - 960));
                    if (was) inside++;
                    if (was != shape.FillContains(new Point(x - 480, y - 480))) apart++;
                }
            Check(turn == 0 && inside > 500 && apart < inside * .01, $"{name} rests as it always looked ({apart} of {inside} differ)");
        }

        foreach (int icon in new[] { SystemShapes.MicOff, SystemShapes.Refresh, SystemShapes.Settings, SystemShapes.Hearing })
        {
            Check(MovingIcon.At(icon, -50) is { Weight: 100, Fill: 0 } && MovingIcon.At(icon, 208).Weight == 700 && MovingIcon.At(icon, 520).Weight == 400, "an icon goes from 100 to 700 to 400");
            Check(MovingIcon.At(icon, 0).Turn == (icon == SystemShapes.Refresh ? -360 : icon == SystemShapes.Settings ? -120 : icon == SystemShapes.Hearing ? 26 : 0), "only some of them turn");
        }

        Check(WaveLips.OpenAt(-10) == .05 && WaveLips.OpenAt(160) == 1 && WaveLips.OpenAt(300) == .35 && WaveLips.OpenAt(760) == 1 && WaveLips.OpenAt(5000) == 1, "the lips open, half close and end open");
        var box = WaveLips.Still.Bounds;
        Check(Math.Abs(box.X + box.Width / 2 - 480) < .01 && box.Width is > 800 and < 860 && box.Top >= -960 && box.Bottom <= 0, $"they fill the grid like the other icons ({box})");
        var module = (DictationModule)AgyPet.Modules.ModuleRegistry.Get(DictationModule.ModuleId)!;
        Check(module.LauncherIcon == WaveLips.Still && module.Minis.Single().MiniIcon == WaveLips.Still && AgyPet.Views.PodSettings.SettingsIcons.Dictation == WaveLips.Still, "one icon everywhere");
    }

    // The drawer card and the always-on pill with the clock held still, so every moment can be checked and photographed: --ui-dictation-motion. The picture goes to obj.
    public static void MotionUi()
    {
        using var fresh = FreshPc(out _);
        SynchronizationContext.SetSynchronizationContext(new DispatcherSynchronizationContext(Dispatcher.CurrentDispatcher));
        var module = (DictationModule)AgyPet.Modules.ModuleRegistry.Get(DictationModule.ModuleId)!;
        module.CreateMic = _ => new FakeMic(); module.CreatePlayers = () => new FakePlayers(); module.MakeRoom = () => { }; module.CopyInstead = _ => Task.FromResult(true);
        module.CreateDownload = (_, post) => new ModelDownload(Small, post, new HttpClient(new Website(SmallFile)));
        var live = SettingsService.Instance;
        live.CurrentConfig.AnimationMode = AnimationMode.FollowWindows; live.DeveloperMode = true; live.UpdateDictation(d => { d.Enabled = true; d.Shortcut = "F24"; });
        var realTime = MotionElement.Time; double now = 10_000; MotionElement.Time = () => now;
        module.Start();

        var circle = new DrawerCircle(module) { HorizontalAlignment = HorizontalAlignment.Left, VerticalAlignment = VerticalAlignment.Top };
        var pill = new AodView { HorizontalAlignment = HorizontalAlignment.Left, VerticalAlignment = VerticalAlignment.Bottom };
        var stage = new Window { Content = new Grid { Background = Brushes.LightGray, Children = { circle, pill } }, Left = -9000, Top = 0, Width = 230, Height = 330, WindowStyle = WindowStyle.None, ShowActivated = false, ShowInTaskbar = false };
        var sheet = new WrapPanel { Width = 6 * 240, Background = Brushes.White }; TimeSpan frame = default;
        void Settle() { for (int i = 0; i < 3; i++) { circle.Tick(frame); frame += Ms(500); } stage.UpdateLayout(); }
        void At(double ms) { now += ms; foreach (var one in Moving()) one.InvalidateVisual(); Settle(); Pump(40); }
        MotionElement[] Moving() => Below<MotionElement>(stage).ToArray();
        void Snap(string name)
        {
            var image = new RenderTargetBitmap(460, 660, 192, 192, PixelFormats.Pbgra32); image.Render((FrameworkElement)stage.Content);
            sheet.Children.Add(new StackPanel { Margin = new Thickness(5), Children = { new TextBlock { Text = name }, new Image { Source = image, Width = 230, Height = 330 } } });
        }
        // What moves right now, by what it shows.
        string Busy() => string.Join(", ", Below<MotionElement>(circle).Where(m => m.IsDrawing).Select(m => m is MovingText t ? t.Text : m is MovingIcon i ? (i.Shown == SystemShapes.Copy ? "copy" : i.Shown == SystemShapes.Check ? "tick" : i.Shown == SystemShapes.Hearing ? "ear" : "?") : "lips"));
        void Expect(string what, string busy) { circle.Refresh(); Settle(); Check(Busy() == busy, $"{what}: \"{busy}\" should move, but it's \"{Busy()}\""); }
        void Rest(string what) { At(2500); Check(Moving().All(m => !m.IsDrawing), $"{what}: then everything rests ({Busy()})"); }
        void Click(string name) { var b = Below<Button>(circle).First(b => b.IsVisible && System.Windows.Automation.AutomationProperties.GetName(b) == name); b.RaiseEvent(new RoutedEventArgs(ButtonBase.ClickEvent)); }
        module.PresentationChanged += (_, _) => circle.Refresh();
        try
        {
            stage.Show(); Settle(); Expect("the circle appears", "lips"); At(300); Snap("circle, 300 ms"); Rest("circle");
            circle.Open(true); Expect("the first card opens", ""); At(1); Snap("first time");
            module.Download.Start(); Check(PumpUntil(() => module.Session != null, 4000), "the model arrives"); circle.Refresh(); At(5000);
            Below<MovingText>(circle).ToList().ForEach(t => Check(t.Text is "Say something" or "Talk", $"ready: {t.Text}"));
            module.Remember("Send me the two files."); module.Remember("We are idiots.", unsure: true); At(3000);
            module.Remember("Can you book the table for eight people on Friday evening?"); Expect("another text", "ear, copy"); Rest("another text"); Snap("last words");

            Click("Copy"); Expect("Copy", "tick"); At(200); Snap("Copy, 200 ms"); Rest("Copy");
            Check(PumpUntil(() => Below<MovingIcon>(circle).All(i => i.Shown != SystemShapes.Check), 3000), "the tick goes"); At(3000);
            Click("Clear"); Expect("Clear", "Say something"); At(180); Snap("Clear, 180 ms"); At(140); Snap("Clear, 320 ms"); Rest("Clear"); Snap("ready");

            circle.Open(false); module.Remember("Hello."); At(3000); circle.Open(true); Expect("opened again", "copy"); Rest("opened again");

            pill.SetMinis(module.Minis); pill.Visibility = Visibility.Visible; stage.UpdateLayout();
            var mini = pill.Minis.Single(); Check(mini.Text == "Dictate" && Below<MotionElement>(pill).Count(m => m.IsDrawing) == 2, "the pill's lips and word move as it appears");
            var word = Below<MovingText>(pill).Single(); double room = mini.Width - 2 * PodVisualSpec.MiniPaddingX - PodVisualSpec.MiniIconSize - PodVisualSpec.MiniIconGap;
            Check(word.ActualWidth <= room + .01 && room - word.ActualWidth < 1.5 && mini.ActualHeight == 26, $"it is as wide as its word ({word.ActualWidth:F1} in {room:F1})");
            At(260); Snap("pill, 260 ms"); Rest("pill"); Snap("pill");
            pill.Visibility = Visibility.Collapsed; Pump(30); pill.Visibility = Visibility.Visible; Pump(30); Check(Below<MotionElement>(pill).Count(m => m.IsDrawing) == 2, "and every time it comes up"); Rest("pill again");

            live.CurrentConfig.AnimationMode = AnimationMode.Reduced; Click("Clear"); circle.Refresh(); Settle(); Check(Moving().All(m => !m.IsDrawing), "with fewer animations, new words are simply there");
            pill.Visibility = Visibility.Collapsed; Pump(30); pill.Visibility = Visibility.Visible; Pump(30); Check(Moving().All(m => !m.IsDrawing), "and so is the pill");
            Console.WriteLine("Dictation motion: what moves and what rests in the drawer card and the always-on pill passed; the picture is obj/dictation-motion.png.");
        }
        finally
        {
            MotionElement.Time = realTime;
            sheet.Measure(new Size(sheet.Width, double.PositiveInfinity)); sheet.Arrange(new Rect(sheet.DesiredSize)); sheet.UpdateLayout();
            if (sheet.ActualHeight > 0) Save(sheet, "obj/dictation-motion.png", 1.5);
            stage.Close(); module.Stop();
        }
    }
}
