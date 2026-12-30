using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Media;
using AgyPet.Controls;
using AgyPet.Modules.Scrobbler;
using AgyPet.Native;

static partial class Program
{
    // dotnet run --project Tests -- --music-parts: the Music card's bars and marks in every state, and their animations frame by frame, in obj/music-parts.png.
    static void RunMusicParts()
    {
        CreateTestApp();
        double now = 100000; var time = MotionElement.Time; MotionElement.Time = () => now;
        var pink = Color.FromRgb(0xED, 0xA9, 0xAD); var sheet = new Canvas { Width = 660, Height = 640, Background = PodPill.Frozen(pink) };
        TextOptions.SetTextFormattingMode(sheet, TextFormattingMode.Ideal);
        var rows = new Dictionary<int, double>();
        void Put(int column, FrameworkElement part, double height = 20) { double y = rows.GetValueOrDefault(column, 10); Canvas.SetLeft(part, 12 + column * 216); Canvas.SetTop(part, y); sheet.Children.Add(part); rows[column] = y + height + 9; }
        void Show() { sheet.Measure(new Size(660, 640)); sheet.Arrange(new Rect(0, 0, 660, 640)); sheet.UpdateLayout(); }
        MusicVolumePill Volume(int percent, bool muted = false, int? level = null, string? problem = null, string? news = null, OutputKind kind = OutputKind.Speaker)
        { var pill = new MusicVolumePill(); pill.Apply(new(percent, muted), kind, level is { } l ? new(l, problem) : null, news, pink, false); return pill; }
        MusicSeekBar Bar(double at, double? length, bool paused = false, double? drag = null)
        { var bar = new MusicSeekBar(); bar.Apply(TimeSpan.FromSeconds(at), length is { } l ? TimeSpan.FromSeconds(l) : null, true, paused, false); if (drag is { } d) bar.Preview(d); return bar; }
        PillRow Row(int selected, params PillChoice[] choices) { var row = new PillRow("Test"); row.Apply(choices, selected, pink, false); return row; }
        PillChoice Out(string name, OutputKind kind) => new(name, name, kind);

        foreach (var pill in new[] { Volume(0), Volume(8), Volume(50), Volume(100, level: 0), Volume(100, level: 1), Volume(100, level: 2), Volume(100, level: 3), Volume(64, muted: true), Volume(64, muted: true, kind: OutputKind.Headphones),
            Volume(100, level: 2, problem: "Can't boost this"), Volume(100, level: 2, problem: "No sound found"), Volume(100, level: 0, news: "Couldn't switch"), Volume(40, news: "Galaxy Buds2 Pro", kind: OutputKind.Headphones) }) Put(0, pill);
        Put(1, Bar(0, 220), 16); Put(1, Bar(110, 220), 16); Put(1, Bar(214, 220), 16); Put(1, Bar(110, 220, paused: true), 16); Put(1, Bar(110, 220, drag: .7), 16); Put(1, Bar(3700, 7200), 16); Put(1, Bar(5, null), 16);
        var speakers = Out("Speakers", OutputKind.Speaker); var buds = Out("Galaxy Buds2 Pro", OutputKind.Headphones); var tv = Out("Living room TV", OutputKind.Tv);
        Put(1, Row(0, speakers, buds)); Put(1, Row(1, speakers, buds, tv)); Put(1, Row(2, speakers, buds, tv, speakers, buds)); Put(1, Row(3, speakers, buds, tv, speakers, buds, tv)); Put(1, Row(3, speakers, buds, tv, speakers, buds, tv, speakers, buds));
        Put(1, Row(0, new("a", "Spotify"), new("b", "Chrome"))); Put(1, Row(2, new("a", "Spotify"), new("b", "Media Player"), new("c", "A long app name")));

        var marks = new List<ScrobbleMark>();
        ScrobbleMark Mark(ScrobbleNow state, bool over = false) { var mark = new ScrobbleMark { Margin = new Thickness(0) }; mark.Apply(state, pink, false); marks.Add(mark); if (over) mark.PointAt(true); return mark; }
        foreach (var mark in new[] { Mark(new(ScrobbleStage.Counting, .06, TimeSpan.FromSeconds(105))), Mark(new(ScrobbleStage.Counting, .8, TimeSpan.FromSeconds(22)), over: true), Mark(new(ScrobbleStage.Sent, 1)), Mark(new(ScrobbleStage.Sent, 1, Settled: true)),
            Mark(new(ScrobbleStage.Offline, 1)), Mark(new(ScrobbleStage.Skipped, 1)), Mark(new(ScrobbleStage.SignIn)) }) Put(2, mark);

        // Animations: one line per moment.
        var moving = new List<(FrameworkElement Part, double At)>();
        foreach (double at in new double[] { 0, 90, 180, 300, 450, 700 }) { var text = new MovingText(12, 16) { Width = 190 }; text.Set("Motorcycle", 600); now = 100000; text.Set("Motorcycle Boy", 600, true); moving.Add((text, at)); Put(2, text, 16); }
        foreach (double at in new double[] { 40, 90, 200 }) { var pill = Volume(100, level: 1); now = 200000; pill.Apply(new(100, false), OutputKind.Speaker, new(2), null, pink, true); moving.Add((pill, at + 100000)); Put(0, pill); }
        foreach (double at in new double[] { 100, 130 }) { var pill = Volume(100, level: 3); now = 300000; pill.Push(1); moving.Add((pill, at + 200000)); Put(0, pill); }
        now = 400000; Show();
        // Everything that moves is drawn at its own moment.
        const int scale = 2;
        foreach (var (part, at) in moving) { now = 100000 + at; part.InvalidateVisual(); part.UpdateLayout(); }
        var bitmap = new System.Windows.Media.Imaging.RenderTargetBitmap(660 * scale, 640 * scale, 96 * scale, 96 * scale, PixelFormats.Pbgra32); bitmap.Render(sheet);
        var encoder = new System.Windows.Media.Imaging.PngBitmapEncoder(); encoder.Frames.Add(System.Windows.Media.Imaging.BitmapFrame.Create(bitmap));
        Directory.CreateDirectory("obj"); using (var output = File.Create("obj/music-parts.png")) encoder.Save(output);
        MotionElement.Time = time;
        Console.WriteLine("Saved obj/music-parts.png");
    }
}
