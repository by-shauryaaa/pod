using System;
using System.IO;
using System.Linq;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Media;
using System.Windows.Media.Imaging;
using System.Windows.Threading;
using AgyPet.Config;
using AgyPet.Controls;
using AgyPet.Modules;
using AgyPet.Modules.Pomodoro;

static partial class PomodoroTests
{
    static PomodoroState At(PomodoroPhase phase, double left, int cycle = 2, bool running = true) =>
        new(phase, cycle, running, running ? T0 + Sec(left) : null, Sec(left), 25, 5, 3);

    // The weights, the round lines and the shapes, without a window.
    static void LookTests()
    {
        double Card(PomodoroPhase phase, double passed) => PomodoroLook.Weight(phase, passed, PomodoroLook.CardLow);
        Check(Card(PomodoroPhase.Focus, 0) == 250 && Card(PomodoroPhase.Focus, 1) == 900 && Math.Abs(Card(PomodoroPhase.Focus, .5) - 479.8) < .1, "focus: 250 to 900, slow at first");
        Check(Card(PomodoroPhase.Break, 0) == 900 && Card(PomodoroPhase.Break, 1) == 250 && Card(PomodoroPhase.Break, .1) < 830, "a break starts as heavy as the focus ended, and lets go");
        Check(Card(PomodoroPhase.Idle, 0) == 250 && Card(PomodoroPhase.AwaitingFocus, 0) == 250 && PomodoroLook.Weight(PomodoroPhase.Focus, 0, PomodoroLook.ScreenLow) == 100, "thin while nothing runs");
        Check(PomodoroLook.RoundDone(PomodoroPhase.Focus, 2, 1, .4) == 1 && PomodoroLook.RoundDone(PomodoroPhase.Focus, 2, 2, .4) == .4 && PomodoroLook.RoundDone(PomodoroPhase.Focus, 2, 3, .4) == 0, "finished, current and coming rounds");
        Check(PomodoroLook.RoundDone(PomodoroPhase.Break, 2, 2, .4) == 1 && PomodoroLook.RoundDone(PomodoroPhase.AwaitingFocus, 2, 2, 0) == 0, "a break counts its focus as done; a waiting focus hasn't begun");

        for (double weight = 100; weight <= 900; weight += 50)
        {
            double width = PomodoroDigits.WidthOf("00:00", weight, PomodoroCardView.TimeSize);
            Check(width <= PomodoroCardView.TimeColumnWidth && PomodoroDigits.WidthOf("11:11", weight, PomodoroCardView.TimeSize) == width, $"at {weight} the time fits and never shifts ({width:F2})");
        }
        Check(PomodoroSettings.SnapFocus(23) == 25 && PomodoroSettings.SnapFocus(8) == 8 && PomodoroSettings.SnapFocus(99) == 90 && PomodoroSettings.SnapFocus(1) == 5, "a drag lands on the same steps");
        Check(PomodoroBackdrop.SolidEnd(1, 100, 32) == 100 && PomodoroBackdrop.SolidEnd(0, 100, 32) == -32, "the fade covers the card at 1 and is gone at 0");

        foreach (var (name, moving, still) in new[] { ("Play", SystemShapes.Play, MaterialSymbols.PlayArrow), ("Pause", SystemShapes.Pause, MaterialSymbols.Pause) })
        {
            var shape = new StreamGeometry(); ShapeBlend.WriteIcon(shape, moving, 400, 1, 960);
            int apart = 0, inside = 0;
            for (int x = 4; x < 960; x += 8)
                for (int y = 4; y < 960; y += 8)
                {
                    bool was = still.FillContains(new Point(x, y - 960));
                    if (was) inside++;
                    if (was != shape.FillContains(new Point(x - 480, y - 480))) apart++;
                }
            Check(inside > 500 && apart < inside * .01, $"{name} at weight 400 is the icon pod already had ({apart} of {inside} differ)");
        }
    }

    // What a change of period does, with both clocks held.
    static void MomentTests()
    {
        var now = T0; double ms = 50_000;
        var realTime = MotionElement.Time; MotionElement.Time = () => ms;
        var settings = SettingsService.Instance; var mode = settings.CurrentConfig.AnimationMode;
        string path = Path.Combine(Path.GetTempPath(), $"agpod-pomodoro-moment-{Guid.NewGuid():N}.json");
        settings.UpdatePomodoro(p => { p.Enabled = true; p.FocusMinutes = 25; p.BreakMinutes = 5; p.Repeat = 2; p.AutoStartFocusAfterBreak = false; p.BreakAfterLastFocus = false; });
        var module = new PomodoroModule(new PomodoroServices { Now = () => now, StatePath = path, ShowToast = (_, _, _, _, _) => { }, RemoveToast = _ => { }, UseToastRouting = false });
        void Pass(double minutes) { now += Min(minutes); ms += 60_000 * minutes; module.Evaluate(); }
        try
        {
            settings.CurrentConfig.AnimationMode = AnimationMode.FollowWindows;
            bool plays = PodMotion.Decorative; // Windows' own animations can be off
            module.Start(); module.TogglePlay();
            Check(module.Moment == null, "you pressed Play, so there's nothing to announce");
            Pass(25); Check(!plays || module.Moment is { Word: "break" } b && b.Colour == PomodoroModule.BreakColor, "break");
            ms += 2000; Check(module.Moment == null, "it's over after two seconds");
            Pass(5); Check(!plays || module.Moment is { Word: "ready?" } r && r.Colour == PomodoroModule.FocusColor, "ready?");
            Check(module.BuildViewModel(true) is { Headline: "Focus 2 of 2", Detail: "Press play" }, "waiting: which one, and what to do");
            module.TogglePlay();
            Check(module.BuildViewModel(true) is { Headline: "Focus 2 of 2", LastSeconds: false } on && on.Detail == "Ends " + (now + Min(25)).ToLocalTime().DateTime.ToShortTimeString(), "running: when it ends");
            Pass(24.9); Check(module.BuildViewModel(false).LastSeconds, "the last ten seconds");
            module.TogglePlay(); Check(module.BuildViewModel(true) is { Detail: "Paused", LastSeconds: false }, "paused"); module.TogglePlay();
            module.SetHovered(true); Pass(.1);
            Check(module.State.Phase == PomodoroPhase.Idle && module.Presentation.Visibility == (plays ? CardVisibility.Normal : CardVisibility.Hidden), "the card stays to say done, closed");
            if (plays) { Check(module.Moment?.Word == "done", "done"); module.SetHovered(true); Check(module.Presentation.Visibility == CardVisibility.Normal, "and can't be opened meanwhile"); }
            ms += PomodoroMoment.DoneShown; Check(module.Presentation.Visibility == CardVisibility.Hidden, "then it leaves");

            settings.UpdatePomodoro(p => p.AutoStartFocusAfterBreak = true);
            module.TogglePlay(); Pass(25); Pass(5); Check(!plays || module.Moment?.Word == "focus", "focus, when it starts by itself");
            module.StopSession(); Check(module.Moment == null && module.Presentation.Visibility == CardVisibility.Hidden, "Stop is silent");

            settings.CurrentConfig.AnimationMode = AnimationMode.Reduced;
            module.TogglePlay(); Pass(25); Check(module.Moment == null && module.State.Phase == PomodoroPhase.Break, "with fewer animations there's no word");
            Pass(5); Pass(25); Check(module.Presentation.Visibility == CardVisibility.Hidden, "and the card leaves at once");

            Check(module.Set(PomodoroField.Focus, 33) && settings.Pomodoro.FocusMinutes == 35 && module.Set(PomodoroField.Break, 99) && settings.Pomodoro.BreakMinutes == 30, "dragging changes the defaults, within their limits");
            module.TogglePlay(); Check(!module.Set(PomodoroField.Repeat, 5) && settings.Pomodoro.Repeat == 2, "but not during a session"); module.StopSession();
        }
        finally
        {
            MotionElement.Time = realTime;
            module.Stop();
            settings.CurrentConfig.AnimationMode = mode;
            settings.UpdatePomodoro(p => { p.Enabled = false; p.FocusMinutes = 25; p.BreakMinutes = 5; p.Repeat = 3; p.AutoStartFocusAfterBreak = false; });
            if (File.Exists(path)) File.Delete(path);
        }
    }

    // Every state and moment of the card and the full screen side by side: --ui-pomodoro-look. The picture goes to obj.
    public static void LookUi()
    {
        var realTime = MotionElement.Time; double ms = 90_000; MotionElement.Time = () => ms;
        SettingsService.Instance.CurrentConfig.AnimationMode = AnimationMode.FollowWindows;
        void Pump(int wait)
        {
            var frame = new DispatcherFrame();
            var timer = new DispatcherTimer { Interval = TimeSpan.FromMilliseconds(wait) };
            timer.Tick += (_, _) => { timer.Stop(); frame.Continue = false; };
            timer.Start(); Dispatcher.PushFrame(frame);
        }
        PomodoroViewModel Model(PomodoroState s, bool open = false, PomodoroMoment? moment = null)
        {
            bool idle = s.Phase == PomodoroPhase.Idle;
            string end = s.Phase == PomodoroPhase.AwaitingFocus ? "Press play" : s.Running ? "Ends 12.48 PM" : "Paused";
            return new(open, s.Phase, PomodoroEngine.Format(idle ? Min(25) : PomodoroEngine.RemainingAt(s, T0)), PomodoroEngine.FractionRemaining(s, T0), s.Phase == PomodoroPhase.Break ? PomodoroModule.BreakColor : PomodoroModule.FocusColor,
                s.Running, 3, s.Cycle, 25, 5, 3, !idle, !idle, "", idle ? "" : $"{(s.Phase == PomodoroPhase.Break ? "Break" : "Focus")} {s.Cycle} of 3", idle ? "" : end, false, moment);
        }
        var stage = new Canvas { Width = 130, Height = 150, Background = Brushes.Gray, HorizontalAlignment = HorizontalAlignment.Left, VerticalAlignment = VerticalAlignment.Top };
        var window = new Window { Content = stage, Left = -9000, Top = 0, Width = 200, Height = 220, WindowStyle = WindowStyle.None, ShowActivated = false, ShowInTaskbar = false };
        var sheet = new WrapPanel { Width = 7 * 210, Background = Brushes.White };
        void Snap(string name, FrameworkElement what, double width, double height, double scale, double shown)
        {
            var image = new RenderTargetBitmap((int)(width * scale), (int)(height * scale), 96 * scale, 96 * scale, PixelFormats.Pbgra32); image.Render(what);
            sheet.Children.Add(new StackPanel { Margin = new Thickness(5), Children = { new TextBlock { Text = name }, new Image { Source = image, Width = shown, Height = shown * height / width } } });
        }
        PomodoroCardView Card(string name, PomodoroViewModel vm)
        {
            var view = new PomodoroCardView(); view.Apply(vm); view.Measure(new Size(100, double.PositiveInfinity));
            double height = vm.Expanded ? Math.Ceiling(view.DesiredSize.Height) : 40;
            var surface = new Border { Width = 100, Height = height, CornerRadius = new CornerRadius(20), Background = Brushes.White, Child = view };
            var shell = new Border { Background = Brushes.Black, CornerRadius = new CornerRadius(23), Padding = new Thickness(3), Child = surface };
            Canvas.SetLeft(shell, 12); Canvas.SetTop(shell, 6);
            stage.Children.Clear(); stage.Children.Add(shell); stage.UpdateLayout(); Pump(35);
            foreach (var part in new FrameworkElement[] { view.PlayButton, view.Digits, view.Lines }.Concat(vm.Expanded ? vm.Locked ? [view.Stop, view.Fullscreen] : [view.FocusPill, view.BreakPill, view.RoundsPill] : []))
            {
                var box = part.TransformToAncestor(surface).TransformBounds(new Rect(part.RenderSize));
                Check(box.Left >= 4.9 && box.Right <= 92.6 && box.Bottom <= height - (vm.Expanded ? 7.9 : 4.9) + (vm.Moment != null ? 9 : 0), $"{name}: {part.GetType().Name} is inside the card ({box})");
            }
            Snap(name, stage, 130, 150, 3, 200);
            return view;
        }
        try
        {
            window.Show();
            foreach (var (text, size, weight) in new[] { ("Ends 12:48 PM", 10.0, 500.0), ("Ends 04.53 AM", 10, 500), ("Ends 20:48", 10, 500), ("Press play", 10, 500), ("Focus 8 of 8", 12, 650), ("Break 8 of 8", 12, 650) })
            {
                var line = new MovingText(size, 16); line.Set(text, weight); line.Measure(new Size(double.PositiveInfinity, 20));
                Check(line.DesiredSize.Width < 84, $"\"{text}\" fits across the open card ({line.DesiredSize.Width:F1} of 84)");
            }
            var idle = PomodoroState.Idle;
            Card("ready", Model(idle));
            var start = Card("focus starts", Model(At(PomodoroPhase.Focus, 1500))); Check(start.Digits.Weight == 250 && start.PlayIcon.Weight == 200, "thin to begin with, and so is Pause");
            Card("halfway", Model(At(PomodoroPhase.Focus, 750)));
            var end = Card("4 seconds left", Model(At(PomodoroPhase.Focus, 4))); Check(end.Digits.Weight > 895 && end.PlayIcon.Weight > 695, "at its heaviest");
            Card("paused", Model(At(PomodoroPhase.Focus, 600, running: false)));
            Card("break", Model(At(PomodoroPhase.Break, 270))); Card("break ends", Model(At(PomodoroPhase.Break, 20)));
            Card("waiting", Model(At(PomodoroPhase.AwaitingFocus, 1500, running: false)));
            var ready = Card("open, ready", Model(idle, true)); Check(ready.ShowsSettings && ready.ActualHeight == 122, $"three pills, {ready.ActualHeight} high");
            var on = Card("open, running", Model(At(PomodoroPhase.Focus, 600), true)); Check(!on.ShowsSettings && on.ActualHeight == 109, $"the round and its end, {on.ActualHeight} high");
            Card("open, break", Model(At(PomodoroPhase.Break, 200), true)); Card("open, waiting", Model(At(PomodoroPhase.AwaitingFocus, 1500, running: false), true));
            foreach (double age in new double[] { 60, 180, 320, 480, 900, 1640, 1800, 1950 }) Card($"break, {age} ms", Model(At(PomodoroPhase.Break, 299), false, new("break", PomodoroModule.BreakColor, ms - age)));
            foreach (string word in new[] { "ready?", "focus", "done" }) Card(word, Model(At(PomodoroPhase.AwaitingFocus, 1500, running: false), false, new(word, PomodoroModule.FocusColor, ms - 1100)));
            Card("ready?, open", Model(At(PomodoroPhase.AwaitingFocus, 1500, running: false), true, new("ready?", PomodoroModule.FocusColor, ms - 500)));

            // The pills, without a mouse.
            var pill = ready.FocusPill; int steps = 0, dragged = 0; pill.Stepped += d => steps += d; pill.Dragged += v => dragged = v;
            pill.Scroll(60); Check(steps == 0, "half a notch waits"); pill.Scroll(60); pill.Scroll(-120); pill.Scroll(-120); Check(steps == -1, "one step a notch");
            steps = 0; pill.Press(80); Check(steps == 1, "+ steps"); Pump(700); pill.Release(); int held = steps; Check(held >= 2, $"and repeats while held ({held})"); Pump(200); Check(steps == held, "until you let go");
            pill.Press(42); Check(dragged == 48, $"the middle is halfway ({dragged})"); pill.DragTo(500); Check(dragged == 90, "a drag stops at the end"); pill.Release();

            // A changed digit thumps, and only then does the time ask for frames.
            var digits = new PomodoroDigits(17.9, 20); stage.Children.Clear(); stage.Children.Add(digits);
            digits.Set("00:10", 890, true); Pump(30); Check(!digits.IsDrawing, "the first time is simply there");
            digits.Set("00:09", 891, true); Check(digits.IsDrawing, "a thump"); ms += 300; Pump(60); Check(!digits.IsDrawing, "then it rests");
            digits.Set("00:08", 892, false); Check(!digits.IsDrawing, "no thump before the last ten seconds");

            var screen = new PomodoroFullscreenView();
            void Screen(string name, PomodoroFullscreenModel model, PomodoroMoment? moment = null, bool controls = false)
            {
                screen = new PomodoroFullscreenView(); screen.Apply(model, moment); screen.SetControlsShown(controls, false);
                window.Content = new Border { Child = screen, Width = 1440, Height = 900 }; window.Width = 1500; window.Height = 960; window.UpdateLayout(); Pump(40);
                Snap("full screen: " + name, screen, 1440, 900, .5, 460);
            }
            Screen("focus starts", PomodoroFullscreenModel.FromState(At(PomodoroPhase.Focus, 1490), T0, false));
            Screen("nearly there", PomodoroFullscreenModel.FromState(At(PomodoroPhase.Focus, 130), T0, false), controls: true);
            Screen("break", PomodoroFullscreenModel.FromState(At(PomodoroPhase.Break, 200), T0, false));
            Screen("break, 200 ms", PomodoroFullscreenModel.FromState(At(PomodoroPhase.Break, 299), T0, false), new("break", PomodoroModule.BreakColor, ms - 200));
            Screen("ready?", PomodoroFullscreenModel.FromState(At(PomodoroPhase.AwaitingFocus, 1500, running: false), T0, false), new("ready?", PomodoroModule.FocusColor, ms - 1000), true);
            Screen("done", PomodoroFullscreenModel.Done(At(PomodoroPhase.Focus, 0, 3), false), controls: true);
            Console.WriteLine("Pomodoro look: sizes, weights, pills, thump and every moment passed; the picture is obj/pomodoro-look.png.");
        }
        finally
        {
            MotionElement.Time = realTime;
            sheet.Measure(new Size(sheet.Width, double.PositiveInfinity)); sheet.Arrange(new Rect(sheet.DesiredSize)); sheet.UpdateLayout();
            if (sheet.ActualHeight > 0)
            {
                Directory.CreateDirectory("obj");
                var image = new RenderTargetBitmap((int)sheet.ActualWidth, (int)sheet.ActualHeight, 96, 96, PixelFormats.Pbgra32); image.Render(sheet);
                var png = new PngBitmapEncoder(); png.Frames.Add(BitmapFrame.Create(image));
                using var file = File.Create("obj/pomodoro-look.png"); png.Save(file);
            }
            window.Close();
        }
    }
}
