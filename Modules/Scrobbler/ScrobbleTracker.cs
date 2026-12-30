using AgyPet.Modules.Music;

namespace AgyPet.Modules.Scrobbler;

// Pure state machine that decides what to scrobble (plan §3.1–3.3): settling of half-updated events, plays that
// survive their session being re-created, Last.fm's threshold, repeats. Monotonic time drives everything; wall
// time is only used for the start timestamp. A play is handed out at most once.
public sealed class ScrobbleTracker
{
    public static readonly TimeSpan SettleTime = TimeSpan.FromSeconds(1.5);
    public static readonly TimeSpan OrphanGrace = TimeSpan.FromSeconds(10);
    public static readonly TimeSpan StopGrace = TimeSpan.FromSeconds(10);
    public static readonly TimeSpan MinDuration = TimeSpan.FromSeconds(30);
    public static readonly TimeSpan MaxThreshold = TimeSpan.FromMinutes(4);
    private static readonly TimeSpan RepeatBelow = TimeSpan.FromSeconds(5);
    private static readonly TimeSpan RepeatDrop = TimeSpan.FromSeconds(10);
    private static readonly TimeSpan RepeatListened = TimeSpan.FromSeconds(30);

    private sealed class Play
    {
        public required long Id { get; init; }
        public required string AppId { get; init; }
        public required ScrobbleSong Song { get; set; }
        public required DateTimeOffset StartedUtc { get; init; }
        public TimeSpan Listened { get; set; }
        public TimeSpan? Duration { get; set; }
        public bool Scrobbled { get; set; }
        // Position as last reported, aged by monotonic time while running; only used to spot a repeat.
        public TimeSpan Position { get; set; }
        public TimeSpan? PositionAt { get; set; }
        public bool PositionRunning { get; set; }
        public DateTimeOffset PositionReported { get; set; } = DateTimeOffset.MinValue;
    }

    private sealed class Session
    {
        public required string Id { get; init; }
        public required string AppId { get; init; }
        public Play? Play { get; set; }
        // A different song than Play is settling. Identity "" means no usable song yet (it never commits).
        public TimeSpan? PendingSince { get; set; }
        public DateTimeOffset PendingSinceWall { get; set; }
        public string Pending { get; set; } = "";
        public ScrobbleSong? PendingSong { get; set; }
        public TimeSpan? PendingDuration { get; set; }
        public TimeSpan PendingChanged { get; set; }
        public TimeSpan PendingListened { get; set; }
        // The settling song's last reported position (null: none), for repeat detection once it commits.
        public TimeSpan? PendingPosition { get; set; }
        public TimeSpan PendingPositionAt { get; set; }
        public DateTimeOffset PendingReported { get; set; } = DateTimeOffset.MinValue;
        public bool PendingPlaying { get; set; }
        public TimeSpan? RunningSince { get; set; }
        public TimeSpan? StoppedSince { get; set; }
    }

    private sealed record Orphan(Play Play, TimeSpan Since);

    private readonly Dictionary<string, Session> _sessions = new();
    private readonly List<Orphan> _orphans = new();
    private readonly List<ScrobbleRequest> _due = new();
    private HashSet<string> _ignored = new(StringComparer.OrdinalIgnoreCase);
    private long _nextPlayId;

    // Called with one line per decision (commit, adopt, end, due); the probe prints them.
    public Action<string>? Trace { get; set; }

    public void SetIgnored(IEnumerable<string> appIds) => _ignored = new(appIds, StringComparer.OrdinalIgnoreCase);

    public void Update(IReadOnlyList<MediaSessionSnapshot> snapshots, TimeSpan now, DateTimeOffset wallNow)
    {
        var live = snapshots.Where(s => s.Kind != MediaKind.Image && !_ignored.Contains(s.AppId)).ToList();
        foreach (var gone in _sessions.Values.Where(s => !live.Any(l => l.SessionId == s.Id)).ToList())
        {
            Accrue(gone, now);
            if (gone.Play != null) { _orphans.Add(new(gone.Play, now)); Log($"orphan #{gone.Play.Id} (session {gone.Id} gone)"); }
            _sessions.Remove(gone.Id);
        }
        foreach (var snapshot in live)
        {
            bool firstSeen = !_sessions.TryGetValue(snapshot.SessionId, out var session);
            if (session == null)
            {
                session = new Session { Id = snapshot.SessionId, AppId = snapshot.AppId };
                _sessions[session.Id] = session;
            }
            Accrue(session, now);
            Apply(session, snapshot, firstSeen, now, wallNow);
        }
        Advance(now);
    }

    public void Tick(TimeSpan now) => Advance(now);

    // Before sleep: time asleep must not count. The module rebuilds its source on resume, and the new sessions
    // adopt these plays through the orphan grace.
    public void Suspend(TimeSpan now)
    {
        foreach (var session in _sessions.Values) { Accrue(session, now); session.RunningSince = null; }
    }

    public IReadOnlyList<ScrobbleRequest> TakeDue()
    {
        if (_due.Count == 0) return Array.Empty<ScrobbleRequest>();
        var due = _due.ToList();
        _due.Clear();
        return due;
    }

    // The earliest moment something can change without a new event, or null when nothing is counting or settling.
    public TimeSpan? NextDue(TimeSpan now)
    {
        TimeSpan? next = null;
        void Consider(TimeSpan at) { if (next == null || at < next) next = at; }
        foreach (var session in _sessions.Values)
        {
            if (session.PendingSince != null)
            {
                if (session.Pending.Length > 0) Consider(session.PendingChanged + SettleTime);
            }
            else if (session.Play is { Scrobbled: false } play && session.RunningSince != null && Threshold(play.Duration) is { } due)
            {
                Consider(now + Max(due - Listened(session, play, now), TimeSpan.Zero));
            }
            if (session.StoppedSince is { } stopped && (session.Play != null || session.PendingSince != null)) Consider(stopped + StopGrace);
        }
        foreach (var orphan in _orphans) Consider(orphan.Since + OrphanGrace);
        return next;
    }

    public IReadOnlyList<ScrobblePlayStatus> Plays(TimeSpan now) => _sessions.Values
        .Where(s => s.Play != null)
        .Select(s => new ScrobblePlayStatus(s.Play!.Id, s.Id, s.AppId, s.Play.Song.Artist, s.Play.Song.Title, Listened(s, s.Play, now),
            Threshold(s.Play.Duration), s.Play.Scrobbled, s.PendingSince != null))
        .ToList();

    public void Clear()
    {
        _sessions.Clear();
        _orphans.Clear();
        _due.Clear();
    }

    // Last.fm: longer than 30 s, and half its length or 4 minutes, whichever comes first. With no known
    // duration, 4 minutes. Null: never.
    public static TimeSpan? Threshold(TimeSpan? duration) => duration switch
    {
        null => MaxThreshold,
        { } d when d <= MinDuration => null,
        { } d => d / 2 < MaxThreshold ? d / 2 : MaxThreshold
    };

    private void Apply(Session session, MediaSessionSnapshot snapshot, bool firstSeen, TimeSpan now, DateTimeOffset wallNow)
    {
        var song = ScrobbleMetadata.Clean(snapshot.AppId, snapshot.Track);
        string identity = song?.Identity ?? "";
        var timeline = snapshot.Timeline;
        TimeSpan? duration = timeline.HasDuration ? timeline.Duration : null;
        bool playing = snapshot.State == MediaPlaybackState.Playing;

        if (session.Play is { } play && identity == play.Song.Identity)
        {
            if (session.PendingSince != null)
            {
                // A glitch (empty fields, a half-updated song) that went back to the same song: the time counts.
                play.Listened += session.PendingListened;
                ClearPending(session);
            }
            play.Song = song!;
            if (duration != null) play.Duration = duration;
            if (CheckRepeat(play, timeline, playing, now, wallNow) is { } restart)
            {
                Log($"repeat #{play.Id} \"{play.Song.Title}\"{(play.Scrobbled ? "" : " (not scrobbled)")}");
                session.Play = Start(snapshot.AppId, play.Song, wallNow - restart, duration ?? play.Duration);
                Observe(session.Play, timeline, playing, now, wallNow);
            }
        }
        else if (session.Play == null && session.PendingSince == null && identity.Length > 0 && TakeOrphan(snapshot.AppId, identity) is { } orphan)
        {
            orphan.Song = song!;
            if (duration != null) orphan.Duration = duration;
            session.Play = orphan;
            Observe(orphan, timeline, playing, now, wallNow);
            Log($"adopt #{orphan.Id} into {session.Id}");
        }
        else
        {
            if (session.PendingSince == null)
            {
                session.PendingSince = now;
                // A song already under way when first seen (Pod started mid-song) is dated from its position.
                var position = Reported(timeline, playing, wallNow);
                session.PendingSinceWall = firstSeen && position is { } p && duration is { } d && p < d ? wallNow - p : wallNow;
                session.PendingListened = TimeSpan.Zero;
                session.Pending = "\u0000"; // forces the change below
            }
            if (identity != session.Pending)
            {
                // Only a short burst is backdated: a song that appears after a long stretch without one starts now.
                if (session.Pending.Length == 0 && now - session.PendingChanged >= SettleTime)
                {
                    session.PendingSince = now;
                    session.PendingSinceWall = wallNow;
                    session.PendingListened = TimeSpan.Zero;
                }
                session.Pending = identity;
                session.PendingChanged = now;
                session.PendingDuration = null;
            }
            session.PendingSong = song;
            if (duration != null) session.PendingDuration = duration;
            if (Reported(timeline, playing, wallNow) is { } reported && timeline.LastUpdated != session.PendingReported)
            {
                session.PendingPosition = reported;
                session.PendingPositionAt = now;
                session.PendingReported = timeline.LastUpdated;
            }
            if (session.PendingPosition is { } held && session.PendingPlaying && !playing) session.PendingPosition = held + (now - session.PendingPositionAt);
            if (session.PendingPlaying != playing) session.PendingPositionAt = now;
            session.PendingPlaying = playing;
        }

        session.RunningSince = playing ? session.RunningSince ?? now : null;
        if (snapshot.State is MediaPlaybackState.Stopped or MediaPlaybackState.Closed) session.StoppedSince ??= now;
        else session.StoppedSince = null;
    }

    private void Advance(TimeSpan now)
    {
        foreach (var session in _sessions.Values)
        {
            Accrue(session, now);
            if (session.StoppedSince is { } stopped && now - stopped >= StopGrace && (session.Play != null || session.PendingSince != null))
            {
                if (session.Play != null) End(session.Play, "stopped");
                session.Play = null;
                ClearPending(session);
                continue;
            }
            if (session.PendingSince != null && session.Pending.Length > 0 && now - session.PendingChanged >= SettleTime) Commit(session, now);
            if (session.PendingSince == null && session.Play is { Scrobbled: false } play && Threshold(play.Duration) is { } due && play.Listened >= due)
            {
                play.Scrobbled = true;
                _due.Add(new ScrobbleRequest(play.Id, play.AppId, play.Song.Artist, play.Song.Title, play.Song.Album, play.Duration, play.StartedUtc));
                Log($"due #{play.Id} \"{play.Song.Artist} – {play.Song.Title}\" after {play.Listened:m\\:ss}");
            }
        }
        foreach (var orphan in _orphans.Where(o => now - o.Since >= OrphanGrace).ToList())
        {
            _orphans.Remove(orphan);
            End(orphan.Play, "session didn't come back");
        }
    }

    private void Commit(Session session, TimeSpan now)
    {
        var song = session.PendingSong!;
        if (session.Play != null) End(session.Play, "song changed");
        var play = TakeOrphan(session.AppId, song.Identity);
        if (play != null)
        {
            play.Song = song;
            play.Listened += session.PendingListened;
            if (session.PendingDuration != null) play.Duration = session.PendingDuration;
            Log($"adopt #{play.Id} into {session.Id}");
        }
        else
        {
            play = Start(session.AppId, song, session.PendingSinceWall, session.PendingDuration);
            play.Listened = session.PendingListened;
        }
        session.Play = play;
        // The position seen while settling becomes the base for repeat detection.
        if (session.PendingPosition is { } position)
        {
            play.Position = position + (session.PendingPlaying ? now - session.PendingPositionAt : TimeSpan.Zero);
            play.PositionAt = now;
            play.PositionReported = session.PendingReported;
        }
        play.PositionRunning = session.PendingPlaying;
        ClearPending(session);
    }

    private Play Start(string appId, ScrobbleSong song, DateTimeOffset startedUtc, TimeSpan? duration)
    {
        var play = new Play { Id = ++_nextPlayId, AppId = appId, Song = song, StartedUtc = startedUtc.ToUniversalTime(), Duration = duration };
        Log($"start #{play.Id} {appId} \"{song.Artist} – {song.Title}\"{(song.Album.Length > 0 ? $" [{song.Album}]" : "")}" +
            $" {(duration is { } d ? d.ToString(@"m\:ss") : "unknown length")}, needs {(Threshold(duration) is { } t ? t.ToString(@"m\:ss") : "never (too short)")}");
        return play;
    }

    // A repeat: the position fell back to the start of a song with a known length, and this play already
    // counted (scrobbled, or 30 s listened). Returns the new play's position, or null. A timeline that loses
    // its duration (some apps reset it mid-song) is never a repeat.
    private static TimeSpan? CheckRepeat(Play play, MediaTimeline timeline, bool playing, TimeSpan now, DateTimeOffset wallNow)
    {
        bool hadDuration = play.Duration != null;
        if (play.PositionAt is { } at)
        {
            if (play.PositionRunning) play.Position += now - at;
            play.PositionAt = now;
        }
        TimeSpan? restart = null;
        if (timeline.LastUpdated != DateTimeOffset.MinValue && timeline.LastUpdated != play.PositionReported
            && Reported(timeline, playing, wallNow) is { } reported)
        {
            if (play.PositionAt != null && hadDuration && timeline.HasDuration && play.Position - reported >= RepeatDrop
                && reported < RepeatBelow && (play.Scrobbled || play.Listened >= RepeatListened))
                restart = reported;
            play.Position = reported;
            play.PositionAt = now;
            play.PositionReported = timeline.LastUpdated;
        }
        play.PositionRunning = playing;
        return restart;
    }

    private static void Observe(Play play, MediaTimeline timeline, bool playing, TimeSpan now, DateTimeOffset wallNow)
    {
        if (timeline.LastUpdated != DateTimeOffset.MinValue && Reported(timeline, playing, wallNow) is { } reported)
        {
            play.Position = reported;
            play.PositionAt = now;
            play.PositionReported = timeline.LastUpdated;
        }
        play.PositionRunning = playing;
    }

    // The position now, from a report made at LastUpdated; null when the session never reported one.
    private static TimeSpan? Reported(MediaTimeline timeline, bool playing, DateTimeOffset wallNow)
    {
        if (timeline.LastUpdated == DateTimeOffset.MinValue) return null;
        var position = timeline.Position - timeline.Start;
        if (playing && wallNow > timeline.LastUpdated) position += wallNow - timeline.LastUpdated;
        if (timeline.HasDuration && position > timeline.Duration) position = timeline.Duration;
        return position < TimeSpan.Zero ? TimeSpan.Zero : position;
    }

    private Play? TakeOrphan(string appId, string identity)
    {
        var orphan = _orphans.FirstOrDefault(o => string.Equals(o.Play.AppId, appId, StringComparison.OrdinalIgnoreCase) && o.Play.Song.Identity == identity);
        if (orphan == null) return null;
        _orphans.Remove(orphan);
        return orphan.Play;
    }

    // Moves time spent playing since the last call onto the settling song, or onto the play.
    private static void Accrue(Session session, TimeSpan now)
    {
        if (session.RunningSince is not { } since || now <= since) return;
        if (session.PendingSince != null) session.PendingListened += now - since;
        else if (session.Play != null) session.Play.Listened += now - since;
        session.RunningSince = now;
    }

    private static TimeSpan Listened(Session session, Play play, TimeSpan now) =>
        play.Listened + (session.PendingSince == null && session.RunningSince is { } since && now > since ? now - since : TimeSpan.Zero);

    private static void ClearPending(Session session)
    {
        session.PendingSince = null;
        session.Pending = "";
        session.PendingSong = null;
        session.PendingDuration = null;
        session.PendingListened = TimeSpan.Zero;
        session.PendingPosition = null;
        session.PendingReported = DateTimeOffset.MinValue;
    }

    private void End(Play play, string reason) =>
        Log($"end #{play.Id} \"{play.Song.Title}\" ({reason}; {(play.Scrobbled ? "scrobbled" : $"not scrobbled, {play.Listened:m\\:ss} listened")})");

    private void Log(string line) => Trace?.Invoke(line);

    private static TimeSpan Max(TimeSpan a, TimeSpan b) => a > b ? a : b;
}
