using System;
using System.Linq;
using System.Threading;
using System.Threading.Tasks;
using System.Windows.Threading;
using System.IO;
using System.Windows;
using System.Windows.Media;
using System.Windows.Media.Imaging;
using AgyPet.Modules.Music;
using MediaTimeline = AgyPet.Modules.Music.MediaTimeline;

static class MusicTests
{
    private static void Check(bool value, string message) { if (!value) throw new Exception("Music: " + message); }
    public static void Run()
    {
        Models(); Positions(); Paused(); Transitions(); Selection(); AppNames(); AppMatching(); Palette(); ArtLoader(); Module(); ModuleControls(); Outputs(); Switching(); Drawn(); RunDispatcher(ModuleArt); RunDispatcher(LateArt); VolumeAndMini();
        Console.WriteLine("Music: text cleaning, track identity, timeline, tracker (positions, pause grace, transitions, session choice), app matching, palette, album art loader, module, controls, volume bar and mini tests passed.");
    }

    private static readonly DateTimeOffset W0 = new(2026, 10, 21, 12, 0, 0, TimeSpan.Zero);
    private static TimeSpan S(double seconds) => TimeSpan.FromSeconds(seconds);
    private static DateTimeOffset Wall(TimeSpan now) => W0 + now;

    // A session snapshot whose timeline was reported at wall time `reported` (default: the start).
    private static MediaSessionSnapshot Snap(string id, string title, MediaPlaybackState state = MediaPlaybackState.Playing,
        double position = 0, double duration = 200, double reported = 0, string app = "Spotify.exe", bool seek = true) =>
        new(id, app, MediaTrack.Create(title, "Artist", "Album"), state, MediaKind.Music, 1.0,
            duration > 0 ? new MediaTimeline(TimeSpan.Zero, S(duration), S(position), W0 + S(reported)) : MediaTimeline.Unknown with { LastUpdated = W0 + S(reported) },
            new MediaControls(true, true, true, seek));

    private static NowPlayingState Up(NowPlayingTracker tracker, double now, params MediaSessionSnapshot[] sessions) =>
        tracker.Update(sessions, sessions.FirstOrDefault()?.SessionId, S(now), Wall(S(now)));

    private static bool Near(TimeSpan actual, double seconds) => Math.Abs(actual.TotalSeconds - seconds) < 0.01;

    private static void Positions()
    {
        var tracker = new NowPlayingTracker();
        Check(tracker.Update(Array.Empty<MediaSessionSnapshot>(), null, S(0), W0).Form == NowPlayingForm.Hidden && tracker.NextTick(S(0)) == null, "nothing playing: hidden, no timer");
        var state = Up(tracker, 0, Snap("s1", "A", position: 10));
        Check(state.Form == NowPlayingForm.Playing && state.Progress is { } p && Math.Abs(p - 0.05) < 0.001, "progress from the timeline");
        Check(tracker.NextTick(S(0)) == S(1), "one-second tick while the arc moves");
        Check(Near(tracker.Tick(S(5)).Position, 15), "position extrapolates while playing");

        tracker = new NowPlayingTracker();
        Check(Near(Up(tracker, 20, Snap("s1", "A", position: 10, reported: 0)).Position, 30), "a stale report is aged by wall time");
        Check(Near(tracker.Tick(S(500)).Position, 200), "position clamps to the duration");

        tracker = new NowPlayingTracker();
        Up(tracker, 0, Snap("s1", "A", position: 10, seek: true));
        state = Up(tracker, 5, Snap("s1", "A", duration: 0, reported: 5));
        Check(state.Progress == null && !state.CanSeek, "a lost timeline hides the arc and disables seeking");
        state = Up(tracker, 6, Snap("s1", "A", position: 16, reported: 6));
        Check(state.Progress == null, "the arc stays hidden for the rest of the song once its timeline was lost");
        state = Up(tracker, 7, Snap("s1", "B", position: 0, reported: 7));
        Check(state.Progress != null && state.CanSeek, "the next song starts with a fresh timeline");

        tracker = new NowPlayingTracker();
        state = Up(tracker, 0, Snap("s1", "Live", duration: 0));
        Check(state.Progress == null && !state.CanSeek && tracker.NextTick(S(0)) == null, "unknown duration: no arc, no seek, no tick");
    }

    private static void Paused()
    {
        var tracker = new NowPlayingTracker();
        Up(tracker, 0, Snap("s1", "A", position: 10));
        var state = Up(tracker, 10, Snap("s1", "A", MediaPlaybackState.Paused, position: 10, reported: 0));
        Check(state.Form == NowPlayingForm.Paused && Near(state.Position, 20), "pause freezes the extrapolated position when the report is unchanged");
        Check(Near(tracker.Tick(S(25)).Position, 20), "paused position does not move");
        Check(tracker.NextTick(S(25)) == S(40), "next tick is the paused-hide deadline");
        Check(tracker.Tick(S(40)).Form == NowPlayingForm.Hidden, "paused media hides after 30 s");
        state = Up(tracker, 50, Snap("s1", "A", MediaPlaybackState.Playing, position: 10, reported: 0));
        Check(state.Form == NowPlayingForm.Playing && Near(state.Position, 20), "resume continues from the frozen position");

        tracker = new NowPlayingTracker();
        Up(tracker, 0, Snap("s1", "A"));
        Up(tracker, 1, Snap("s1", "A", MediaPlaybackState.Paused, reported: 1));
        tracker.SetHovered(true, S(2));
        Check(tracker.Tick(S(100)).Form == NowPlayingForm.Paused && tracker.NextTick(S(100)) == null, "hover holds paused media");
        tracker.SetHovered(false, S(100));
        Check(tracker.Tick(S(129)).Form == NowPlayingForm.Paused && tracker.Tick(S(130)).Form == NowPlayingForm.Hidden, "grace restarts after hover");

        tracker = new NowPlayingTracker();
        Check(Up(tracker, 100, Snap("s1", "A", MediaPlaybackState.Paused, reported: 0)).Form == NowPlayingForm.Hidden, "media paused long before it was first seen stays hidden");
        Check(Up(tracker, 101, Snap("s2", "B", MediaPlaybackState.Paused, reported: 90)).SessionId == "s2" && tracker.NextTick(S(101)) == S(120), "recently paused media gets the rest of its grace");

        tracker = new NowPlayingTracker { PausedHide = null };
        Up(tracker, 0, Snap("s1", "A", MediaPlaybackState.Paused));
        Check(tracker.Tick(S(3600)).Form == NowPlayingForm.Paused, "never hide keeps paused media");

        tracker = new NowPlayingTracker();
        Up(tracker, 0, Snap("s1", "A"));
        Check(Up(tracker, 1, Snap("s1", "A", MediaPlaybackState.Changing)).Form == NowPlayingForm.Playing, "a short Changing keeps playing");
        Check(tracker.Tick(S(3)).Form == NowPlayingForm.Paused, "a long Changing counts as paused");
        Check(Up(tracker, 4, Snap("s1", "A", MediaPlaybackState.Stopped)).Form == NowPlayingForm.Hidden, "stopped hides at once");
    }

    private static void Transitions()
    {
        var tracker = new NowPlayingTracker();
        Up(tracker, 0, Snap("s1", "A"));
        var state = Up(tracker, 10, Snap("s1", "B", reported: 10));
        Check(state.Form == NowPlayingForm.Playing && state.Track.Title == "A" && state.Progress == 1.0, "settling keeps the old song with a full arc");
        Check(tracker.NextTick(S(10)) == S(10.25), "settle deadline");
        Check(tracker.Tick(S(10.25)).Form == NowPlayingForm.Playing, "waits for the album art");
        tracker.ArtReady("x", S(10.3));
        state = tracker.ArtReady(Snap("s1", "B").TrackKey, S(10.3));
        Check(state.Form == NowPlayingForm.Next && state.Track.Title == "A" && state.NextTrack?.Title == "B" && state.NextTrackKey != null, "split shows old and new");
        Check(tracker.NextTick(S(10.3)) == S(11.6), "split lasts 1.3 s");
        state = tracker.Tick(S(11.6));
        Check(state.Form == NowPlayingForm.Playing && state.Track.Title == "B" && state.NextTrack == null && state.Progress < 0.02, "swap to the new song");

        tracker = new NowPlayingTracker();
        Up(tracker, 0, Snap("s1", "A"));
        Up(tracker, 10, Snap("s1", "B", reported: 10));
        Check(tracker.Tick(S(11.2)).Form == NowPlayingForm.Next, "art wait gives up after 1.2 s");

        tracker = new NowPlayingTracker();
        Up(tracker, 0, Snap("s1", "A"));
        Check(Up(tracker, 5, Snap("s1", "") with { Track = MediaTrack.Empty }).Track.Title == "A" && tracker.NextTick(S(5)) == S(6), "an empty partial update keeps the song without starting a transition");
        Up(tracker, 5.1, Snap("s1", "B")); tracker.ArtReady(Snap("s1", "B").TrackKey, S(5.2));
        Check(tracker.Tick(S(5.35)).Form == NowPlayingForm.Next, "the full update then transitions");

        tracker = new NowPlayingTracker();
        Up(tracker, 0, Snap("s1", "A"));
        Up(tracker, 10, Snap("s1", "B")); tracker.ArtReady(Snap("s1", "B").TrackKey, S(10.3));
        Up(tracker, 10.5, Snap("s1", "C"));
        Check(tracker.State.Form == NowPlayingForm.Playing && tracker.State.Track.Title == "A", "a change mid-split restarts the transition once");
        tracker.ArtReady(Snap("s1", "C").TrackKey, S(10.8));
        Check(tracker.State.Form == NowPlayingForm.Next && tracker.State.NextTrack?.Title == "C", "restarted split shows the latest song");
        state = Up(tracker, 11, Snap("s1", "D"));
        Check(state.Form == NowPlayingForm.Playing && state.Track.Title == "D", "a second mid-split change stops animating");

        foreach (var (name, setup) in new (string, Action<NowPlayingTracker>)[]
        {
            ("hovered", t => t.SetHovered(true, S(1))),
            ("transition setting off", t => t.ShowTransition = false),
        })
        {
            tracker = new NowPlayingTracker();
            Up(tracker, 0, Snap("s1", "A"));
            setup(tracker);
            Check(Up(tracker, 10, Snap("s1", "B")).Track.Title == "B", "no transition when " + name);
        }
        tracker = new NowPlayingTracker();
        Up(tracker, 0, Snap("s1", "A", MediaPlaybackState.Paused));
        Check(Up(tracker, 1, Snap("s1", "B", MediaPlaybackState.Paused)).Track.Title == "B", "no transition while paused");
        tracker = new NowPlayingTracker();
        Check(Up(tracker, 0, Snap("s1", "A")).Form == NowPlayingForm.Playing, "first appearance is not a transition");
    }

    private static void Selection()
    {
        var tracker = new NowPlayingTracker();
        var one = Snap("s1", "One"); var two = Snap("s2", "Two", app: "Brave");
        tracker.Update(new[] { one }, null, S(0), W0);
        var state = tracker.Update(new[] { one, two }, "s2", S(5), Wall(S(5)));
        Check(state.SessionId == "s2" && state.SessionCount == 2 && state.SessionIndex == 1, "Windows' current session when it is playing");
        state = tracker.Update(new[] { one, two }, null, S(6), Wall(S(6)));
        Check(state.SessionId == "s2", "else the most recently started");
        Check(tracker.CycleSession(S(7), -1).SessionId == "s1" && tracker.CycleSession(S(7), -1).SessionId == "s2", "cycling backwards wraps round");
        state = tracker.CycleSession(S(7));
        Check(state.SessionId == "s1", "cycling picks the next session"); 
        state = tracker.Update(new[] { one, two }, "s2", S(8), Wall(S(8)));
        Check(state.SessionId == "s1", "a manual pick sticks over Windows' choice");
        state = tracker.Update(new[] { one with { State = MediaPlaybackState.Stopped }, two }, "s2", S(9), Wall(S(9)));
        Check(state.SessionId == "s2" && state.SessionCount == 1, "the pick is released when its session stops");

        tracker = new NowPlayingTracker();
        tracker.Update(new[] { Snap("s1", "One", MediaPlaybackState.Paused) }, null, S(0), W0);
        state = tracker.Update(new[] { Snap("s1", "One", MediaPlaybackState.Paused), Snap("s2", "Two", MediaPlaybackState.Paused, reported: 5) }, null, S(5), Wall(S(5)));
        Check(state.SessionId == "s2" && state.Form == NowPlayingForm.Paused, "no current session: the latest paused");
        Check(tracker.Tick(S(31)).SessionCount == 1, "sessions paused past the grace are not counted");

        tracker = new NowPlayingTracker();
        tracker.SetIgnored(new[] { "brave" });
        Check(tracker.Update(new[] { Snap("s2", "Two", app: "Brave") }, "s2", S(0), W0).Form == NowPlayingForm.Hidden, "ignored apps are not shown");
    }

    private static void AppNames()
    {
        Check(AgyPet.Modules.Music.MusicModule.AppName("Spotify.exe") == "Spotify", "exe AUMID");
        Check(MusicModule.AppName("SpotifyAB.SpotifyMusic_zpdnekdrzrea0!Spotify") == "Spotify", "packaged AUMID");
        Check(MusicModule.AppName("Brave") == "Brave" && MusicModule.AppName("chrome") == "Chrome", "browser AUMID");
        Check(MusicModule.AppName("F0DC299D809B9700") == "Media" && MusicModule.AppName("") == "Media", "hashed or empty AUMID");
    }

    private static void Module()
    {
        var settings = AgyPet.Config.SettingsService.Instance;
        settings.UpdateMusic(m => { m.Enabled = true; m.IgnoredApps = new(); m.PausedHideSeconds = 30; m.ShowTransition = true; });
        var now = TimeSpan.Zero; var fake = new FakeMediaSource(); var activated = new List<string>();
        var module = new MusicModule(new MusicServices { Clock = () => now, WallClock = () => Wall(now), UseSystemEvents = false,
            CreateSource = _ => Task.FromResult<IMediaSource?>(fake), Activate = (app, _) => activated.Add(app),
            ResolveAudioApp = (_, _) => null, ReadAudio = _ => AgyPet.Native.AppAudio.None, ResolveAppName = MusicModule.AppName });
        int changes = 0; module.PresentationChanged += (_, _) => changes++;
        module.Start();
        Check(module.Presentation.Visibility == AgyPet.Modules.CardVisibility.Hidden && module.Status == "No media playing", "hidden with no sessions");

        fake.Sessions = new[] { Snap("s1", "Motorcycle Boy", position: 10) }; fake.CurrentSessionId = "s1"; fake.Raise();
        var presentation = module.Presentation;
        Check(presentation.Visibility == AgyPet.Modules.CardVisibility.Normal && module.IsTimerRunning && module.Status == "Spotify · Playing", "appears while playing");
        now = S(3); changes = 0; module.Evaluate();
        Check(changes == 1 && module.Presentation.ContentKey == presentation.ContentKey, "ticks refresh in place");
        module.Evaluate();
        Check(changes == 1, "no refresh without a visible change");

        var view = (AgyPet.Controls.MusicCardView)module.CreateContentView(); module.ApplyContent(view);
        Check(view.Title == "Motorcycle Boy" && view.Artist == "Artist" && view.Time.StartsWith("0:13 / 3:20"), "plain view text");

        module.SetHovered(true);
        Check(module.Presentation.Visibility == AgyPet.Modules.CardVisibility.Expanded, "hover expands");
        module.SetHovered(false);

        module.TogglePlayPause(); module.Next(); module.Previous(); module.Seek(0.5); module.OnCardClicked();
        Check(string.Join(",", fake.Commands) == "toggle s1,next s1,previous s1,seek s1 100" && activated.SingleOrDefault() == "Spotify.exe", "commands route to the shown session");
        fake.Commands.Clear();
        fake.Sessions = new[] { Snap("s1", "Live", duration: 0, seek: true) with { Controls = new MediaControls(true, false, false, true) } }; fake.Raise();
        module.Next(); module.Seek(0.5);
        Check(fake.Commands.Count == 0, "unsupported commands are not sent");

        fake.Sessions = new[] { Snap("s1", "Live", MediaPlaybackState.Paused, duration: 0) }; fake.Raise();
        Check(module.Presentation.ContentKey.StartsWith("Paused|"), "pausing changes the content key");
        settings.UpdateMusic(m => m.IgnoredApps = new() { "Spotify.exe" });
        Check(module.Presentation.Visibility == AgyPet.Modules.CardVisibility.Hidden, "ignoring the app hides it at once");
        settings.UpdateMusic(m => m.IgnoredApps = new());

        settings.MusicEnabled = false;
        Check(module.Presentation.Visibility == AgyPet.Modules.CardVisibility.Hidden && fake.Disposed && !module.IsTimerRunning, "disabling drops the source");
        module.Stop();
    }

    private static void Models()
    {
        Check(MediaText.Clean(null) == "" && MediaText.Clean("   ") == "", "empty text");
        Check(MediaText.Clean("  Motorcycle \t Boy \n") == "Motorcycle Boy", "collapse whitespace");
        Check(MediaText.Clean("Song‮⁦​\u0007Title") == "SongTitle", "strip bidi, zero-width and control characters");
        string longText = MediaText.Clean(new string('x', 500));
        Check(longText.Length == MediaText.MaxLength && longText.EndsWith("…"), "cap long text");
        string emoji = MediaText.Clean(new string('x', MediaText.MaxLength - 2) + "😀😀😀");
        Check(!char.IsHighSurrogate(emoji[^2]), "cap never splits a surrogate pair");

        var track = MediaTrack.Create("Motorcycle Boy", "Fontaines D.C.", "Romance");
        Check(!track.IsEmpty && MediaTrack.Empty.IsEmpty, "empty track");
        var a = Snapshot("s1", "Spotify.exe", track, MediaPlaybackState.Playing);
        Check(a.TrackKey == Snapshot("s9", "Spotify.exe", track, MediaPlaybackState.Paused).TrackKey, "track key ignores session and state");
        Check(a.TrackKey != Snapshot("s1", "Chrome", track, MediaPlaybackState.Playing).TrackKey, "track key includes the app");
        Check(a.TrackKey != Snapshot("s1", "Spotify.exe", track with { Album = "" }, MediaPlaybackState.Playing).TrackKey, "track key includes the album");
        Check(a.IsActive && !Snapshot("s1", "x", track, MediaPlaybackState.Stopped).IsActive, "active states");

        Check(!MediaTimeline.Unknown.HasDuration && MediaTimeline.Unknown.Duration == TimeSpan.Zero, "unknown duration");
        var timeline = new MediaTimeline(TimeSpan.Zero, TimeSpan.FromSeconds(220), TimeSpan.FromSeconds(72), DateTimeOffset.Now);
        Check(timeline.HasDuration && timeline.Duration == TimeSpan.FromSeconds(220), "known duration");
    }

    private static MediaSessionSnapshot Snapshot(string id, string app, MediaTrack track, MediaPlaybackState state) =>
        new(id, app, track, state, MediaKind.Music, 1.0, MediaTimeline.Unknown, MediaControls.None);

    private static void AppMatching()
    {
        Check(AgyPet.Native.AppDisplayNames.Lookup("") == null && AgyPet.Native.AppDisplayNames.Lookup("No.Such.App_0000000000000!App") == null
            && AgyPet.Native.AppDisplayNames.Lookup(@"..\..\Windows") == null, "unknown or path-like app IDs have no shell name");
        Check(MediaAppMatch.Parse("Spotify.exe") == new MediaAppMatch.AppIdentity("Spotify", null, false), "exe AUMID");
        Check(MediaAppMatch.Parse("SpotifyAB.SpotifyMusic_zpdnekdrzrea0!Spotify") == new MediaAppMatch.AppIdentity(null, "SpotifyAB.SpotifyMusic_zpdnekdrzrea0", false), "packaged AUMID");
        Check(MediaAppMatch.Parse("Brave").Exe == "brave" && MediaAppMatch.Parse("MSEdge").Exe == "msedge", "browser AUMIDs map to their exe");
        Check(MediaAppMatch.Parse("F0DC299D809B9700").Hashed && MediaAppMatch.Parse("").Exe == null, "hashed and empty AUMIDs");

        var spotify = new AppWindowInfo(1, 10, "Spotify", null, "Spotify Premium");
        var braveOther = new AppWindowInfo(2, 20, "brave", null, "Inbox - Mail");
        var braveSong = new AppWindowInfo(3, 20, "brave", null, "Motorcycle Boy - YouTube - Brave");
        var firefox = new AppWindowInfo(4, 30, "firefox", null, "Mere Bina Full Video - YouTube — Mozilla Firefox");
        var windows = new[] { spotify, braveOther, braveSong, firefox };
        Check(MediaAppMatch.BestWindow("Spotify.exe", "Anything", windows) == spotify, "desktop app's window");
        Check(MediaAppMatch.BestWindow("Brave", "Motorcycle Boy", windows) == braveSong, "the browser window naming the song wins");
        Check(MediaAppMatch.BestWindow("Brave", "Unlisted", windows) == braveOther, "else the browser's first window");
        Check(MediaAppMatch.BestWindow("F0DC299D809B9700", "Mere Bina Full Video", windows) == firefox, "a hashed AUMID is found by the song in a title");
        Check(MediaAppMatch.BestWindow("FEDCBA9876543210", "Nowhere", windows) == null && MediaAppMatch.BestWindow("Other.exe", "x", windows) == null, "no window, no guess");

        var hashed = MediaAppMatch.ProcessFilter("F0DC299D809B9700", "Mere Bina Full Video", windows)!;
        Check(hashed("firefox", null) && !hashed("brave", null), "a hashed AUMID borrows the titled window's process for audio");
        var packaged = MediaAppMatch.ProcessFilter("SpotifyAB.SpotifyMusic_zpdnekdrzrea0!Spotify", "x", windows)!;
        Check(packaged("Spotify", "SpotifyAB.SpotifyMusic_zpdnekdrzrea0") && !packaged("Spotify", null), "packaged apps match by package family");
        Check(MediaAppMatch.ProcessFilter("0123456789ABCDEF", "Nowhere", windows) == null, "unidentified app: no volume");
        // Once found by title, a hashed AUMID's process is remembered for when its tab is in the background.
        var remembered = MediaAppMatch.ProcessFilter("F0DC299D809B9700", "Background tab song", windows);
        Check(remembered != null && remembered("firefox", null), "a hashed AUMID's process is remembered");
        Check(MediaAppMatch.BestWindow("F0DC299D809B9700", "Background tab song", windows) == firefox, "and its window too");
    }

    // Expanded-only volume reads, cached app matching, and seeks relative to the timeline start.
    private static void ModuleControls()
    {
        var settings = AgyPet.Config.SettingsService.Instance;
        settings.UpdateMusic(m => { m.Enabled = true; m.IgnoredApps = new(); });
        var now = TimeSpan.Zero; var fake = new FakeMediaSource();
        int resolves = 0, reads = 0; AgyPet.Native.OutputVolume? volume = new(55, false); string? device = "Speakers (Realtek(R) Audio)";
        var module = new MusicModule(new MusicServices { Clock = () => now, WallClock = () => Wall(now), UseSystemEvents = false,
            CreateSource = _ => Task.FromResult<IMediaSource?>(fake), Activate = (_, _) => { },
            ResolveAudioApp = (_, _) => { resolves++; return (_, _) => true; }, ReadAudio = _ => { reads++; return new AgyPet.Native.AppAudio(volume, device); }, ResolveAppName = MusicModule.AppName });
        module.Start();
        var song = Snap("s1", "A", position: 50) with { Timeline = new MediaTimeline(S(10), S(210), S(60), W0) };
        fake.Sessions = new[] { song }; fake.CurrentSessionId = "s1"; fake.Raise();
        module.Evaluate();
        Check(reads == 0 && module.Volume == null, "no volume reads while collapsed");
        module.SetHovered(true);
        Check(reads == 1 && module.Volume == new AgyPet.Native.OutputVolume(55, false) && module.Device == device, "volume and output device read on expanding");
        now = S(1); module.Evaluate(); now = S(2); module.Evaluate();
        Check(reads == 3 && resolves == 1, "volume re-read each tick; app matching cached");
        volume = null; now = S(3); module.Evaluate();
        Check(module.Volume == null && module.Device == device, "an unmatched app has no volume ring but still names the device");
        module.SetHovered(false); now = S(4); module.Evaluate();
        Check(reads == 4, "reads stop when collapsed");

        module.Seek(0.5);
        Check(fake.Commands.LastOrDefault() == "seek s1 110", $"seek adds the timeline start ({fake.Commands.LastOrDefault()})");
        settings.MusicEnabled = false;
        module.Stop();
    }

    // What Windows says about each output, and the short names pod gives them.
    private static void Outputs()
    {
        static AgyPet.Native.AppAudioVolume.OutputFacts Fact(string id, string description, string device, string bus, int form = 1) => new(id, description, device, bus, form);
        string Names(params AgyPet.Native.AppAudioVolume.OutputFacts[] facts) => string.Join(", ", AgyPet.Native.AppAudioVolume.Describe(facts).Select(o => o.Name + ":" + o.Kind));
        var own = Fact("1", "Speakers", "Qualcomm(R) Aqstic(TM) Audio Adapter Device", "AUCD"); var fx = Fact("2", "Speakers", "FxSound Audio Enhancer", "ROOT");
        Check(Names(fx, own) == "FxSound:Speaker, Speakers:Speaker", "two \"Speakers\": the PC's own keeps the name (" + Names(fx, own) + ")");
        Check(Names(own, Fact("3", "Headphones", "Galaxy Buds2 Pro", "BTHENUM", 3)) == "Speakers:Speaker, Galaxy Buds2 Pro:Headphones", "Bluetooth goes by its own name");
        Check(Names(Fact("4", "LG TV", "Intel(R) Display Audio", "HDAUDIO", 9)) == "LG TV:Tv", "a TV");
        Check(Names(Fact("5", "Headphones", "Same", "USB", 3), Fact("6", "Headphones", "Same", "USB", 3)) == "Same:Headphones, Same 2:Headphones", "two of the same are numbered");
        foreach (int count in new[] { 2, 3, 4, 5, 6, 8 })
        {
            var widths = AgyPet.Controls.PillRow.Widths(count, 1, icons: true);
            Check(Math.Abs(widths.Sum() - 184) < .001 && widths[1] >= 63.9 && widths[0] >= 16, $"{count} outputs fit, and the one in use has room for its name ({widths[1]})");
        }
    }

    private static void Switching() => RunDispatcher(async () =>
    {
        var settings = AgyPet.Config.SettingsService.Instance;
        settings.UpdateMusic(m => { m.Enabled = true; m.IgnoredApps = new(); m.AllowBoost = true; m.Boost = new(); });
        var now = TimeSpan.Zero; var fake = new FakeMediaSource { CurrentSessionId = "s1" };
        string playsOn = "speakers", main = "speakers"; bool active = true, works = true, follows = true; int percent = 100; var switched = new List<string>(); var set = new List<string>();
        var outputs = new List<AgyPet.Native.AudioOutput> { new("speakers", "Speakers", AgyPet.Controls.OutputKind.Speaker), new("buds", "Galaxy Buds", AgyPet.Controls.OutputKind.Headphones) };
        var module = new MusicModule(new MusicServices { Clock = () => now, WallClock = () => Wall(now), UseSystemEvents = false,
            CreateSource = _ => Task.FromResult<IMediaSource?>(fake), ResolveAudioApp = (_, _) => (_, _) => true, ResolveAppName = MusicModule.AppName,
            ReadAudio = app => app == null ? new(new(percent, false), null, main) : new(new(percent, false), null, playsOn, active),
            ListOutputs = () => outputs.ToList(), SwitchOutput = id => { switched.Add(id); if (!works) return false; main = id; if (follows && active) playsOn = id; return true; },
            SetDeviceVolume = (device, to, _) => { set.Add($"{device} {to}"); percent = to; return true; },
            Delay = _ => Task.Delay(1), Scrobbler = () => null,
            CreateBoost = () => new(new AgyPet.Boost.BoostServices { UseTimer = false, Playing = _ => [] }) });
        module.Start();
        fake.Sessions = new[] { Snap("s1", "A", position: 10) }; fake.Raise();
        module.SetHovered(true);
        var card = (AgyPet.Controls.MusicCardView)module.CreateContentView();
        void Apply() => module.ApplyContent(card);
        async Task Settle() { for (int i = 0; i < 400 && module.IsSwitching; i++) await Task.Delay(5); Check(!module.IsSwitching, "switching ends"); Apply(); }
        Apply();
        Check(card.ShowsOutputs && card.Outputs.Selected == 0 && card.Outputs.Choices.Count == 2 && card.Volume.Kind == AgyPet.Controls.OutputKind.Speaker, "both outputs, and which one is in use");

        module.SwitchOutput("buds"); Apply();
        Check(card.Outputs.Selected == 1, "the click shows at once");
        await Settle();
        Check(module.OutputInUse == "buds" && card.Volume.Kind == AgyPet.Controls.OutputKind.Headphones && card.Volume.Words == "", "and stays when the sound has moved");
        module.SwitchOutput("buds"); module.SwitchOutput("gone"); await Settle();
        Check(switched.Count == 1, "nothing to do for the one in use, or one that has gone");
        works = false; module.SwitchOutput("speakers"); await Settle();
        Check(module.OutputInUse == "buds" && card.Volume.Words == "Couldn't switch", "Windows refuses: back, and says so");
        now += S(3); module.Evaluate(); Apply(); Check(card.Volume.Words == "", "for a moment");
        works = true; follows = false; module.SwitchOutput("speakers"); await Settle();
        Check(module.OutputInUse == "buds" && card.Volume.Words == "Couldn't switch", "an app tied to one output doesn't follow");
        now += S(3); main = "buds"; active = false; module.Evaluate(); module.SwitchOutput("speakers"); await Settle();
        Check(module.OutputInUse == "speakers", "a paused app will play on the new output, so that's the one in use");
        active = follows = true; playsOn = "speakers"; module.Evaluate();
        outputs.Add(new("tv", "LG TV", AgyPet.Controls.OutputKind.Tv)); playsOn = "tv"; module.Evaluate(); Apply();
        Check(card.Volume.Words == "LG TV" && card.Outputs.Choices.Count == 3, "something was plugged in and took over: its name for a moment");
        now += S(3); module.Evaluate(); Apply(); Check(card.Volume.Words == "", "then not any more");

        if (MusicModule.BoostSupported)
        {
            module.ToggleBoost(); Apply();
            Check(settings.Music.Boost["tv"] is { On: true, Level: AgyPet.Config.BoostLevel.Medium } && card.Volume.ShownLevel == 2 && set.Count == 0, "the bolt: medium the first time, and the volume isn't touched");
            module.ChangeBoost(3); module.ToggleBoost(); Check(!settings.Music.Boost["tv"].On, "off");
            module.ToggleBoost(); Check(settings.Music.Boost["tv"] is { On: true, Level: AgyPet.Config.BoostLevel.High }, "and back to the level it had");
            playsOn = "buds"; module.Evaluate(); Apply(); Check(card.Volume.ShownLevel == 0, "other outputs keep their own"); playsOn = "tv"; module.Evaluate();
            module.SetVolume(80); Apply(); Check(!settings.Music.Boost["tv"].On && set[^1] == "tv 80" && !card.Volume.ShowsBolt, "dragging below 100 % turns it off");
            module.ToggleBoost(); Check(!settings.Music.Boost["tv"].On, "which is the only place it works");
            module.SetVolume(100); Apply(); Check(card.Volume.ShowsBolt && card.Volume.ShownLevel == 0, "it doesn't come back by itself");
            settings.UpdateMusic(m => m.AllowBoost = false); Apply(); Check(!card.Volume.ShowsBolt, "not allowed: the volume ends at 100 %");
        }
        settings.UpdateMusic(m => { m.AllowBoost = true; m.Boost = new(); });

        // Apps: names side by side up to three, arrows after that.
        fake.Sessions = new[] { Snap("s1", "A"), Snap("s2", "B") with { AppId = "chrome" } }; fake.Raise(); Apply();
        Check(card.ShowsApps && !card.ShowsSourcePill && card.Apps.Choices.Select(a => a.Name).SequenceEqual(new[] { "Spotify", "Chrome" }) && card.Apps.Selected == 0, "two apps by name");
        module.SelectSession("s2"); Apply(); Check(module.State.Track.Title == "B" && card.Apps.Selected == 1, "a click shows the other one");
        fake.Sessions = new[] { Snap("s1", "A"), Snap("s2", "B"), Snap("s3", "C"), Snap("s4", "D") }; fake.Raise(); Apply();
        Check(!card.ShowsApps && card.ShowsSourcePill, "four apps: arrows");
        module.Stop(); settings.MusicEnabled = false;
    });

    // The bar and the moving letters, without a window.
    private static void Drawn()
    {
        var bar = new AgyPet.Controls.MusicSeekBar(); double sought = -1; bar.SeekCommitted += f => sought = f;
        bar.Apply(S(72.6), S(220), canSeek: true, paused: false, move: false);
        Check(bar.Played == "1:12" && bar.Left == "-2:28" && bar.ShowsTimes && bar.Thickness == 9, $"the two times add up ({bar.Played}, {bar.Left})");
        Check(AgyPet.Controls.MusicSeekBar.PlayedWeight(0) == 300 && AgyPet.Controls.MusicSeekBar.PlayedWeight(1) == 900 && AgyPet.Controls.MusicSeekBar.LeftWeight(1) == 300, "the weight moves across");
        bar.Preview(.5); Check(bar.Played == "1:50" && bar.Thickness == 16 && sought < 0, "dragging: both times follow, nothing is sent yet");
        bar.Apply(S(73), S(220), canSeek: true, paused: true, move: false); Check(bar.Fraction == .5, "the song playing on doesn't move it");
        bar.Apply(S(3700), S(7200), canSeek: false, paused: true, move: false);
        Check(!bar.IsDragging && bar.Played == "1:01:40" && bar.Thickness == 5, "it can't be moved, so dragging ends; hours; paused is thinner");
        bar.Apply(S(10), null, canSeek: true, paused: false, move: false); Check(!bar.ShowsTimes && !bar.CanSeek, "no length: only the line");

        Check(AgyPet.Controls.MovingLine.WeightAt(0, 600) == 100 && AgyPet.Controls.MovingLine.WeightAt(208, 600) == 900 && AgyPet.Controls.MovingLine.WeightAt(520, 600) == 600, "a letter goes from 100 to 900 to its own weight");
    }

    private static void Palette()
    {
        Check(ArtPalette.FromPixels(Array.Empty<byte>()) == null, "no pixels, no colour");
        Check(ArtPalette.FromPixels(Solid(Colors.Gray, 100)) == ArtPalette.Neutral, "greyscale art is neutral");
        var red = ArtPalette.FromPixels(Solid(Color.FromRgb(200, 30, 40), 100))!.Value;
        var (hue, _, lightness) = Hsl(red);
        Check((hue < 10 || hue > 350) && lightness >= 0.75, $"red art gives a light red tint ({red})");
        var design = ArtPalette.Tint(Color.FromRgb(143, 209, 246));
        Check(Math.Abs(design.R - 143) <= 4 && Math.Abs(design.G - 209) <= 4 && Math.Abs(design.B - 246) <= 4, $"the design's blue survives ({design})");
        for (int h = 0; h < 360; h += 15)
            Check(ArtPalette.ContrastWithBlack(ArtPalette.Tint(ArtPalette.FromHsl(h, 1, 0.3))) >= ArtPalette.MinContrast, $"hue {h} stays readable with black text");
        var mixed = Solid(Color.FromRgb(20, 160, 60), 30).Concat(Solid(Colors.White, 60)).Concat(Solid(Colors.Black, 10)).ToArray();
        var (green, _, _) = Hsl(ArtPalette.FromPixels(mixed)!.Value);
        Check(green > 120 && green < 150, "white and black backgrounds don't drown the art's colour");
    }

    private static (double H, double S, double L) Hsl(Color c) => ArtPalette.ToHsl(c.R / 255.0, c.G / 255.0, c.B / 255.0);

    private static byte[] Solid(Color color, int count) =>
        Enumerable.Range(0, count).SelectMany(_ => new[] { color.B, color.G, color.R, (byte)255 }).ToArray();

    // A PNG for tests and previews: a two-colour image of the given size.
    public static byte[] Png(int width, int height, Color background, Color accent)
    {
        var visual = new DrawingVisual();
        using (var drawing = visual.RenderOpen())
        {
            drawing.DrawRectangle(new SolidColorBrush(background), null, new Rect(0, 0, width, height));
            drawing.DrawEllipse(new SolidColorBrush(accent), null, new Point(width / 2.0, height / 2.0), Math.Min(width, height) * 0.35, Math.Min(width, height) * 0.3);
        }
        var bitmap = new RenderTargetBitmap(width, height, 96, 96, PixelFormats.Pbgra32);
        bitmap.Render(visual);
        var encoder = new PngBitmapEncoder();
        encoder.Frames.Add(BitmapFrame.Create(bitmap));
        using var output = new MemoryStream();
        encoder.Save(output);
        return output.ToArray();
    }

    public static Func<CancellationToken, Task<Stream?>> Thumbnail(byte[] bytes, Action? opened = null) =>
        _ => { opened?.Invoke(); return Task.FromResult<Stream?>(new MemoryStream(bytes)); };

    private static void ArtLoader()
    {
        var art = AlbumArtLoader.Decode(new MemoryStream(Png(640, 360, Color.FromRgb(20, 60, 200), Color.FromRgb(240, 100, 160))));
        Check(art.Image is { IsFrozen: true, PixelWidth: AlbumArtLoader.PixelSize, PixelHeight: 288 } && art.Tint != null,
            "16:9 art keeps its aspect, longest side 512, frozen, with a tint");
        var small = AlbumArtLoader.Decode(new MemoryStream(Png(40, 50, Colors.Orange, Colors.Purple)));
        Check(small.Image?.PixelWidth == 40 && small.Image.PixelHeight == 50, "small art is kept as is, never enlarged");
        Check(AlbumArtLoader.Decode(new MemoryStream(new byte[] { 1, 2, 3, 4, 5 })).Image == null, "corrupt art gives none");

        var loader = new AlbumArtLoader();
        int opens = 0;
        var png = Png(200, 200, Colors.Teal, Colors.HotPink);
        var withArt = Snap("s1", "A") with { OpenThumbnail = Thumbnail(png, () => opens++) };
        var first = loader.LoadAsync(withArt).GetAwaiter().GetResult();
        var again = loader.LoadAsync(withArt).GetAwaiter().GetResult();
        Check(first.Image != null && ReferenceEquals(first.Image, again.Image) && opens == 1, "one decode per song");
        var noThumb = Snap("s1", "B");
        Check(loader.LoadAsync(noThumb).GetAwaiter().GetResult().Image == null && loader.TryGet(noThumb.TrackKey, out _), "a song without art is remembered");
        Check(loader.LoadAsync(noThumb with { OpenThumbnail = Thumbnail(png) }).GetAwaiter().GetResult().Image != null, "art that arrives later is loaded");
        for (int i = 0; i < AlbumArtLoader.CacheSize + 2; i++) loader.LoadAsync(Snap("s1", "Song " + i)).GetAwaiter().GetResult();
        Check(!loader.TryGet(withArt.TrackKey, out _), "the cache keeps only the last few songs");
        Check(loader.LoadAsync(Snap("s1", "C") with { OpenThumbnail = _ => throw new IOException() }).GetAwaiter().GetResult().Image == null, "a failing thumbnail gives no art");
    }

    private static void RunDispatcher(Func<Task> body)
    {
        var dispatcher = Dispatcher.CurrentDispatcher; var previous = SynchronizationContext.Current;
        SynchronizationContext.SetSynchronizationContext(new DispatcherSynchronizationContext(dispatcher));
        var frame = new DispatcherFrame(); Exception? error = null;
        dispatcher.BeginInvoke(async () => { try { await body(); } catch (Exception ex) { error = ex; } finally { frame.Continue = false; } });
        Dispatcher.PushFrame(frame); SynchronizationContext.SetSynchronizationContext(previous);
        if (error != null) throw error;
    }

    // Art decodes in the background: the card picks up its tint, and a song change waits for the new art.
    private static async Task ModuleArt()
    {
        var settings = AgyPet.Config.SettingsService.Instance;
        settings.UpdateMusic(m => { m.Enabled = true; m.UseArtColours = true; m.ShowTransition = true; m.IgnoredApps = new(); });
        var now = TimeSpan.Zero; var fake = new FakeMediaSource();
        var module = new MusicModule(new MusicServices { Clock = () => now, WallClock = () => Wall(now), UseSystemEvents = false,
            CreateSource = _ => Task.FromResult<IMediaSource?>(fake) });
        module.Start();
        var red = Png(120, 120, Color.FromRgb(200, 30, 40), Color.FromRgb(120, 10, 20));
        var blue = Png(120, 120, Color.FromRgb(20, 60, 200), Color.FromRgb(10, 30, 120));
        var a = Snap("s1", "A") with { OpenThumbnail = Thumbnail(red) };
        fake.Sessions = new[] { a }; fake.CurrentSessionId = "s1"; fake.Raise();
        Check(module.Presentation.CardColor == MusicModule.DefaultSurface, "default surface until the art decodes");
        for (int i = 0; i < 100 && module.ArtFor(a.TrackKey).Image == null; i++) await Task.Delay(20);
        var tint = module.Presentation.CardColor;
        Check(module.ArtFor(a.TrackKey).Image != null && tint != MusicModule.DefaultSurface && tint.R > tint.B, $"the card takes the art's tint ({tint})");
        settings.UpdateMusic(m => m.UseArtColours = false);
        Check(module.Presentation.CardColor == MusicModule.DefaultSurface, "album colours can be turned off");
        settings.UpdateMusic(m => m.UseArtColours = true);

        now = S(10);
        var b = Snap("s1", "B", reported: 10) with { OpenThumbnail = Thumbnail(blue) };
        fake.Sessions = new[] { b }; fake.Raise();
        now = S(10.3); module.Evaluate();
        Check(module.State.Form == NowPlayingForm.Playing && module.State.Track.Title == "A", "settled but still waiting for the new art");
        for (int i = 0; i < 100 && module.ArtFor(b.TrackKey).Image == null; i++) await Task.Delay(20);
        Check(module.State.Form == NowPlayingForm.Next && module.Presentation.CardColor == tint, "the split starts once the art is in, in the old song's colour");
        var split = (AgyPet.Controls.MusicCardView)module.CreateContentView(); module.ApplyContent(split);
        Check(split.ShowsSplit && split.TextColumnWidth == AgyPet.Controls.MusicCardView.SplitTextWidth && split.Title == "A"
            && split.NextArt != null && split.NextSurface == module.SurfaceFor(b.TrackKey) && split.Ring.ArcDegrees == 360,
            "split view: old song with a full arc, new art in a circle of the new colour, 107 DIP text");
        now = S(11.7); module.Evaluate();
        var after = module.Presentation.CardColor;
        Check(module.State.Track.Title == "B" && after.B > after.R, $"the swap recolours the card to the new art ({after})");
        var incoming = (AgyPet.Controls.MusicCardView)module.CreateContentView(); module.ApplyContent(incoming);
        var other = (AgyPet.Controls.MusicCardView)module.CreateContentView(); module.ApplyContent(other);
        Check(module.Swaps == 1 && incoming.SlidesStarted == 1 && other.SlidesStarted == 0 && !incoming.ShowsSplit,
            "the swap slides the art in once, on the first view applied");
        now = S(12.7); module.Evaluate(); module.ApplyContent(incoming);
        Check(incoming.SlidesStarted == 1, "later refreshes don't replay the slide");
        settings.MusicEnabled = false;
        Check(module.ArtFor(b.TrackKey).Image == null, "disabling drops cached art");
        module.Stop();
    }

    // Apps often send the new title with the previous song's cover still attached, and the right one a moment later.
    private static async Task LateArt()
    {
        var settings = AgyPet.Config.SettingsService.Instance;
        settings.UpdateMusic(m => { m.Enabled = true; m.UseArtColours = true; m.ShowTransition = true; m.IgnoredApps = new(); });
        var red = Png(120, 120, Color.FromRgb(200, 30, 40), Color.FromRgb(120, 10, 20));
        var blue = Png(120, 120, Color.FromRgb(20, 60, 200), Color.FromRgb(10, 30, 120));
        var green = Png(120, 120, Color.FromRgb(20, 180, 60), Color.FromRgb(10, 90, 30));
        var now = TimeSpan.Zero; var fake = new FakeMediaSource { CurrentSessionId = "s1" };
        var module = new MusicModule(new MusicServices { Clock = () => now, WallClock = () => Wall(now), UseSystemEvents = false,
            CreateSource = _ => Task.FromResult<IMediaSource?>(fake), Delay = _ => Task.Delay(15) });
        module.Start();
        long stamp = 0;
        MediaSessionSnapshot Song(string title, string album, byte[] art) => Snap("s1", title, reported: now.TotalSeconds) is var s
            ? s with { Track = s.Track with { Album = album }, OpenThumbnail = Thumbnail(art), ThumbnailStamp = ++stamp } : null!;
        void Send(MediaSessionSnapshot song) { fake.Sessions = new[] { song }; fake.Raise(); }
        async Task Until(Func<bool> done, string what) { for (int i = 0; i < 200 && !done(); i++) await Task.Delay(10); Check(done(), what); }
        bool Is(MediaSessionSnapshot song, Func<Color, bool> colour) => module.ArtFor(song.TrackKey).Tint is { } tint && colour(tint);
        static bool Red(Color c) => c.R > c.B && c.R > c.G;
        static bool Blue(Color c) => c.B > c.R && c.B > c.G;
        static bool Green(Color c) => c.G > c.R && c.G > c.B;

        var a = Song("A", "First", red); Send(a);
        await Until(() => Is(a, Red), "the first song's own cover");

        // The app announces the new cover: the first picture must not stick.
        now = S(10); var b = Song("B", "Second", red); Send(b);
        await Task.Delay(5); now = S(10.4); module.Evaluate();
        Check(module.State.Form == NowPlayingForm.Playing && module.State.Track.Title == "A", "the change waits while the cover is still the last song's");
        b = Song("B", "Second", blue); Send(b);
        await Until(() => Is(b, Blue), "the cover that arrives after the title replaces the last song's");
        now = S(13); module.Evaluate(); now = S(15); module.Evaluate();
        Check(module.State.Track.Title == "B" && module.Presentation.CardColor is var card && Blue(card), "and the card takes its colour");

        // The app says nothing more, so pod looks again by itself.
        now = S(20); var c = Song("C", "Third", blue);
        fake.OnReread = () => { if (fake.Rereads.Count == 2) Send(Song("C", "Third", green)); else Send(Song("C", "Third", blue)); };
        Send(c);
        await Until(() => Is(c, Green), "without an event, the cover is read again until it changes");
        await Task.Delay(120);
        Check(fake.Rereads.Count == 2, $"and then left alone ({fake.Rereads.Count} reads)");

        // Back to a song already seen, again with the wrong cover first: the good one stays.
        now = S(30); var back = Song("A", "First", green); Send(back);
        await Task.Delay(60);
        Check(Is(a, Red), "returning to a song keeps its own cover");

        // Two singles that really share a cover: shown once it is clear it won't change.
        fake.Rereads.Clear(); now = S(40);
        var d = Song("D", "Fourth", red); fake.OnReread = () => Send(Song("D", "Fourth", red)); Send(d);
        await Until(() => fake.Rereads.Count == 4, "a shared cover is checked four times");
        await Task.Delay(80); now = S(40.5); module.Evaluate();
        Check(module.State.Form == NowPlayingForm.Next && Is(d, Red), "then accepted");

        // Songs from one album share a cover without any of that.
        fake.Rereads.Clear(); fake.OnReread = null; now = S(50); module.Evaluate();
        var e = Song("E", "Fourth", red); Send(e);
        await Until(() => Is(e, Red), "same album, same cover");
        await Task.Delay(60);
        Check(fake.Rereads.Count == 0, "no second look within an album");
        module.Stop();
    }

    private static void VolumeAndMini()
    {
        // 1. What the volume pill says
        var bar = new AgyPet.Controls.MusicVolumePill();
        void Shows(AgyPet.Native.OutputVolume? volume, string? news = null) => bar.Apply(volume, AgyPet.Controls.OutputKind.Speaker, null, news, Colors.Pink, false);
        Shows(new(64, false));
        Check(bar.PercentText == "64%" && !bar.IsMuted && Math.Abs(bar.FillShare - .64) < .001 && bar.NumberWeight == 620, "64%: number, fill and weight");
        Shows(new(64, false), "Galaxy Buds"); Check(bar.Words == "Galaxy Buds", "news in the middle");
        Shows(new(0, true));
        Check(bar.IsMuted && bar.PercentText == "0%" && bar.FillShare == 0, "muted");
        Shows(null);
        Check(bar.Visibility == Visibility.Collapsed, "volume unknown: hidden");

        // 2. Wheel interaction
        int requestedDelta = 0;
        bar.VolumeChangeRequested += d => requestedDelta += d;
        bar.Scroll(120);
        Check(requestedDelta == 0, "unknown volume ignores wheel");
        Shows(new(50, false));
        bar.Scroll(120); Check(requestedDelta == 2, "+120 delta requests +2");
        requestedDelta = 0; bar.Scroll(-360); Check(requestedDelta == -6, "-360 delta requests -6");
        requestedDelta = 0;
        bar.Scroll(40); bar.Scroll(40); Check(requestedDelta == 0, "part of a notch accumulates");
        bar.Scroll(40); Check(requestedDelta == 2, "third +40 triggers +2");
        bar.Scroll(80); bar.Scroll(-40); requestedDelta = 0; bar.Scroll(-80); Check(requestedDelta == -2, "turning round starts over");

        // 3. Module ChangeVolume
        var now = TimeSpan.Zero;
        AgyPet.Config.SettingsService.Instance.MusicEnabled = true;
        AgyPet.Config.SettingsService.Instance.UpdateMusic(m => { m.Enabled = true; m.IgnoredApps = new(); m.LastAppId = null; });
        string? lastSetDevice = null;
        int lastSetPercent = -1;
        bool lastSetUnmute = false;
        var fake = new FakeMediaSource();
        var module = new MusicModule(new MusicServices
        {
            Clock = () => now,
            WallClock = () => Wall(now),
            UseSystemEvents = false,
            CreateSource = _ => Task.FromResult<IMediaSource?>(fake),
            ReadAudio = _ => new AgyPet.Native.AppAudio(new AgyPet.Native.OutputVolume(50, false), "Speakers"),
            SetDeviceVolume = (dev, pct, unmute) =>
            {
                lastSetDevice = dev;
                lastSetPercent = pct;
                lastSetUnmute = unmute;
                return true;
            }
        });
        module.ChangeVolume(2);
        Check(lastSetDevice == null, "nothing called when volume/device unknown");

        typeof(MusicModule).GetField("_volume", System.Reflection.BindingFlags.Instance | System.Reflection.BindingFlags.NonPublic)!
            .SetValue(module, new AgyPet.Native.OutputVolume(99, false));
        typeof(MusicModule).GetField("_deviceId", System.Reflection.BindingFlags.Instance | System.Reflection.BindingFlags.NonPublic)!
            .SetValue(module, "endpoint1");

        module.ChangeVolume(4);
        Check(lastSetPercent == 100 && module.Volume!.Percent == 100, "clamps at 100, optimistic update shows straight away");

        module.ChangeVolume(-150);
        Check(lastSetPercent == 0 && module.Volume!.Percent == 0, "clamps at 0");

        typeof(MusicModule).GetField("_volume", System.Reflection.BindingFlags.Instance | System.Reflection.BindingFlags.NonPublic)!
            .SetValue(module, new AgyPet.Native.OutputVolume(30, true));
        module.ChangeVolume(2);
        Check(lastSetUnmute == true && !module.Volume!.Muted, "scrolling up while muted unmutes");

        typeof(MusicModule).GetField("_volume", System.Reflection.BindingFlags.Instance | System.Reflection.BindingFlags.NonPublic)!
            .SetValue(module, new AgyPet.Native.OutputVolume(30, true));
        module.ChangeVolume(-2);
        Check(lastSetUnmute == false && module.Volume!.Muted, "scrolling down while muted stays muted");

        // 4. LastPaused and Mini states
        var tracker = new NowPlayingTracker();
        Up(tracker, 0, Snap("s1", "Track 1", MediaPlaybackState.Playing));
        Check(tracker.LastPaused == null, "playing session is not LastPaused");
        Up(tracker, 10, Snap("s1", "Track 1", MediaPlaybackState.Paused, reported: 10));
        Check(tracker.LastPaused?.Track.Title == "Track 1", "paused session is LastPaused");
        tracker.Tick(S(50));
        Check(tracker.State.Form == NowPlayingForm.Hidden, "card hidden after grace");
        Check(tracker.LastPaused?.Track.Title == "Track 1", "LastPaused still finds it after paused-hide");

        // 5. Mini states in MusicMini
        var mini = module.Minis[0];
        Check(mini.MiniId == "music.resume", "MiniId is music.resume");
        Check(mini.MiniName == "Music", "MiniName is Music");

        module.Start();
        fake.Sessions = new[] { Snap("s1", "Playing Song", MediaPlaybackState.Playing) };
        fake.CurrentSessionId = "s1";
        fake.Raise();
        module.Evaluate();
        Check(!mini.MiniPresentation.Visible, "mini hidden while playing");

        fake.Sessions = new[] { Snap("s1", "Paused Song", MediaPlaybackState.Paused, reported: 0) };
        fake.Raise();
        module.Evaluate();
        Check(mini.MiniPresentation.Visible && mini.MiniPresentation.Text == "Paused Song", "mini resume shows title");
        Check(mini.MiniPresentation.Icon == AgyPet.Controls.MaterialSymbols.PlayCircle, "mini resume uses PlayCircle");

        AgyPet.Config.SettingsService.Instance.UpdateMusic(m => m.LastAppId = "Spotify.exe");
        fake.Sessions = Array.Empty<MediaSessionSnapshot>();
        fake.Raise();
        module.Evaluate();
        Check(mini.MiniPresentation.Visible && mini.MiniPresentation.Text == "Spotify", "mini open app shows app name");
        Check(mini.MiniPresentation.Icon == AgyPet.Controls.MaterialSymbols.MusicNote, "mini open app uses MusicNote");

        AgyPet.Config.SettingsService.Instance.UpdateMusic(m => m.IgnoredApps = new System.Collections.Generic.List<string> { "Spotify.exe" });
        module.Evaluate();
        Check(!mini.MiniPresentation.Visible, "mini hidden when remembered app is ignored");
        AgyPet.Config.SettingsService.Instance.UpdateMusic(m => { m.LastAppId = null; m.IgnoredApps = new(); });
        module.Evaluate();
        Check(!mini.MiniPresentation.Visible, "mini hidden with no remembered app");

        // 6. LastAppId saved once per change, not per tick
        AgyPet.Config.SettingsService.Instance.Music.LastAppId = null;
        fake.Sessions = new[] { Snap("s1", "Song A", MediaPlaybackState.Playing, app: "AppOne.exe") };
        fake.Raise();
        Check(AgyPet.Config.SettingsService.Instance.Music.LastAppId == "AppOne.exe", "LastAppId set on play");
        string currentLast = AgyPet.Config.SettingsService.Instance.Music.LastAppId!;
        fake.Raise(); module.Evaluate();
        Check(AgyPet.Config.SettingsService.Instance.Music.LastAppId == currentLast, "LastAppId not saved repeatedly on tick");

        // 7. Launch validation
        Check(!AgyPet.Native.AppLauncher.LaunchApp(""), "empty app rejected");
        Check(!AgyPet.Native.AppLauncher.LaunchApp("bad;cmd.exe"), "invalid chars rejected");
        Check(!AgyPet.Native.AppLauncher.LaunchApp("test&calc.exe"), "ampersand rejected");
        Check(!AgyPet.Native.AppLauncher.LaunchApp("test\"quote"), "quote rejected");
        Check(!AgyPet.Native.AppLauncher.LaunchApp(@"C:\Windows\calc.exe"), "path separator rejected");

        // 8. Contrast
        for (int h = 0; h < 360; h += 30)
        {
            var surface = ArtPalette.EnsureContrast(ArtPalette.FromHsl(h, 0.9, 0.1));
            Check(ArtPalette.ContrastWithBlack(surface) >= 7.0, $"dark hue {h} brought to >= 7:1 contrast");
            var midGrey = ArtPalette.EnsureContrast(Color.FromRgb(50, 50, 50));
            Check(ArtPalette.ContrastWithBlack(midGrey) >= 7.0, "mid grey brought to >= 7:1 contrast");
        }
        module.Stop();
    }

    // The whole module against real sessions (temporary config): prints what the card would show.
    // dotnet run --project Tests -- --music-probe [seconds] --module
    private static void ProbeModule(int seconds)
    {
        var dispatcher = Dispatcher.CurrentDispatcher;
        SynchronizationContext.SetSynchronizationContext(new DispatcherSynchronizationContext(dispatcher));
        AgyPet.Config.SettingsService.Instance.MusicEnabled = true;
        var module = new MusicModule(new MusicServices { UseSystemEvents = false });
        string last = "";
        module.PresentationChanged += (_, _) =>
        {
            var p = module.Presentation; var s = module.State;
            string line = $"{p.Visibility} key={p.ContentKey} | {s.Form} \"{s.Track.Title}\"" +
                (s.NextTrack != null ? $" -> \"{s.NextTrack.Title}\"" : "") +
                $" {(s.Progress is { } progress ? $"{progress:P0} ({AgyPet.Controls.MusicCardView.Format(s.Position)}/{AgyPet.Controls.MusicCardView.Format(s.Duration)})" : "no arc")}" +
                $" sessions={s.SessionCount} app={(s.AppId.Length > 0 ? module.AppTitle(s.AppId) : "-")} device={module.Device ?? "none"} volume={(module.Volume is { } v ? $"{v.Percent}{(v.Muted ? " muted" : "")}" : "none")} art={(module.ArtFor(s.TrackKey).Image is { } image ? $"{image.PixelWidth}px" : "none")} colour={p.CardColor} status={module.Status}";
            if (line == last) return;
            last = line;
            Console.WriteLine($"[{DateTime.Now.ToString("HH:mm:ss.f", System.Globalization.CultureInfo.InvariantCulture)}] {line}");
        };
        var frame = new DispatcherFrame();
        dispatcher.BeginInvoke(async () =>
        {
            module.Start();
            Console.WriteLine($"Running the Music module for {seconds} s (expanded after 1 s, to read the app's volume).");
            await Task.Delay(1000);
            var shown = module.State;
            var window = MediaAppMatch.BestWindow(shown.AppId, shown.Track.Title, AgyPet.Native.AppWindows.List());
            Console.WriteLine($"App {shown.AppId} -> window: {(window == null ? "none" : $"{window.ProcessName} \"{window.Title}\"")}");
            module.SetHovered(true);
            await Task.Delay(TimeSpan.FromSeconds(seconds));
            module.Stop();
            frame.Continue = false;
        });
        Dispatcher.PushFrame(frame);
    }

    // Manual check against real apps: lists every session and each change for a while.
    // dotnet run --project Tests -- --music-probe [seconds]
    public static void Probe(string[] args)
    {
        int seconds = args.SkipWhile(a => a != "--music-probe").Skip(1).Select(a => int.TryParse(a, out int s) ? s : 0).FirstOrDefault();
        if (seconds <= 0) seconds = 30;
        if (args.Contains("--module")) { ProbeModule(seconds); return; }
        var dispatcher = Dispatcher.CurrentDispatcher;
        SynchronizationContext.SetSynchronizationContext(new DispatcherSynchronizationContext(dispatcher));
        var frame = new DispatcherFrame();
        dispatcher.BeginInvoke(async () =>
        {
            var source = await GsmtcMediaSource.CreateAsync(dispatcher);
            if (source == null) { Console.WriteLine("Media sessions are unavailable on this system."); frame.Continue = false; return; }
            Console.WriteLine($"Watching media sessions for {seconds} s. Play, pause and skip in any app.");
            string last = "";
            async void Dump()
            {
                var lines = new List<string> { $"[{DateTime.Now.ToString("HH:mm:ss", System.Globalization.CultureInfo.InvariantCulture)}] current={source.CurrentSessionId ?? "none"} sessions={source.Sessions.Count}" };
                foreach (var s in source.Sessions)
                {
                    long art = -1;
                    if (s.OpenThumbnail != null)
                    {
                        using var stream = await s.OpenThumbnail(CancellationToken.None);
                        art = stream?.Length ?? 0;
                    }
                    var t = s.Timeline;
                    lines.Add($"  {s.SessionId} {s.AppId} {s.State} {s.Kind} rate={s.PlaybackRate}");
                    lines.Add($"    \"{s.Track.Title}\" / \"{s.Track.Artist}\" / \"{s.Track.Album}\" art={(art < 0 ? "none" : art + " B")}");
                    lines.Add($"    {t.Position:m\\:ss} of {(t.HasDuration ? t.Duration.ToString(@"m\:ss") : "unknown")} updated {(t.LastUpdated == DateTimeOffset.MinValue ? "never" : t.LastUpdated.ToLocalTime().ToString("HH:mm:ss", System.Globalization.CultureInfo.InvariantCulture))}" +
                        $" controls play/pause={s.Controls.PlayPause} next={s.Controls.Next} prev={s.Controls.Previous} seek={s.Controls.Seek}");
                }
                string text = string.Join(Environment.NewLine, lines.Skip(1));
                if (text == last) return;
                last = text;
                Console.WriteLine(string.Join(Environment.NewLine, lines));
            }
            int changes = 0;
            source.Changed += (_, _) => { changes++; Dump(); };
            Dump();

            // Independent check that bypasses the source's events: read Windows directly every 3 s.
            var manager = await Windows.Media.Control.GlobalSystemMediaTransportControlsSessionManager.RequestAsync();
            var currentSession = manager.GetCurrentSession();
            Console.WriteLine($"identity: wrappers reused={manager.GetSessions().FirstOrDefault() is { } w && ReferenceEquals(w, manager.GetSessions().FirstOrDefault())}" +
                $", windows current={currentSession?.SourceAppUserModelId ?? "none"}, source current={source.CurrentSessionId ?? "none"}");
            string polled = "";
            var end = DateTime.UtcNow.AddSeconds(seconds);
            while (DateTime.UtcNow < end)
            {
                await Task.Delay(TimeSpan.FromSeconds(3));
                var parts = new List<string> { "current=" + (manager.GetCurrentSession()?.SourceAppUserModelId ?? "none") };
                foreach (var session in manager.GetSessions())
                {
                    try
                    {
                        var properties = await session.TryGetMediaPropertiesAsync();
                        parts.Add($"{session.SourceAppUserModelId} {session.GetPlaybackInfo().PlaybackStatus} \"{properties.Title}\" at {session.GetTimelineProperties().Position:m\\:ss}");
                    }
                    catch (Exception ex) { parts.Add($"{session.SourceAppUserModelId} read failed: {ex.GetType().Name}"); }
                }
                string now = string.Join(" | ", parts);
                if (now == polled) continue;
                polled = now;
                Console.WriteLine($"[{DateTime.Now.ToString("HH:mm:ss", System.Globalization.CultureInfo.InvariantCulture)}] poll: {now} (source events so far: {changes})");
            }
            source.Dispose();
            frame.Continue = false;
        });
        Dispatcher.PushFrame(frame);
    }
}

sealed class FakeMediaSource : IMediaSource
{
    public IReadOnlyList<MediaSessionSnapshot> Sessions { get; set; } = Array.Empty<MediaSessionSnapshot>();
    public string? CurrentSessionId { get; set; }
    public event EventHandler? Changed;
    public List<string> Commands { get; } = new();
    public bool Disposed { get; private set; }
    public void Raise() => Changed?.Invoke(this, EventArgs.Empty);
    public List<string> Rereads { get; } = new();
    public Action? OnReread { get; set; }
    public void Reread(string id) { Rereads.Add(id); OnReread?.Invoke(); }
    public Task<bool> TogglePlayPauseAsync(string id) { Commands.Add("toggle " + id); return Task.FromResult(true); }
    public Task<bool> NextAsync(string id) { Commands.Add("next " + id); return Task.FromResult(true); }
    public Task<bool> PreviousAsync(string id) { Commands.Add("previous " + id); return Task.FromResult(true); }
    public Task<bool> SeekAsync(string id, TimeSpan position) { Commands.Add($"seek {id} {position.TotalSeconds:0}"); return Task.FromResult(true); }
    public void Dispose() => Disposed = true;
}
