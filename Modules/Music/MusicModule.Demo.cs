using System.IO;
using System.Windows;
using System.Windows.Media;
using System.Windows.Media.Imaging;
using System.Windows.Threading;
using AgyPet.Controls;
using AgyPet.Modules.Scrobbler;
using AgyPet.Native;

namespace AgyPet.Modules.Music;

public enum MusicDemoKind { Playing, PlayingNoAlbum, Paused, NoArt, Next, Transition, Expanded, ExpandedLowVolume, ExpandedMuted, ExpandedBoost, ExpandedTwoSources, ExpandedScrobbled, Scrobbled, LiveStream, LongText, MiniResume, MiniOpenApp }

// Settings → Demo: fixed states with generated covers, shown even while the module is off.
public sealed partial class MusicModule
{
    private NowPlayingState? _demo;
    private bool _demoExpanded;
    private OutputVolume? _demoVolume;
    private MusicBoost? _demoBoost;
    private string? _demoOutput;
    private ScrobbleNow? _demoScrobble;
    private IReadOnlyList<PillChoice> _demoApps = [];
    private static readonly AudioOutput[] _demoOutputs = [new("speakers", "Speakers", OutputKind.Speaker), new("buds", "Galaxy Buds", OutputKind.Headphones), new("tv", "Living room TV", OutputKind.Tv)];
    private readonly Dictionary<string, AlbumArt> _demoArt = new();
    private DispatcherTimer? _demoTimer;
    public bool IsDemo => _demo != null;
    public MusicDemoKind? DemoKind { get; private set; }
    private OutputVolume? CurrentVolume => IsDemo ? _demoVolume : _volume;
    private string? CurrentDevice => IsDemo ? null : _device;

    private static readonly MediaTrack DemoSong = new("Motorcycle Boy", "Fontaines D.C.", "Romance");
    private static readonly MediaTrack DemoNextSong = new("In the Modern World", "Fontaines D.C.", "Romance");
    private static readonly MediaTrack DemoLive = new("PSG vs Barcelona LIVE MATCH REACTION", "Markaroni", "");
    private static readonly MediaTrack DemoLong = new("Ishq Wala Love | 4K | Alia Bhatt, Sidharth Malhotra, Varun Dhawan | Neeti Mohan | Salim Merchant",
        "Sony Music India Official Channel", "Student of the Year (Original Motion Picture Soundtrack)");
    private static readonly MediaControls DemoControls = new(true, true, true, true);

    public void ShowDemo(MusicDemoKind kind)
    {
        _demoTimer?.Stop();
        EnsureDemoArt();
        DemoKind = kind;
        _demoExpanded = kind is MusicDemoKind.Expanded or MusicDemoKind.ExpandedLowVolume or MusicDemoKind.ExpandedMuted
            or MusicDemoKind.ExpandedBoost or MusicDemoKind.ExpandedTwoSources or MusicDemoKind.ExpandedScrobbled;
        _demoVolume = kind switch
        {
            MusicDemoKind.ExpandedLowVolume => new OutputVolume(36, false),
            MusicDemoKind.ExpandedMuted => new OutputVolume(64, true),
            MusicDemoKind.ExpandedBoost => new OutputVolume(100, false),
            _ => _demoExpanded ? new OutputVolume(64, false) : null
        };
        _demoBoost = new(kind == MusicDemoKind.ExpandedBoost ? 2 : 0);
        _demoOutput = kind == MusicDemoKind.ExpandedLowVolume ? "buds" : "speakers";
        _demoScrobble = kind == MusicDemoKind.ExpandedScrobbled ? new(ScrobbleStage.Sent, 1) : new(ScrobbleStage.Counting, 72 / 110.0, TimeSpan.FromSeconds(38));
        _demoApps = kind == MusicDemoKind.ExpandedTwoSources ? [new("demo", "Spotify"), new("demo-2", "Chrome")] : [];
        _demo = kind switch
        {
            MusicDemoKind.PlayingNoAlbum => Demo(DemoSong with { Album = "" }, "demo-heart", 72),
            MusicDemoKind.Paused => Demo(DemoSong, "demo-heart", 72) with { Form = NowPlayingForm.Paused },
            MusicDemoKind.NoArt => Demo(DemoSong with { Title = "Starburster" }, "demo-none", 72),
            MusicDemoKind.Next or MusicDemoKind.Transition => DemoSplit(),
            MusicDemoKind.ExpandedTwoSources => Demo(DemoSong, "demo-heart", 72) with { SessionCount = 2 },
            MusicDemoKind.LiveStream => Demo(DemoLive, "demo-live", null) with { Controls = DemoControls with { Next = false, Previous = false, Seek = false } },
            MusicDemoKind.LongText => Demo(DemoLong, "demo-heart", 40),
            MusicDemoKind.MiniResume => Demo(DemoSong, "demo-heart", 72) with { Form = NowPlayingForm.Paused },
            MusicDemoKind.MiniOpenApp => NowPlayingState.Hidden,
            _ => Demo(DemoSong, "demo-heart", 72),
        };
        if (kind == MusicDemoKind.Transition)
        {
            // Plays the swap once: the split for its usual 1.3 s, then the new song slides in.
            _demo = Demo(DemoSong, "demo-heart", 214);
            Publish(true);
            RunDemoSteps((TimeSpan.FromSeconds(1.2), DemoSplit), (NowPlayingTracker.SplitTime, () => Demo(DemoNextSong, "demo-portrait", 0)));
            return;
        }
        if (kind == MusicDemoKind.Scrobbled) { Publish(true); Sweep(); return; }
        Publish(true);
    }

    public void StopDemo()
    {
        if (_demo == null) return;
        _demoTimer?.Stop();
        _demo = null; _demoExpanded = false; _demoVolume = null; DemoKind = null;
        Publish(true); Schedule();
    }

    private void RunDemoSteps(params (TimeSpan After, Func<NowPlayingState> State)[] steps)
    {
        int index = 0;
        _demoTimer?.Stop();
        _demoTimer = new DispatcherTimer { Interval = steps[0].After };
        _demoTimer.Tick += (_, _) =>
        {
            if (_demo == null) { _demoTimer!.Stop(); return; }
            _demo = steps[index].State();
            Publish();
            if (++index == steps.Length) { _demoTimer!.Stop(); return; }
            _demoTimer!.Interval = steps[index].After;
        };
        _demoTimer.Start();
    }

    private static NowPlayingState Demo(MediaTrack track, string key, double? position, double duration = 220) => new(
        NowPlayingForm.Playing, "demo", "Spotify.exe", track, key,
        position is { } p ? p / duration : null, TimeSpan.FromSeconds(position ?? 0), TimeSpan.FromSeconds(position == null ? 0 : duration),
        DemoControls, null, null, 1, 0);

    private static NowPlayingState DemoSplit() =>
        Demo(DemoSong, "demo-heart", 220) with { Form = NowPlayingForm.Next, Progress = 1.0, NextTrack = DemoNextSong, NextTrackKey = "demo-portrait" };

    private void EnsureDemoArt()
    {
        if (_demoArt.Count > 0) return;
        _demoArt["demo-heart"] = Cover(300, 300, Color.FromRgb(120, 200, 230), Color.FromRgb(240, 90, 150));
        _demoArt["demo-portrait"] = Cover(300, 300, Color.FromRgb(70, 120, 200), Color.FromRgb(245, 235, 220));
        _demoArt["demo-live"] = Cover(640, 360, Color.FromRgb(30, 40, 60), Color.FromRgb(250, 190, 40));
        _demoArt["demo-none"] = new AlbumArt(null, null);
    }

    // A generated two-colour cover, run through the real decoder so it is cropped and tinted like live art.
    private static AlbumArt Cover(int width, int height, Color background, Color accent)
    {
        var visual = new DrawingVisual();
        using (var drawing = visual.RenderOpen())
        {
            drawing.DrawRectangle(new SolidColorBrush(background), null, new Rect(0, 0, width, height));
            double size = Math.Min(width, height);
            drawing.DrawEllipse(new SolidColorBrush(accent), null, new Point(width / 2.0, height / 2.0), size * 0.35, size * 0.3);
        }
        var bitmap = new RenderTargetBitmap(width, height, 96, 96, PixelFormats.Pbgra32);
        bitmap.Render(visual);
        var encoder = new PngBitmapEncoder();
        encoder.Frames.Add(BitmapFrame.Create(bitmap));
        using var stream = new MemoryStream();
        encoder.Save(stream);
        stream.Position = 0;
        return AlbumArtLoader.Decode(stream);
    }
}
