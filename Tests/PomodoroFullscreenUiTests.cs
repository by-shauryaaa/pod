using System;
using System.IO;
using System.Linq;
using System.Windows;
using System.Windows.Media;
using System.Windows.Media.Imaging;
using System.Windows.Threading;
using AgyPet.Config;
using AgyPet.Controls;
using AgyPet.Modules.Pomodoro;
using AgyPet.Views;

static partial class Program
{
    static void RunUiPomodoroFullscreenTest()
    {
        var app = CreateTestApp();
        var t0 = new DateTimeOffset(2026, 11, 23, 10, 0, 0, TimeSpan.Zero);
        var now = t0;
        var module = (PomodoroModule)AgyPet.Modules.ModuleRegistry.Get("pomodoro")!;
        module.UseServices(new PomodoroServices
        {
            Now = () => now,
            StatePath = Path.Combine(Path.GetTempPath(), $"agpod-pomodoro-fs-{Guid.NewGuid():N}.json"),
            ShowToast = (_, _, _, _, _) => { },
            RemoveToast = _ => { },
            UseToastRouting = false
        });
        SettingsService.Instance.UpdatePomodoro(p =>
        {
            p.Enabled = true; p.FocusMinutes = 25; p.BreakMinutes = 5; p.Repeat = 3;
            p.AutoStartFocusAfterBreak = false; p.BreakAfterLastFocus = false;
        });
        AnimationsOff();

        // ---- The view on its own: every state, rendered to obj/pomodoro-fs-*.png ----
        var view = new PomodoroFullscreenView();
        void Layout(double w, double h)
        {
            view.Measure(new Size(w, h));
            view.Arrange(new Rect(0, 0, w, h));
            view.UpdateLayout();
        }
        void Save(string name, double w = 1440, double h = 1024)
        {
            Layout(w, h);
            var bitmap = new RenderTargetBitmap((int)w, (int)h, 96, 96, PixelFormats.Pbgra32);
            bitmap.Render(view);
            var encoder = new PngBitmapEncoder();
            encoder.Frames.Add(BitmapFrame.Create(bitmap));
            Directory.CreateDirectory("obj");
            using var file = File.Create(Path.Combine("obj", $"pomodoro-fs-{name}.png"));
            encoder.Save(file);
        }

        var focus = new PomodoroState(PomodoroPhase.Focus, 2, true, t0 + TimeSpan.FromSeconds(16 * 60 + 12), TimeSpan.FromSeconds(16 * 60 + 12), 25, 5, 3);
        Layout(1440, 1024);
        view.Apply(PomodoroFullscreenModel.FromState(focus, t0, false));
        view.SetControlsShown(false, animate: false);
        Layout(1440, 1024);
        Check(view.ShownTime == "16:12", $"digits show 16:12 ({view.ShownTime})");
        var lines = view.Lines.ToList();
        Check(lines.Count == 5, $"three focus lines and two break lines ({lines.Count})");
        Check(lines[2].Height == 10 && lines.Where((_, i) => i != 2).All(l => l.Height == 6), "the running focus (third line) is 10 high, the rest 6");
        Check(lines[1].Opacity < 1 && lines[3].Opacity < 1 && lines[0].Opacity == 1, "breaks are fainter than focus");
        Check(Math.Abs(lines[0].ActualWidth / lines[1].ActualWidth - 5) < 0.2, $"lines are to scale: 25 min focus is 5× a 5 min break ({lines[0].ActualWidth:0.0} vs {lines[1].ActualWidth:0.0})");
        Check(view.FillBrush is LinearGradientBrush g && g.GradientStops[0].Color == PomodoroModule.FocusColor && g.GradientStops[^1].Color.A == 0, "orange fill fading out");
        Check(view.PrimaryLabel == "Pause" && view.SecondaryLabel == "End session" && view.PrimaryTextColor == Colors.White, "Pause in white, End session");
        Save("focus");
        view.SetControlsShown(true, animate: false);
        Save("focus-hover");
        Save("focus-1920x1080", 1920, 1080);

        view.Apply(PomodoroFullscreenModel.FromState(focus with { Running = false, EndsUtc = null }, t0, false));
        Check(view.PrimaryLabel == "Resume" && PomodoroFullscreenView.ControlsPinned(view.Model!), "paused: Resume, controls stay up");
        Save("focus-paused");

        var brk = new PomodoroState(PomodoroPhase.Break, 1, true, t0 + TimeSpan.FromSeconds(200), TimeSpan.FromSeconds(200), 25, 5, 3);
        view.Apply(PomodoroFullscreenModel.FromState(brk, t0, false));
        Check(view.PrimaryTextColor == Colors.White && view.Lines.ElementAt(1).Height == 10, "break: white label, its own line is the thick one");
        Save("break-hover");
        view.Apply(PomodoroFullscreenModel.FromState(brk with { Running = false, EndsUtc = null }, t0, false));
        Save("break-paused");

        var waiting = new PomodoroState(PomodoroPhase.AwaitingFocus, 2, false, null, TimeSpan.FromMinutes(25), 25, 5, 3);
        view.Apply(PomodoroFullscreenModel.FromState(waiting, t0, false));
        Check(view.ShownTime == "25:00" && view.PrimaryLabel == "Start focus" && view.FillBrush == null && view.Lines.ElementAt(2).Height == 10,
            "waiting: next focus length, Start focus, no fill, next focus line thick");
        Save("awaiting");

        view.Apply(PomodoroFullscreenModel.Done(focus, false));
        Check(view.ShownTime == "00:00" && view.PrimaryLabel == "Close" && view.SecondaryLabel == "Start again" && view.PrimaryTextColor == Colors.White
            && view.Lines.All(l => l.Height == 6), "done: 00:00, Close and Start again, no current line");
        Save("done");

        Check(PomodoroFullscreenView.SolidEnd(1) >= 1 && PomodoroFullscreenView.SolidEnd(0) + PomodoroFullscreenView.FadeShare <= 0, "the fade covers the screen at 1 and is gone at 0");

        // ---- The window against the real module: pause, break, waiting, done, start again, stop ----
        void Pump() => app.Dispatcher.Invoke(() => { }, DispatcherPriority.Background);
        module.TogglePlay();
        var window = new PomodoroFullscreenWindow(module);
        var wv = window.View;
        Check(wv.Model!.Stage == PomodoroFullscreenStage.Focus && wv.Model.Running && wv.Model.CurrentSegment == 0, "opens on focus 1");
        window.Primary(); Pump();
        Check(!module.State.Running && wv.PrimaryLabel == "Resume", "Pause pauses the session");
        window.Primary(); Pump();
        Check(module.State.Running && wv.PrimaryLabel == "Pause", "Resume resumes it");

        now += TimeSpan.FromMinutes(25); module.Evaluate(); Pump();
        Check(wv.Model.Stage == PomodoroFullscreenStage.Break && wv.Model.CurrentSegment == 1, "moves to the break");
        now += TimeSpan.FromMinutes(5); module.Evaluate(); Pump();
        Check(wv.Model.Stage == PomodoroFullscreenStage.AwaitingFocus && wv.PrimaryLabel == "Start focus", "waits for the next focus");
        window.Primary(); Pump();
        Check(wv.Model.Stage == PomodoroFullscreenStage.Focus && wv.Model.CurrentSegment == 2, "Start focus starts focus 2");

        now += TimeSpan.FromMinutes(30); module.Evaluate(); Pump(); // focus 2 + break → waiting for 3
        window.Primary(); Pump();
        now += TimeSpan.FromMinutes(25); module.Evaluate(); Pump();
        Check(window.IsDone && wv.Model.Stage == PomodoroFullscreenStage.Done && !module.State.IsActive, "the last focus ending shows Done");
        window.Secondary(); Pump();
        Check(!window.IsDone && module.State.IsActive && wv.Model.Stage == PomodoroFullscreenStage.Focus, "Start again begins a new session");
        window.Secondary(); Pump();
        Check(!module.State.IsActive, "End session stops it");
        window.Close();

        // ---- The full-screen clock: same digits and frame, white on black, date beneath ----
        var en = System.Globalization.CultureInfo.GetCultureInfo("en-US");
        var clock = new ClockFullscreenView();
        void SaveClock(string name, double w = 1440, double h = 1024)
        {
            clock.Measure(new Size(w, h));
            clock.Arrange(new Rect(0, 0, w, h));
            clock.UpdateLayout();
            var bitmap = new RenderTargetBitmap((int)w, (int)h, 96, 96, PixelFormats.Pbgra32);
            bitmap.Render(clock);
            var encoder = new PngBitmapEncoder();
            encoder.Frames.Add(BitmapFrame.Create(bitmap));
            using var file = File.Create(Path.Combine("obj", $"clock-fs-{name}.png"));
            encoder.Save(file);
        }
        var afternoon = new DateTime(2026, 10, 26, 12, 53, 0);
        clock.Apply(ClockFullscreenModel.From(afternoon, use24Hour: true, en));
        clock.SetControlsShown(false, animate: false);
        Check(clock.ShownTime == "12:53" && clock.ShownDate == "Monday, October 26", $"24-hour clock: 12:53, full date ({clock.ShownTime}, {clock.ShownDate})");
        SaveClock("24h");
        clock.SetControlsShown(true, animate: false);
        SaveClock("hover");
        clock.Apply(ClockFullscreenModel.From(new DateTime(2026, 10, 26, 9, 5, 0), use24Hour: false, en));
        clock.SetControlsShown(false, animate: false);
        Check(clock.ShownTime == "9:05" && clock.ShownDate == "Monday, October 26 · am", $"12-hour clock: one-digit hour, am after the date ({clock.ShownTime}, {clock.ShownDate})");
        SaveClock("12h");
        clock.Apply(ClockFullscreenModel.From(new DateTime(2026, 10, 26, 21, 41, 0), use24Hour: true, en));
        SaveClock("1920x1080", 1920, 1080);

        // The window ticks over with its clock source.
        var clockNow = new DateTime(2026, 10, 26, 23, 59, 0);
        var clockWindow = new ClockFullscreenWindow(() => clockNow);
        string firstTime = clockWindow.View.ShownTime, firstDate = clockWindow.View.ShownDate;
        clockNow = clockNow.AddMinutes(1);
        clockWindow.Render();
        Check(clockWindow.View.ShownTime != firstTime && clockWindow.View.ShownDate != firstDate,
            $"the clock rolls over to the next minute and day ({firstTime} → {clockWindow.View.ShownTime}, {firstDate} → {clockWindow.View.ShownDate})");
        clockWindow.Close();

        Console.WriteLine("Pomodoro full screen: digits, to-scale lines (10/6, faint breaks), orange and green fades, Pause/Resume, break, waiting, Done and Start again, End session passed. Clock full screen: 24/12-hour digits, date line, roll-over passed; previews saved to obj/pomodoro-fs-*.png and obj/clock-fs-*.png.");
    }

    static void AnimationsOff() => AgyPet.Controls.AodView.AnimationsEnabled = false;
}
