using System;
using System.Linq;
using System.Net;
using System.Net.Http;
using System.Threading;
using System.Windows.Threading;
using AgyPet.Modules;
using AgyPet.Modules.Music;
using AgyPet.Modules.Scrobbler;
using AgyPet.Modules.Scrobbler.LastFm;
using AgyPet.Security;
using MediaTimeline = AgyPet.Modules.Music.MediaTimeline;

static class ScrobblerTests
{
    private static void Check(bool value, string message) { if (!value) throw new Exception("Scrobbler: " + message); }
    public static void Run()
    {
        Metadata(); Thresholds(); Basic(); Bursts(); LateDetails(); Sessions(); Pauses(); Repeats(); Filters(); Sleep(); Stops(); NextDue(); Noise();
        Credentials(); Signing(); Client(); Auth(); Module(); ModuleLifecycle(); Drawer();
        Console.WriteLine("Scrobbler: metadata cleanup, thresholds, settling, late details, session re-creation, pauses and seeks, repeats, filters, sleep, stops, deadlines, noise, " +
            "Last.fm credentials, signing, scrobble replies and errors, sign-in, module (connect, flash, hover, retries, account problems, disable, ignore list) and drawer tests passed.");
    }

    private static readonly DateTimeOffset W0 = new(2026, 10, 21, 12, 0, 0, TimeSpan.Zero);
    private static TimeSpan S(double seconds) => TimeSpan.FromSeconds(seconds);

    // A snapshot whose timeline was reported at `reported` seconds (default: now, from Up).
    private static MediaSessionSnapshot Snap(string id, string title, string artist = "Artist", string album = "Album",
        MediaPlaybackState state = MediaPlaybackState.Playing, double position = 0, double duration = 200, double? reported = null,
        string app = "Spotify.exe", MediaKind kind = MediaKind.Music) =>
        new(id, app, MediaTrack.Create(title, artist, album), state, kind, 1.0,
            duration > 0 ? new MediaTimeline(TimeSpan.Zero, S(duration), S(position), W0 + S(reported ?? 0)) : MediaTimeline.Unknown,
            MediaControls.None);

    // Snapshots without an explicit report time are reported "now".
    private static IReadOnlyList<ScrobbleRequest> Up(ScrobbleTracker tracker, double now, params MediaSessionSnapshot[] sessions)
    {
        var stamped = sessions.Select(s => s.Timeline.LastUpdated == W0 && s.Timeline.HasDuration ? s with { Timeline = s.Timeline with { LastUpdated = W0 + S(now) } } : s).ToList();
        tracker.Update(stamped, S(now), W0 + S(now));
        return tracker.TakeDue();
    }

    private static IReadOnlyList<ScrobbleRequest> Tick(ScrobbleTracker tracker, double now)
    {
        tracker.Tick(S(now));
        return tracker.TakeDue();
    }

    // Ticks once a second from `from` to `to`, collecting everything handed out.
    private static List<ScrobbleRequest> Run(ScrobbleTracker tracker, double from, double to)
    {
        var all = new List<ScrobbleRequest>();
        for (double t = from; t <= to + 1e-9; t += 1) all.AddRange(Tick(tracker, t));
        return all;
    }

    private static ScrobbleSong? Clean(string app, string title, string artist, string album = "") =>
        ScrobbleMetadata.Clean(app, MediaTrack.Create(title, artist, album));

    private static void Metadata()
    {
        var song = Clean("Spotify.exe", "Song - Live (Official Video)", "Band", "");
        Check(song is { Artist: "Band", Title: "Song - Live (Official Video)" }, "apps other than browsers are sent as reported");
        song = Clean("Chrome", "Shake It Off", "Taylor Swift - Topic");
        Check(song is { Artist: "Taylor Swift", Title: "Shake It Off" }, "YouTube Music auto-channels drop ' - Topic'");
        song = Clean("Chrome", "Taylor Swift - Shake It Off (Official Video)", "TaylorSwiftVEVO");
        Check(song is { Artist: "Taylor Swift", Title: "Shake It Off" }, "a YouTube 'Artist - Song' title is split and its video tag stripped");
        song = Clean("MSEdge", "Daft Punk – Around the World [Official Music Video] (HD)", "Daft Punk");
        Check(song is { Artist: "Daft Punk", Title: "Around the World" }, "en dash separator and stacked tags");
        song = Clean("Brave", "Song - Remastered 2011", "Band", "Album");
        Check(song is { Artist: "Band", Title: "Song - Remastered 2011" }, "titles with an album (YouTube Music) keep their ' - '");
        Check(Clean("Chrome", "Lofi beats to study to", "SomeArtistVEVO") == null, "a browser video with no album and no 'Artist - Song' title is skipped");
        // Seen in the S0 probe: a YouTube video in an app with a hashed AUMID.
        Check(Clean("F0DC299D809B9700", "Vachindamma Video Song | Geetha Govindam Songs | Vijay Devarakonda, Rashmika Mandanna", "Aditya Music") == null,
            "hashed AUMIDs get the browser rules");
        song = Clean("308046B0AF4A39CB", "Artist - Song (Lyrics)", "Channel");
        Check(song is { Artist: "Artist", Title: "Song" }, "a hashed-AUMID video with an 'Artist - Song' title is split");
        Check(Clean("308046B0AF4A39CB", "Song", "Band", "Album") is { Artist: "Band" }, "a hashed-AUMID app with an album is sent as reported");
        Check(Clean("Chrome", "(Official Video)", "Channel", "Album") is { Title: "(Official Video)" }, "a title that is only a tag is kept");
        Check(Clean("Spotify.exe", "", "Artist") == null && Clean("Spotify.exe", "Title", "") == null, "no title or artist: not scrobbled");
        Check(Clean("Spotify.exe", new string('a', 300), "Artist") == null, "a title cut at the 200-character cap is not scrobbled");
        Check(ScrobbleIdentity.Of("  The  Band ", "SONG") == ScrobbleIdentity.Of("the band", "song"), "identity ignores case and spacing");
    }

    private static void Thresholds()
    {
        Check(ScrobbleTracker.Threshold(S(200)) == S(100), "half of a 3:20 song");
        Check(ScrobbleTracker.Threshold(S(600)) == TimeSpan.FromMinutes(4), "4 minutes for a 10-minute song");
        Check(ScrobbleTracker.Threshold(S(30)) == null && ScrobbleTracker.Threshold(S(25)) == null, "30 s or shorter: never");
        Check(ScrobbleTracker.Threshold(null) == TimeSpan.FromMinutes(4), "unknown length: 4 minutes");
    }

    private static void Basic()
    {
        var tracker = new ScrobbleTracker();
        Check(Up(tracker, 0, Snap("s1", "A")).Count == 0, "nothing at the start");
        Check(tracker.NextDue(S(0)) == ScrobbleTracker.SettleTime, "the first deadline is the settle");
        Check(Tick(tracker, 1.5).Count == 0 && tracker.Plays(S(1.5)).Single().Title == "A", "committed after 1.5 s");
        Check(tracker.NextDue(S(1.5)) == S(100), "the next deadline is the threshold");
        Check(Tick(tracker, 99.9).Count == 0, "not before half the song");
        var due = Tick(tracker, 100);
        Check(due.Count == 1 && due[0] is { Title: "A", Artist: "Artist", Album: "Album" } && due[0].StartedUtc == W0 && due[0].Duration == S(200), "scrobbled at half the song with the start time");
        Check(Run(tracker, 101, 400).Count == 0, "a play is scrobbled once");

        // Pod started mid-song: the start time comes from the position; listening counts from now.
        tracker = new ScrobbleTracker();
        Up(tracker, 0, Snap("s1", "A", position: 120));
        due = Run(tracker, 1, 100);
        Check(due.Count == 1 && due[0].StartedUtc == W0 - S(120), "a song first seen mid-way is dated from its position");
    }

    private static void Bursts()
    {
        var tracker = new ScrobbleTracker();
        Up(tracker, 0, Snap("s1", "A", "Artist A", "Album A"));
        Run(tracker, 1, 50);
        // The song change arrives in pieces: new title with the old artist, then the artist, then the album.
        Up(tracker, 50, Snap("s1", "B", "Artist A", "Album A", position: 50, reported: 0));
        Up(tracker, 50.04, Snap("s1", "B", "Artist B", ""));
        Up(tracker, 50.3, Snap("s1", "B", "Artist B", "Album B"));
        Check(tracker.Plays(S(51)).Single().Title == "A", "the old play stays while the new song settles");
        var due = Run(tracker, 51, 160);
        Check(due.Count == 1 && due[0] is { Title: "B", Artist: "Artist B", Album: "Album B" }, "one scrobble with the settled artist and the latest album");
        Check(due[0].StartedUtc == W0 + S(50), "dated from the first changed event, not the settle");
        Check(Math.Abs((tracker.Plays(S(160)).Single().Listened - S(110)).TotalSeconds) < 0.01, "the settle wait counts towards the new song");

        // Repeated identical events change nothing.
        tracker = new ScrobbleTracker();
        for (double t = 0; t < 100; t += 0.5) Check(Up(tracker, t, Snap("s1", "A", position: t, reported: t)).Count == 0, "no scrobble from repeated events before the threshold");
        Check(Up(tracker, 100, Snap("s1", "A", position: 100, reported: 100)).Count == 1, "repeated events still scrobble once");
        for (double t = 100.5; t < 200; t += 0.5) Check(Up(tracker, t, Snap("s1", "A", position: t, reported: t)).Count == 0, "and never again");

        // A brief empty glitch back to the same song isn't a new play, and its time counts.
        tracker = new ScrobbleTracker();
        Up(tracker, 0, Snap("s1", "A"));
        Run(tracker, 1, 40);
        Up(tracker, 40, Snap("s1", "", ""));
        Up(tracker, 40.5, Snap("s1", "A", position: 40.5, reported: 40.5));
        due = Run(tracker, 41, 100);
        Check(due.Count == 1 && due[0].StartedUtc == W0, "a glitch keeps the play and its listening time");
    }

    private static void LateDetails()
    {
        var tracker = new ScrobbleTracker();
        Up(tracker, 0, Snap("s1", "A", album: "", duration: 0));
        Tick(tracker, 1.5);
        Check(tracker.Plays(S(1.5)).Single().Due == TimeSpan.FromMinutes(4), "unknown length: 4 minutes");
        Up(tracker, 20, Snap("s1", "a", album: "Late Album", position: 20, duration: 200, reported: 20));
        Check(tracker.Plays(S(20)).Single().Due == S(100), "a duration arriving mid-play switches to half the song");
        var due = Run(tracker, 21, 100);
        Check(due.Count == 1 && due[0] is { Album: "Late Album", Title: "a" } && due[0].Duration == S(200), "the latest album, title spelling and duration are sent");

        // A timeline that resets and loses its duration (R4) keeps the duration known earlier.
        tracker = new ScrobbleTracker();
        Up(tracker, 0, Snap("s1", "A"));
        Run(tracker, 1, 60);
        Up(tracker, 60, Snap("s1", "A", position: 0, duration: 0));
        due = Run(tracker, 61, 300);
        Check(due.Count == 1 && due[0].Duration == S(200) && due[0].StartedUtc == W0, "a lost timeline is neither a repeat nor a new length");
    }

    private static void Sessions()
    {
        // The app's session disappears and comes back under a new id (R3): same play.
        var tracker = new ScrobbleTracker();
        Up(tracker, 0, Snap("s1", "A"));
        Run(tracker, 1, 50);
        Up(tracker, 50);
        Check(tracker.NextDue(S(50)) == S(60), "an orphan expires after the grace");
        Up(tracker, 53, Snap("s2", "A", position: 50, reported: 50));
        var due = Run(tracker, 54, 103);
        Check(due.Count == 1 && due[0].StartedUtc == W0, "a re-created session adopts the play (the gap doesn't count)");
        Check(Math.Abs((tracker.Plays(S(103)).Single().Listened - S(100)).TotalSeconds) < 0.01, "time while the session was gone doesn't count");

        // A scrobbled play that comes back isn't scrobbled again.
        Up(tracker, 110);
        Up(tracker, 112, Snap("s3", "A", position: 110, reported: 110));
        Check(Run(tracker, 113, 400).Count == 0, "an adopted scrobbled play stays scrobbled");

        // Gone for longer than the grace: a new play from scratch.
        tracker = new ScrobbleTracker();
        Up(tracker, 0, Snap("s1", "A"));
        Run(tracker, 1, 50);
        Up(tracker, 50);
        Run(tracker, 51, 61);
        Up(tracker, 62, Snap("s2", "A", position: 50, reported: 50));
        due = Run(tracker, 63, 170);
        // Position 50 reported at 50 is 62 s in by 62, so the new play is dated W0.
        Check(due.Count == 1 && due[0].StartedUtc == W0, "after the grace the song starts again, dated from its position");
        Check(tracker.Plays(S(170)).Single().Listened < S(110), "and counts from when it came back");

        // Two sessions from the same browser don't steal each other's plays.
        tracker = new ScrobbleTracker();
        Up(tracker, 0, Snap("t1", "A", app: "Chrome", album: "X"), Snap("t2", "B", app: "Chrome", album: "X"));
        due = Run(tracker, 1, 100);
        Check(due.Count == 2 && due.Select(d => d.Title).OrderBy(t => t).SequenceEqual(new[] { "A", "B" }), "two tabs scrobble independently");
    }

    private static void Pauses()
    {
        var tracker = new ScrobbleTracker();
        Up(tracker, 0, Snap("s1", "A"));
        Run(tracker, 1, 50);
        Up(tracker, 50, Snap("s1", "A", state: MediaPlaybackState.Paused, position: 50, reported: 50));
        Check(tracker.NextDue(S(50)) == null, "no deadline while paused");
        Check(Run(tracker, 51, 150).Count == 0, "paused time doesn't count");
        Up(tracker, 150, Snap("s1", "A", position: 50, reported: 150));
        Check(Run(tracker, 151, 199).Count == 0 && Tick(tracker, 200).Count == 1, "the clock resumes where it stopped");

        // Seeking forward doesn't add listening time.
        tracker = new ScrobbleTracker();
        Up(tracker, 0, Snap("s1", "A"));
        Run(tracker, 1, 10);
        Up(tracker, 10, Snap("s1", "A", position: 190, reported: 10));
        Check(Run(tracker, 11, 99).Count == 0 && Tick(tracker, 100).Count == 1, "a seek to the end doesn't scrobble early");

        // Changing counts as paused.
        tracker = new ScrobbleTracker();
        Up(tracker, 0, Snap("s1", "A"));
        Run(tracker, 1, 50);
        Up(tracker, 50, Snap("s1", "A", state: MediaPlaybackState.Changing, position: 50, reported: 50));
        Run(tracker, 51, 70);
        Up(tracker, 70, Snap("s1", "A", position: 50, reported: 70));
        Check(Run(tracker, 71, 119).Count == 0 && Tick(tracker, 120).Count == 1, "Changing stops the clock");
    }

    private static void Repeats()
    {
        // Repeat one: the position falls back to the start after the song was scrobbled.
        var tracker = new ScrobbleTracker();
        Up(tracker, 0, Snap("s1", "A"));
        Check(Run(tracker, 1, 199).Count == 1, "the first play scrobbles");
        Up(tracker, 200, Snap("s1", "A", position: 0, reported: 200));
        var due = Run(tracker, 201, 300);
        Check(due.Count == 1 && due[0].StartedUtc == W0 + S(200), "the repeat is a second scrobble dated from its restart");

        // A backward seek early in the song stays in the same play.
        tracker = new ScrobbleTracker();
        Up(tracker, 0, Snap("s1", "A"));
        Run(tracker, 1, 20);
        Up(tracker, 20, Snap("s1", "A", position: 2, reported: 20));
        due = Run(tracker, 21, 300);
        Check(due.Count == 1 && due[0].StartedUtc == W0, "a seek back before 30 s listened is the same play");

        // A seek back to the middle is never a repeat.
        tracker = new ScrobbleTracker();
        Up(tracker, 0, Snap("s1", "A"));
        int sent = Run(tracker, 1, 120).Count;
        Up(tracker, 120, Snap("s1", "A", position: 50, reported: 120));
        Check(sent + Run(tracker, 121, 400).Count == 1, "a seek to the middle is the same play");

        // Restarting a song after 60 s (not yet scrobbled) starts a new play; the first is dropped.
        tracker = new ScrobbleTracker();
        Up(tracker, 0, Snap("s1", "A"));
        Run(tracker, 1, 60);
        Up(tracker, 60, Snap("s1", "A", position: 1, reported: 60));
        due = Run(tracker, 61, 170);
        Check(due.Count == 1 && due[0].StartedUtc == W0 + S(59), "a restart after 30 s listened is a new play");
    }

    private static void Filters()
    {
        var tracker = new ScrobbleTracker();
        tracker.SetIgnored(new[] { "chrome" });
        Up(tracker, 0, Snap("s1", "A", app: "Chrome"), Snap("s2", "B", kind: MediaKind.Image), Snap("s3", "C", artist: ""));
        Check(Run(tracker, 1, 400).Count == 0 && tracker.NextDue(S(400)) == null, "ignored apps, images and songs without an artist never scrobble");

        tracker = new ScrobbleTracker();
        Up(tracker, 0, Snap("s1", "A", kind: MediaKind.Video), Snap("s2", "B", duration: 25));
        var due = Run(tracker, 1, 400);
        Check(due.Count == 1 && due[0].Title == "A", "video scrobbles; a 25 s song never does");

        // Ignoring an app mid-play drops its play without sending.
        tracker = new ScrobbleTracker();
        Up(tracker, 0, Snap("s1", "A"));
        Run(tracker, 1, 50);
        tracker.SetIgnored(new[] { "Spotify.exe" });
        Up(tracker, 50, Snap("s1", "A", position: 50, reported: 50));
        Check(Run(tracker, 51, 400).Count == 0, "an app ignored mid-play doesn't scrobble");
    }

    private static void Sleep()
    {
        var tracker = new ScrobbleTracker();
        Up(tracker, 0, Snap("s1", "A"));
        Run(tracker, 1, 50);
        tracker.Suspend(S(50));
        // On resume the module rebuilds its source: the session comes back under a new id.
        Up(tracker, 1050);
        Up(tracker, 1050.2, Snap("s9", "A", position: 50, reported: 1050));
        var due = Run(tracker, 1051, 1099);
        Check(due.Count == 0 && Tick(tracker, 1100.3).Count == 1, "time asleep doesn't count");
    }

    private static void Stops()
    {
        var tracker = new ScrobbleTracker();
        Up(tracker, 0, Snap("s1", "A"));
        Run(tracker, 1, 40);
        Up(tracker, 40, Snap("s1", "A", state: MediaPlaybackState.Stopped, position: 40, reported: 40));
        Check(tracker.NextDue(S(40)) == S(50), "a stopped play ends after the grace");
        Run(tracker, 41, 51);
        Check(tracker.Plays(S(51)).Count == 0, "the stopped play ended");
        Up(tracker, 60, Snap("s1", "A", position: 0, reported: 60));
        var due = Run(tracker, 61, 162);
        Check(due.Count == 1 && due[0].StartedUtc == W0 + S(60), "playing again later is a new play");

        // A short stop between songs doesn't end the play.
        tracker = new ScrobbleTracker();
        Up(tracker, 0, Snap("s1", "A"));
        Run(tracker, 1, 40);
        Up(tracker, 40, Snap("s1", "A", state: MediaPlaybackState.Stopped, position: 40, reported: 40));
        Up(tracker, 43, Snap("s1", "A", position: 40, reported: 43));
        due = Run(tracker, 44, 103);
        Check(due.Count == 1 && due[0].StartedUtc == W0, "a brief stop keeps the play");
    }

    private static void NextDue()
    {
        var tracker = new ScrobbleTracker();
        Check(tracker.NextDue(S(0)) == null, "nothing to wait for");
        Up(tracker, 0, Snap("s1", "", ""));
        Check(tracker.NextDue(S(0)) == null, "an empty song never settles, so no deadline");
        Up(tracker, 5, Snap("s1", "A"));
        Check(tracker.NextDue(S(5)) == S(6.5), "settle deadline");
        Tick(tracker, 6.5);
        Check(tracker.NextDue(S(6.5)) == S(105), "threshold deadline, counted from when the song appeared (not the empty stretch)");
        Check(Run(tracker, 7, 105).Count == 1, "scrobbled at the deadline");
        Check(tracker.NextDue(S(105)) == null, "nothing after the scrobble");

        // A short empty burst before the song is backdated.
        tracker = new ScrobbleTracker();
        Up(tracker, 0, Snap("s1", "", ""));
        Up(tracker, 0.5, Snap("s1", "A"));
        Tick(tracker, 2);
        Check(tracker.NextDue(S(2)) == S(100), "a short burst counts from its first event");
    }

    // Duplicate events, half-updated events and session re-creation shuffled through ten songs:
    // each song is scrobbled exactly once.
    private static void Noise()
    {
        for (int seed = 1; seed <= 50; seed++)
        {
            var random = new Random(seed);
            var tracker = new ScrobbleTracker();
            var sent = new List<ScrobbleRequest>();
            double now = 0;
            int sessionId = 1;
            string previous = "";
            for (int song = 0; song < 10; song++)
            {
                string title = "Song " + song;
                double start = now;
                double length = 120;
                // The change arrives in pieces, mixed with the previous song's details.
                if (previous.Length > 0) sent.AddRange(Up(tracker, now, Snap("s" + sessionId, title, "Old artist", position: length, duration: length, reported: now)));
                now += random.NextDouble() * 0.2;
                sent.AddRange(Up(tracker, now, Snap("s" + sessionId, title, "Artist", "", duration: length, reported: now)));
                while (now < start + length)
                {
                    now += 0.2 + random.NextDouble() * 3;
                    if (now >= start + length) break;
                    double position = now - start;
                    int roll = random.Next(10);
                    if (roll == 0)
                    {
                        // The session is re-created.
                        sent.AddRange(Up(tracker, now));
                        now += random.NextDouble() * 5;
                        sessionId++;
                        position = now - start;
                    }
                    else if (roll == 1) sent.AddRange(Up(tracker, now, Snap("s" + sessionId, "", "", duration: length, position: position, reported: now)));
                    sent.AddRange(Up(tracker, now, Snap("s" + sessionId, title, "Artist", "Album", position: position, duration: length, reported: now)));
                    sent.AddRange(Tick(tracker, now));
                }
                previous = title;
            }
            sent.AddRange(Run(tracker, now, now + 30));
            var titles = sent.Select(s => s.Title).ToList();
            Check(titles.Distinct().Count() == titles.Count, $"seed {seed}: no song scrobbled twice ({string.Join(", ", titles)})");
            Check(titles.Count >= 8, $"seed {seed}: most songs scrobbled despite the noise ({titles.Count} of 10)");
        }
    }

    private const string Key = "0123456789abcdef0123456789abcdef";
    private const string Secret = "fedcba9876543210fedcba9876543210";
    private static readonly LastFmApp App = new() { ApiKey = Key, Secret = Secret };
    private static readonly LastFmSession Session = new() { Key = "sess", Username = "listener" };

    private static void Credentials()
    {
        Check(LastFmCredentials.Validate("", Secret) == "Enter the API key.", "empty key");
        Check(LastFmCredentials.Validate(Key[..31], Secret)!.Contains("32 characters"), "short key");
        Check(LastFmCredentials.Validate(Key, "z" + Secret[1..])!.StartsWith("The shared secret should be"), "non-hex secret");
        Check(LastFmCredentials.Validate(Key, " ") == "Enter the shared secret.", "empty secret");
        Check(LastFmCredentials.Validate(Key, Key.ToUpperInvariant())!.Contains("the same"), "key pasted twice");
        Check(LastFmCredentials.Validate("  " + Key + "\r\n", "\t" + Secret) == null, "pasted whitespace is trimmed");

        var store = new MemorySecretStore();
        Check(LastFmCredentials.LoadApp(store) == null && LastFmCredentials.LoadSession(store) == null, "nothing stored");
        LastFmCredentials.SaveApp(store, new LastFmApp { ApiKey = " " + Key, Secret = Secret + " " });
        LastFmCredentials.SaveSession(store, Session);
        Check(LastFmCredentials.LoadApp(store) is { ApiKey: Key, Secret: Secret }, "key and secret round-trip, trimmed");
        Check(LastFmCredentials.LoadSession(store) is { Key: "sess", Username: "listener" }, "session round-trips");
        Check(!App.ToString().Contains(Key) && !App.ToString().Contains(Secret) && !Session.ToString().Contains("sess"), "credentials redact themselves");
        store.Write(LastFmCredentials.AppTarget, "{not json");
        Check(LastFmCredentials.LoadApp(store) == null, "a corrupt entry reads as missing");
        LastFmCredentials.DeleteAll(store);
        Check(store.Count == 0, "disconnect-and-forget removes both entries");
    }

    private static void Signing()
    {
        // Expected values computed independently (Python hashlib) from the documented rule.
        var parameters = new Dictionary<string, string> { ["api_key"] = Key, ["method"] = "auth.getSession", ["token"] = "tok", ["format"] = "json" };
        Check(LastFmClient.Sign(parameters, "s3cret") == "a3aa04d337a69c8b6f5fc67710c6a0f9", "signature excludes format and sorts by name");
        Check(LastFmClient.Sign(parameters.Reverse(), "s3cret") == "a3aa04d337a69c8b6f5fc67710c6a0f9", "signature doesn't depend on order");
    }

    private static ScrobbleRequest Hoppipolla(string album = "Takk...", double? duration = 268) =>
        new(1, "Spotify.exe", "Sigur Rós", "Hoppípolla", album, duration is { } d ? S(d) : null, DateTimeOffset.FromUnixTimeSeconds(1792584000));

    private const string AcceptedJson = """{"scrobbles":{"@attr":{"accepted":1,"ignored":0},"scrobble":{"track":{"#text":"Hoppípolla"},"ignoredMessage":{"code":"0","#text":""}}}}""";

    private static ScrobbleOutcome Scrobble(FakeLastFm fake, ScrobbleRequest? request = null) =>
        new LastFmClient(new HttpClient(fake)).ScrobbleAsync(App, Session, request ?? Hoppipolla(), CancellationToken.None).GetAwaiter().GetResult();

    private static void Client()
    {
        var fake = new FakeLastFm { Reply = _ => (HttpStatusCode.OK, AcceptedJson) };
        Check(Scrobble(fake).Result == ScrobbleResult.Accepted, "accepted");
        var body = fake.Calls.Single();
        Check(body["method"] == "track.scrobble" && body["api_key"] == Key && body["sk"] == "sess" && body["format"] == "json", "method, key, session and format");
        Check(body["artist[0]"] == "Sigur Rós" && body["track[0]"] == "Hoppípolla" && body["album[0]"] == "Takk..." && body["timestamp[0]"] == "1792584000" && body["duration[0]"] == "268",
            "indexed song fields, UTF-8 intact");
        Check(body["api_sig"] == LastFmClient.Sign(body.Where(p => p.Key != "api_sig"), Secret), "the body is signed with the secret");
        Check(!body.Values.Contains(Secret), "the secret is never sent");

        fake = new FakeLastFm { Reply = _ => (HttpStatusCode.OK, AcceptedJson) };
        Scrobble(fake, Hoppipolla(album: "", duration: null));
        Check(!fake.Calls.Single().ContainsKey("album[0]") && !fake.Calls.Single().ContainsKey("duration[0]"), "no album or duration fields when unknown");

        fake = new FakeLastFm { Reply = _ => (HttpStatusCode.OK, """{"scrobbles":{"@attr":{"accepted":"0","ignored":"1"},"scrobble":{"ignoredMessage":{"code":"5","#text":"Daily scrobble limit exceeded"}}}}""") };
        Check(Scrobble(fake) is { Result: ScrobbleResult.Ignored, IgnoredReason: "the daily scrobble limit was reached" }, "ignored, with numbers sent as strings");
        fake = new FakeLastFm { Reply = _ => (HttpStatusCode.OK, """{"scrobbles":{"@attr":{"accepted":0,"ignored":1},"scrobble":[{"ignoredMessage":{"code":"1"}}]}}""") };
        Check(Scrobble(fake) is { Result: ScrobbleResult.Ignored, IgnoredReason: "Last.fm ignores this artist" }, "ignored, array form");

        foreach (var (code, expected) in new[] { (9, ScrobbleResult.ReconnectNeeded), (4, ScrobbleResult.ReconnectNeeded), (10, ScrobbleResult.BadKey), (13, ScrobbleResult.BadKey),
            (26, ScrobbleResult.BadKey), (11, ScrobbleResult.Transient), (16, ScrobbleResult.Transient), (29, ScrobbleResult.Transient), (6, ScrobbleResult.BadRequest) })
        {
            fake = new FakeLastFm { Reply = _ => (HttpStatusCode.Forbidden, $$"""{"error":{{code}},"message":"raw text"}""") };
            Check(Scrobble(fake).Result == expected, $"error {code} → {expected}");
        }
        fake = new FakeLastFm { Reply = _ => (HttpStatusCode.ServiceUnavailable, "<html>down</html>") };
        Check(Scrobble(fake).Result == ScrobbleResult.Transient, "a non-JSON reply is transient");
        fake = new FakeLastFm { Throw = new HttpRequestException("no network") };
        Check(Scrobble(fake).Result == ScrobbleResult.Transient, "no network is transient");
        fake = new FakeLastFm { Throw = new TaskCanceledException("timeout") };
        Check(Scrobble(fake).Result == ScrobbleResult.Transient, "a timeout is transient");
        fake = new FakeLastFm { Reply = _ => (HttpStatusCode.OK, """{"scrobbles":{"@attr":{"accepted":0,"ignored":0}}}""") };
        Check(Scrobble(fake).Result == ScrobbleResult.Transient, "neither accepted nor ignored is retried");

        bool threw = false;
        try
        {
            new LastFmClient(new HttpClient(new FakeLastFm { Reply = _ => (HttpStatusCode.OK, AcceptedJson) }))
                .ScrobbleAsync(App, Session, Hoppipolla(), new CancellationToken(true)).GetAwaiter().GetResult();
        }
        catch (OperationCanceledException) { threw = true; }
        Check(threw, "the caller's own cancellation throws");
    }

    private static LastFmAuthResult SignIn(FakeLastFm fake, out Uri? opened, out int polls, Action<CancellationTokenSource>? onOpen = null)
    {
        Uri? url = null;
        int count = 0;
        var cancel = new CancellationTokenSource();
        var auth = new LastFmAuth(new LastFmClient(new HttpClient(fake)), (_, token) => { token.ThrowIfCancellationRequested(); count++; return Task.CompletedTask; });
        var result = auth.SignInAsync(App, uri => { url = uri; onOpen?.Invoke(cancel); }, cancel.Token).GetAwaiter().GetResult();
        opened = url; polls = count;
        return result;
    }

    private static Func<Dictionary<string, string>, (HttpStatusCode, string)> SessionReplies(params string[] sessionReplies)
    {
        int index = 0;
        return form => form["method"] == "auth.getToken"
            ? (HttpStatusCode.OK, """{"token":"tok123"}""")
            : (HttpStatusCode.OK, sessionReplies[Math.Min(index++, sessionReplies.Length - 1)]);
    }

    private const string NotYet = """{"error":14,"message":"Unauthorized Token - This token has not been authorized"}""";
    private const string Approved = """{"session":{"name":"listener","key":"sk1","subscriber":0}}""";

    private static void Auth()
    {
        var fake = new FakeLastFm { Reply = SessionReplies(NotYet, NotYet, Approved) };
        var result = SignIn(fake, out var opened, out int polls);
        Check(result.Success && result.Session is { Key: "sk1", Username: "listener" }, "approved on the third poll");
        Check(opened?.ToString() == $"https://www.last.fm/api/auth/?api_key={Key}&token=tok123", "the approval page gets the API key and the token only");
        Check(polls == 3 && fake.Calls.Count(c => c["method"] == "auth.getSession" && c["token"] == "tok123") == 3, "polls getSession with the token");
        Check(fake.Calls.All(c => c.ContainsKey("api_sig") && !c.Values.Contains(Secret)), "every auth call is signed; the secret is never sent");

        fake = new FakeLastFm { Reply = _ => (HttpStatusCode.Forbidden, """{"error":13,"message":"Invalid method signature supplied"}""") };
        result = SignIn(fake, out opened, out _);
        Check(result.Error == LastFmAuthError.BadSecret && opened == null, "a wrong secret fails before the browser opens");
        fake = new FakeLastFm { Reply = _ => (HttpStatusCode.Forbidden, """{"error":10,"message":"Invalid API key"}""") };
        Check(SignIn(fake, out _, out _).Error == LastFmAuthError.BadKey, "a bad key");
        fake = new FakeLastFm { Throw = new HttpRequestException("offline") };
        Check(SignIn(fake, out _, out _).Error == LastFmAuthError.Network, "offline");

        fake = new FakeLastFm { Reply = SessionReplies(NotYet, """{"error":15,"message":"This token has expired"}""") };
        Check(SignIn(fake, out _, out _).Error == LastFmAuthError.Expired, "an expired token");
        fake = new FakeLastFm { Reply = SessionReplies(NotYet, """{"error":11,"message":"Service Offline"}""", Approved) };
        Check(SignIn(fake, out _, out _).Success, "a blip while waiting keeps waiting");
        fake = new FakeLastFm { Reply = SessionReplies(NotYet) };
        result = SignIn(fake, out _, out polls);
        Check(result.Error == LastFmAuthError.TimedOut && polls == 100, "gives up after 5 minutes of 3 s polls");
        fake = new FakeLastFm { Reply = SessionReplies(NotYet) };
        Check(SignIn(fake, out _, out _, cancel => cancel.Cancel()).Error == LastFmAuthError.Cancelled, "cancel while waiting");
        Check(LastFmAuth.Describe(LastFmAuthError.BadSecret).Contains("shared secret"), "user-facing messages");
    }

    // --- Module ---

    internal sealed class FakeSource : IMediaSource
    {
        private IReadOnlyList<MediaSessionSnapshot> _sessions = Array.Empty<MediaSessionSnapshot>();
        public IReadOnlyList<MediaSessionSnapshot> Sessions => _sessions;
        public string? CurrentSessionId => null;
        public bool Disposed { get; private set; }
        public event EventHandler? Changed;
        public void Set(params MediaSessionSnapshot[] sessions) { _sessions = sessions; Changed?.Invoke(this, EventArgs.Empty); }
        public Task<bool> TogglePlayPauseAsync(string sessionId) => Task.FromResult(false);
        public Task<bool> NextAsync(string sessionId) => Task.FromResult(false);
        public Task<bool> PreviousAsync(string sessionId) => Task.FromResult(false);
        public Task<bool> SeekAsync(string sessionId, TimeSpan position) => Task.FromResult(false);
        public void Dispose() => Disposed = true;
    }

    // Pumps the dispatcher until the condition holds (sends finish on the UI thread).
    private static void WaitFor(Func<bool> condition, string message)
    {
        var until = DateTime.UtcNow.AddSeconds(5);
        while (!condition())
        {
            if (DateTime.UtcNow > until) throw new Exception("Scrobbler: timed out waiting: " + message);
            var frame = new DispatcherFrame();
            Dispatcher.CurrentDispatcher.BeginInvoke(DispatcherPriority.Background, new Action(() => frame.Continue = false));
            Dispatcher.PushFrame(frame);
            Thread.Sleep(1);
        }
    }

    // One module on a fake clock, fake media source, fake Last.fm and in-memory secrets.
    internal sealed class Rig : IDisposable
    {
        public double Now;
        public readonly FakeSource Source = new();
        public readonly FakeLastFm LastFm = new() { Reply = _ => (HttpStatusCode.OK, AcceptedJson) };
        public readonly MemorySecretStore Secrets = new();
        public readonly ScrobblerModule Module;
        public int SourcesCreated;
        public Uri? Opened;
        private readonly SynchronizationContext? _previous = SynchronizationContext.Current;

        public Rig(bool connected)
        {
            SynchronizationContext.SetSynchronizationContext(new DispatcherSynchronizationContext(Dispatcher.CurrentDispatcher));
            if (connected) { LastFmCredentials.SaveApp(Secrets, App); LastFmCredentials.SaveSession(Secrets, Session); }
            Module = new ScrobblerModule(new ScrobblerServices
            {
                Clock = () => S(Now), WallClock = () => W0 + S(Now),
                CreateSource = _ => { SourcesCreated++; return Task.FromResult<IMediaSource?>(Source); },
                Http = new HttpClient(LastFm), Secrets = Secrets, OpenBrowser = uri => Opened = uri,
                Delay = (_, _) => Task.CompletedTask, UseSystemEvents = false,
            });
            AgyPet.Config.SettingsService.Instance.UpdateScrobbler(s => { s.Enabled = true; s.IgnoredApps.Clear(); });
            Module.Start();
            WaitFor(() => !connected || Module.State == ScrobblerState.Listening, "the module starts listening");
        }

        public void At(double now) { Now = now; Module.Evaluate(); }
        public int Sent(string title) => LastFm.Calls.Count(c => c["method"] == "track.scrobble" && c["track[0]"] == title);

        public ScrobbleNow? Mark(string title) => Module.NowFor("Spotify.exe", Snap("s1", title).Track);

        // Plays a 200 s song from `start`; it is due at start + 100.
        public void Play(string title, double start)
        {
            Now = start;
            Source.Set(Snap("s1", title, position: 0, reported: start));
            At(start + 1.5);
            At(start + 100);
        }

        public void Dispose()
        {
            Module.Stop();
            AgyPet.Config.SettingsService.Instance.UpdateScrobbler(s => { s.Enabled = false; s.IgnoredApps.Clear(); });
            SynchronizationContext.SetSynchronizationContext(_previous);
        }
    }

    private static void Module()
    {
        // Not connected: no media source at all.
        using (var rig = new Rig(connected: false))
        {
            Check(rig.Module.State == ScrobblerState.NotConnected && rig.SourcesCreated == 0, "not connected: no media source");
            Check(rig.Module.Summary == "Connect Last.fm" && rig.Mark("A") == null, "nothing on the artwork, an offer in the drawer");

            // Connect: the browser opens, both entries are stored, the module starts listening.
            rig.LastFm.Reply = SessionReplies(NotYet, Approved);
            var connect = rig.Module.ConnectAsync(App, CancellationToken.None);
            WaitFor(() => connect.IsCompleted, "connect");
            Check(connect.Result.Success && rig.Opened != null && rig.Module.IsConnected && rig.Module.Username == "listener", "connected");
            Check(LastFmCredentials.LoadApp(rig.Secrets) != null && LastFmCredentials.LoadSession(rig.Secrets) is { Key: "sk1" }, "key, secret and session stored");
            WaitFor(() => rig.Module.State == ScrobblerState.Listening, "listening after connect");
            Check(rig.SourcesCreated == 1 && rig.Module.Status == "Waiting for music", "one source, waiting");

            // A bad secret stores nothing.
            rig.Module.Disconnect(forgetKey: true);
            Check(rig.Secrets.Count == 0 && rig.Module.State == ScrobblerState.NotConnected && rig.Source.Disposed, "disconnect forgets everything and drops the source");
            rig.LastFm.Reply = _ => (HttpStatusCode.Forbidden, """{"error":13,"message":"Invalid method signature supplied"}""");
            connect = rig.Module.ConnectAsync(App, CancellationToken.None);
            WaitFor(() => connect.IsCompleted, "failed connect");
            Check(connect.Result.Error == LastFmAuthError.BadSecret && rig.Secrets.Count == 0, "a rejected secret isn't stored");
        }

        using (var rig = new Rig(connected: true))
        {
            // The mark counts the time listened, then the song is sent.
            var sent = new List<string>(); rig.Module.Scrobbled += (app, song) => sent.Add(app + " " + song.Title);
            rig.Now = 0; rig.Source.Set(Snap("s1", "A", position: 0, reported: 0)); rig.At(1.5); rig.At(25);
            Check(rig.Mark("A") is { Stage: ScrobbleStage.Counting, Part: > .2 and < .3 } counting && Math.Abs(counting.Left.TotalSeconds - 75) < 2, $"counting: {rig.Mark("A")}");
            Check(rig.Mark("Another") == null && rig.Module.Summary == "Last.fm is on", "only for that song");
            rig.At(100);
            WaitFor(() => rig.Mark("A") is { Stage: ScrobbleStage.Sent }, "the mark turns into a tick");
            Check(rig.Sent("A") == 1 && sent is ["Spotify.exe A"], "sent once");
            Check(rig.Module.Status.StartsWith("Last scrobble: A") && rig.Module.Summary == "Last sent: A", "status names the last scrobble");
            Check(rig.Module.SeenApps.Contains("Spotify.exe"), "seen apps listed for Settings");
            rig.At(103.9); Check(rig.Mark("A") is { Settled: false }, "the word stays for four seconds");
            rig.At(104.1); Check(rig.Mark("A") is { Settled: true }, "then only the tick");
            rig.Play("B", 200);
            WaitFor(() => sent.Count == 2, "a second song");
            Check(rig.Mark("B") is { Stage: ScrobbleStage.Sent, Settled: false } && rig.Mark("A") == null, "starts over");

            // The Music card: a Sweep when it's closed and shows that song, and nothing twice.
            {
                AgyPet.Config.SettingsService.Instance.UpdateMusic(m => { m.Enabled = true; m.IgnoredApps = new(); });
                var media = new FakeMediaSource { CurrentSessionId = "s1" };
                var music = new MusicModule(new MusicServices { UseSystemEvents = false, Clock = () => TimeSpan.FromSeconds(rig.Now), CreateSource = _ => Task.FromResult<IMediaSource?>(media),
                    ResolveAudioApp = (_, _) => null, ReadAudio = _ => AgyPet.Native.AppAudio.None, ListOutputs = () => [], SwitchOutput = _ => false, Scrobbler = () => rig.Module });
                music.Start();
                void Shows(string title, double at) { media.Sessions = new[] { Snap("s1", title, position: 0, reported: at) }; media.Raise(); }
                Shows("M1", 1000); rig.Play("M1", 1000); WaitFor(() => sent.Count == 3, "M1"); Check(music.Sweeps == 1, "the card with that song lights up");
                Shows("Something else", 1200); rig.Play("M2", 1200); WaitFor(() => sent.Count == 4, "M2"); Check(music.Sweeps == 1, "another song on the card: nothing");
                Shows("M3", 1400); music.SetHovered(true); rig.Play("M3", 1400); WaitFor(() => sent.Count == 5, "M3"); Check(music.Sweeps == 1, "the open card has the mark");
                music.SetHovered(false); AgyPet.Config.SettingsService.Instance.UpdateScrobbler(x => x.ShowFlash = false);
                Shows("M4", 1600); rig.Play("M4", 1600); WaitFor(() => sent.Count == 6, "M4"); Check(music.Sweeps == 1, "switched off in Settings");
                AgyPet.Config.SettingsService.Instance.UpdateScrobbler(x => x.ShowFlash = true);
                music.Stop(); AgyPet.Config.SettingsService.Instance.MusicEnabled = false; sent.RemoveRange(2, 4);
            }

            // Ignored: status and mark say so.
            rig.LastFm.Reply = _ => (HttpStatusCode.OK, """{"scrobbles":{"@attr":{"accepted":0,"ignored":1},"scrobble":{"ignoredMessage":{"code":"2"}}}}""");
            rig.Play("C", 2000);
            WaitFor(() => rig.Sent("C") == 1, "ignored scrobble sent");
            WaitFor(() => rig.Module.Status.Contains("ignored"), "ignored status");
            Check(rig.Mark("C") is { Stage: ScrobbleStage.Skipped } && sent.Count == 2 && rig.Module.Status == "Last.fm ignored C: Last.fm ignores this track", "skipped");

            // Offline: retried after 1 and 5 minutes, then lost.
            rig.LastFm.Reply = _ => (HttpStatusCode.ServiceUnavailable, "<html>down</html>");
            rig.Play("D", 2200);
            WaitFor(() => rig.Sent("D") == 1, "first try");
            rig.At(2359);
            Check(rig.Sent("D") == 1 && rig.Mark("D") is { Stage: ScrobbleStage.Offline }, "no retry before a minute");
            rig.At(2360);
            WaitFor(() => rig.Sent("D") == 2, "retry after a minute");
            rig.At(2660);
            WaitFor(() => rig.Sent("D") == 3, "retry after five more minutes");
            WaitFor(() => rig.Module.LostPlays == 1, "then lost");
            Check(rig.Module.Status == "Couldn't reach Last.fm · 1 play lost this session", "lost status");
            rig.At(5000);
            Check(rig.Sent("D") == 3, "no fourth try");

            // A retry that succeeds counts like any other.
            rig.LastFm.Reply = _ => (HttpStatusCode.ServiceUnavailable, "<html>down</html>");
            rig.Play("E", 6000);
            WaitFor(() => rig.Sent("E") == 1, "E first try");
            rig.LastFm.Reply = _ => (HttpStatusCode.OK, AcceptedJson);
            rig.At(6160);
            WaitFor(() => sent.Count == 3, "a successful retry says so");
            Check(rig.Module.Status.StartsWith("Last scrobble: E"), "a success replaces the lost-play status");

            // Invalid session: stop and ask to reconnect.
            rig.LastFm.Reply = _ => (HttpStatusCode.Forbidden, """{"error":9,"message":"Invalid session key"}""");
            rig.Play("F", 7000);
            WaitFor(() => rig.Module.State == ScrobblerState.ReconnectNeeded, "reconnect needed");
            Check(rig.Module.Status == "Reconnect needed" && rig.Source.Disposed && rig.Mark("F") is { Stage: ScrobbleStage.SignIn } && rig.Module.Summary == "Sign in to Last.fm again", "sending stops, and the mark asks to sign in");
        }

        using (var rig = new Rig(connected: true))
        {
            rig.LastFm.Reply = _ => (HttpStatusCode.Forbidden, """{"error":26,"message":"Suspended API key"}""");
            rig.Play("A", 0);
            WaitFor(() => rig.Module.State == ScrobblerState.CheckKey, "check key");
            Check(rig.Module.Status == "Check your API key", "bad key status");
        }
    }

    private static void ModuleLifecycle()
    {
        // Disabled mid-song: nothing is sent for it.
        using (var rig = new Rig(connected: true))
        {
            rig.Now = 0;
            rig.Source.Set(Snap("s1", "A", reported: 0));
            rig.At(50);
            AgyPet.Config.SettingsService.Instance.ScrobblerEnabled = false;
            Check(rig.Module.State == ScrobblerState.Disabled && rig.Source.Disposed && !rig.Module.IsTimerRunning, "disabled: source dropped, no timer");
            rig.At(500);
            Check(rig.Sent("A") == 0, "nothing sent after disabling");
        }

        // An ignored app never scrobbles; un-ignoring it applies to new plays.
        using (var rig = new Rig(connected: true))
        {
            AgyPet.Config.SettingsService.Instance.UpdateScrobbler(s => s.IgnoredApps.Add("spotify.exe"));
            rig.Play("A", 0);
            rig.At(400);
            Check(rig.Sent("A") == 0 && rig.Mark("A") == null, "ignored app: nothing sent");
            AgyPet.Config.SettingsService.Instance.UpdateScrobbler(s => s.IgnoredApps.Clear());
            rig.Play("B", 500);
            WaitFor(() => rig.Sent("B") == 1, "an app taken off the list scrobbles again");
        }

        // Stored credentials: listening from the start.
        using (var rig = new Rig(connected: true))
            Check(rig.Module.IsConnected && rig.SourcesCreated == 1, "stored credentials connect at start");
    }

    private static void Drawer()
    {
        var previous = AgyPet.Config.SettingsService.Instance.ScrobblerEnabled;
        AgyPet.Config.SettingsService.Instance.ScrobblerEnabled = true;
        try
        {
            var controller = new AgyPet.State.PodLauncherController();
            controller.Refresh(AgyPet.Modules.ModuleRegistry.Modules);
            Check(!controller.EnabledModules.Any(m => m.Id == ScrobblerModule.ModuleId), "even switched on, scrobbling has no circle in the drawer: it's part of Music");
            Check(AgyPet.Modules.ModuleRegistry.Get(ScrobblerModule.ModuleId) is ScrobblerModule, "registered");
            var mods = AgyPet.Modules.ModuleRegistry.Modules.Select(m => m.Id).ToList();
            Check(mods.IndexOf(ScrobblerModule.ModuleId) > mods.IndexOf(AgyPet.Modules.Music.MusicModule.ModuleId), "registered after Music");
        }
        finally { AgyPet.Config.SettingsService.Instance.ScrobblerEnabled = previous; }
    }

    internal sealed class FakeLastFm : HttpMessageHandler
    {
        public List<Dictionary<string, string>> Calls { get; } = new();
        public Func<Dictionary<string, string>, (HttpStatusCode, string)> Reply { get; set; } = _ => (HttpStatusCode.OK, "{}");
        public Exception? Throw { get; set; }

        protected override async Task<HttpResponseMessage> SendAsync(HttpRequestMessage request, CancellationToken cancel)
        {
            cancel.ThrowIfCancellationRequested();
            string body = await request.Content!.ReadAsStringAsync(cancel);
            var form = body.Split('&').Select(p => p.Split('=')).ToDictionary(
                p => Uri.UnescapeDataString(p[0].Replace('+', ' ')), p => Uri.UnescapeDataString(p[1].Replace('+', ' ')));
            Calls.Add(form);
            if (Throw != null) throw Throw;
            var (status, json) = Reply(form);
            return new HttpResponseMessage(status) { Content = new StringContent(json, System.Text.Encoding.UTF8, "application/json") };
        }
    }

    // With --send: asks for the API key and secret on the console (first run), opens the browser to approve Pod,
    // and keeps both in Credential Manager for the next run.
    private static (LastFmApp, LastFmSession)? Connect()
    {
        var store = CredentialManagerStore.Instance;
        var app = LastFmCredentials.LoadApp(store);
        if (app == null)
        {
            Console.WriteLine("No Last.fm API account stored. Create one at https://www.last.fm/api/account/create (leave the callback URL empty).");
            Console.Write("API key: ");
            string? key = Console.ReadLine();
            Console.Write("Shared secret: ");
            string? secret = Console.ReadLine();
            if (LastFmCredentials.Validate(key, secret) is { } problem) { Console.WriteLine(problem); return null; }
            app = new LastFmApp { ApiKey = key!.Trim(), Secret = secret!.Trim() };
            LastFmCredentials.SaveApp(store, app);
        }
        var session = LastFmCredentials.LoadSession(store);
        if (session == null)
        {
            Console.WriteLine("Approve Pod in the browser window that opens (waiting up to 5 minutes)...");
            var result = new LastFmAuth(new LastFmClient()).SignInAsync(app,
                uri => System.Diagnostics.Process.Start(new System.Diagnostics.ProcessStartInfo(uri.ToString()) { UseShellExecute = true }),
                CancellationToken.None).GetAwaiter().GetResult();
            if (!result.Success) { Console.WriteLine(LastFmAuth.Describe(result.Error)); return null; }
            session = result.Session!;
            LastFmCredentials.SaveSession(store, session);
        }
        Console.WriteLine($"Connected as @{session.Username}. Songs that pass the threshold are scrobbled for real.");
        return (app, session);
    }

    // Manual check against real apps: runs the real media sessions through the tracker and prints each decision.
    // dotnet run --project Tests -- --scrobble-probe [seconds]           dry run: nothing is sent
    //                                --scrobble-probe [seconds] --send    scrobbles to your Last.fm account
    //                                --scrobble-probe --forget            deletes the stored key, secret and session
    public static void Probe(string[] args)
    {
        if (args.Contains("--forget"))
        {
            LastFmCredentials.DeleteAll(CredentialManagerStore.Instance);
            Console.WriteLine("Removed the stored Last.fm key, secret and session. To revoke Pod completely, use last.fm → Settings → Applications.");
            return;
        }
        int seconds = args.SkipWhile(a => a != "--scrobble-probe").Skip(1).Select(a => int.TryParse(a, out int s) ? s : 0).FirstOrDefault();
        if (seconds <= 0) seconds = 300;
        (LastFmApp App, LastFmSession Session)? account = null;
        if (args.Contains("--send") && (account = Connect()) == null) return;
        var client = new LastFmClient();
        var dispatcher = Dispatcher.CurrentDispatcher;
        SynchronizationContext.SetSynchronizationContext(new DispatcherSynchronizationContext(dispatcher));
        var clock = System.Diagnostics.Stopwatch.StartNew();
        string Stamp() => DateTime.Now.ToString("HH:mm:ss.f", System.Globalization.CultureInfo.InvariantCulture);
        var tracker = new ScrobbleTracker { Trace = line => Console.WriteLine($"[{Stamp()}] {line}") };
        var frame = new DispatcherFrame();
        var timer = new DispatcherTimer();
        dispatcher.BeginInvoke(async () =>
        {
            var source = await GsmtcMediaSource.CreateAsync(dispatcher);
            if (source == null) { Console.WriteLine("Media sessions are unavailable on this system."); frame.Continue = false; return; }
            Console.WriteLine(account == null
                ? $"Dry run for {seconds} s: nothing is sent to Last.fm. Play, pause, skip and repeat in any app."
                : $"Scrobbling for {seconds} s. Play, pause, skip and repeat in any app.");
            string lastRaw = "";
            async void Send(ScrobbleRequest request)
            {
                var outcome = await client.ScrobbleAsync(account!.Value.App, account.Value.Session, request, CancellationToken.None);
                Console.WriteLine($"[{Stamp()}] Last.fm: {outcome.Result}{(outcome.IgnoredReason is { } reason ? $" ({reason})" : "")} for \"{request.Title}\"");
            }
            void Report()
            {
                foreach (var request in tracker.TakeDue())
                {
                    Console.WriteLine($"[{Stamp()}] {(account == null ? "WOULD SCROBBLE" : "SCROBBLE")} artist=\"{request.Artist}\" track=\"{request.Title}\" album=\"{request.Album}\"" +
                        $" duration={(request.Duration is { } d ? ((int)d.TotalSeconds).ToString() : "-")} timestamp={request.Timestamp} ({request.StartedUtc.ToLocalTime():HH:mm:ss}) app={request.AppId}");
                    if (account != null) Send(request);
                }
                var next = tracker.NextDue(clock.Elapsed);
                timer.Stop();
                if (next is { } at)
                {
                    var wait = at - clock.Elapsed;
                    timer.Interval = wait < TimeSpan.FromMilliseconds(50) ? TimeSpan.FromMilliseconds(50) : wait;
                    timer.Start();
                }
            }
            timer.Tick += (_, _) => { timer.Stop(); tracker.Tick(clock.Elapsed); Report(); };
            void Changed()
            {
                // The raw fields as Windows reports them, so app-specific formats (Apple Music's artist field) are visible.
                string raw = string.Join(" | ", source.Sessions.Select(s => $"{s.SessionId} {s.AppId} {s.State} {s.Kind} \"{s.Track.Title}\" / \"{s.Track.Artist}\" / \"{s.Track.Album}\" " +
                    $"{s.Timeline.Position:m\\:ss} of {(s.Timeline.HasDuration ? s.Timeline.Duration.ToString(@"m\:ss") : "unknown")}"));
                if (raw != lastRaw) { lastRaw = raw; Console.WriteLine($"[{Stamp()}] raw: {(raw.Length == 0 ? "no sessions" : raw)}"); }
                tracker.Update(source.Sessions, clock.Elapsed, DateTimeOffset.Now);
                Report();
            }
            source.Changed += (_, _) => Changed();
            Changed();
            var end = DateTime.UtcNow.AddSeconds(seconds);
            while (DateTime.UtcNow < end)
            {
                await System.Threading.Tasks.Task.Delay(TimeSpan.FromSeconds(30));
                foreach (var play in tracker.Plays(clock.Elapsed))
                    Console.WriteLine($"[{Stamp()}]   {play.SessionId} \"{play.Artist} – {play.Title}\" listened {play.Listened:m\\:ss} of {(play.Due is { } due ? due.ToString(@"m\:ss") : "never")}" +
                        $"{(play.Scrobbled ? " (scrobbled)" : "")}{(play.Settling ? " (next song settling)" : "")}");
            }
            timer.Stop();
            source.Dispose();
            frame.Continue = false;
        });
        Dispatcher.PushFrame(frame);
    }
}
