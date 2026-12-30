namespace AgyPet.Modules.Music;

public enum NowPlayingForm { Hidden, Playing, Paused, Next }

// What the card shows. During a song-change transition Track is the outgoing song and NextTrack the incoming one.
public sealed record NowPlayingState(
    NowPlayingForm Form,
    string SessionId,
    string AppId,
    MediaTrack Track,
    string TrackKey,
    // Elapsed ÷ duration, or null when the duration is unknown (or was lost during this song).
    double? Progress,
    TimeSpan Position,
    TimeSpan Duration,
    MediaControls Controls,
    MediaTrack? NextTrack,
    string? NextTrackKey,
    int SessionCount,
    int SessionIndex)
{
    public static NowPlayingState Hidden { get; } = new(NowPlayingForm.Hidden, "", "", MediaTrack.Empty, "", null,
        TimeSpan.Zero, TimeSpan.Zero, MediaControls.None, null, null, 0, 0);
    public bool CanSeek => Controls.Seek && Progress != null && Form is NowPlayingForm.Playing or NowPlayingForm.Paused;
}

public sealed record SessionInfo(string SessionId, string AppId, MediaTrack Track, string TrackKey, MediaControls Controls, TimeSpan? PausedSince);

// Pure state machine for the Music card (plan §3.1–3.3): session choice, paused grace, position
// extrapolation and the song-change transition. Monotonic time drives everything; wall time is only
// used to age the timeline a session reported.
public sealed class NowPlayingTracker
{
    public static readonly TimeSpan SettleTime = TimeSpan.FromMilliseconds(250);
    public static readonly TimeSpan ArtWait = TimeSpan.FromMilliseconds(1200);
    public static readonly TimeSpan UnstableLimit = TimeSpan.FromSeconds(3);
    public static readonly TimeSpan SplitTime = TimeSpan.FromMilliseconds(1300); // 300 ms morph + 1 s hold
    public static readonly TimeSpan ChangingGrace = TimeSpan.FromSeconds(2);
    public static readonly TimeSpan ProgressTick = TimeSpan.FromSeconds(1);

    private sealed class Session
    {
        public required MediaSessionSnapshot Snapshot { get; set; }
        public required TimeSpan FirstSeen { get; init; }
        public bool Playing { get; set; }
        public TimeSpan? PlayingSince { get; set; }
        public TimeSpan? PausedSince { get; set; }
        public TimeSpan? ChangingSince { get; set; }
        public TimeSpan AnchorPosition { get; set; }
        public TimeSpan AnchorAt { get; set; }
        public bool AnchorRunning { get; set; }
        public DateTimeOffset ReportedAt { get; set; } = DateTimeOffset.MinValue;
        public string TimelineTrack { get; set; } = "";
        public bool HadDuration { get; set; }
        public bool TimelineLost { get; set; }
    }

    private readonly Dictionary<string, Session> _sessions = new();
    private readonly HashSet<string> _artReady = new();
    private HashSet<string> _ignored = new(StringComparer.OrdinalIgnoreCase);
    private string? _windowsCurrent, _manualId;
    private bool _hovered;

    // What is on the card: the session, the song shown (lags the live song during a transition).
    private string? _shownId;
    private MediaTrack _shownTrack = MediaTrack.Empty;
    private string _shownKey = "";
    private string? _pendingKey;
    private TimeSpan _pendingStart, _pendingChanged;
    private TimeSpan? _splitUntil;
    private int _restarts;

    // Null keeps paused media until its session stops.
    public TimeSpan? PausedHide { get; set; } = TimeSpan.FromSeconds(30);
    public bool ShowTransition { get; set; } = true;
    public NowPlayingState State { get; private set; } = NowPlayingState.Hidden;
    public SessionInfo? LastPaused =>
        _sessions.Values
            .Where(s => !_ignored.Contains(s.Snapshot.AppId) && !s.Playing && s.PausedSince != null && !s.Snapshot.Track.IsEmpty)
            .OrderByDescending(s => s.PausedSince)
            .Select(s => new SessionInfo(s.Snapshot.SessionId, s.Snapshot.AppId, s.Snapshot.Track, s.Snapshot.TrackKey, s.Snapshot.Controls, s.PausedSince))
            .FirstOrDefault();

    public void SetIgnored(IEnumerable<string> appIds) => _ignored = new(appIds, StringComparer.OrdinalIgnoreCase);

    public NowPlayingState Update(IReadOnlyList<MediaSessionSnapshot> snapshots, string? windowsCurrent, TimeSpan now, DateTimeOffset wallNow)
    {
        _windowsCurrent = windowsCurrent;
        foreach (string gone in _sessions.Keys.Where(id => snapshots.All(s => s.SessionId != id)).ToList()) _sessions.Remove(gone);
        foreach (var snapshot in snapshots)
        {
            bool isNew = !_sessions.TryGetValue(snapshot.SessionId, out var session);
            if (isNew) _sessions[snapshot.SessionId] = session = new Session { Snapshot = snapshot, FirstSeen = now };
            session!.Snapshot = snapshot;
            Ingest(session, now, wallNow);
            // A session already paused when first seen (at startup) paused when it last reported, not now,
            // so a tab paused an hour ago doesn't reappear for the whole grace period.
            if (isNew && session.PausedSince != null && snapshot.Timeline.LastUpdated != DateTimeOffset.MinValue)
            {
                var age = wallNow - snapshot.Timeline.LastUpdated;
                if (age > TimeSpan.Zero) session.PausedSince = now - age;
            }
        }
        return Evaluate(now);
    }

    public NowPlayingState Tick(TimeSpan now) => Evaluate(now);

    public NowPlayingState SetHovered(bool hovered, TimeSpan now)
    {
        // Leaving restarts the paused grace for the session that was held.
        if (_hovered && !hovered && _shownId != null && _sessions.TryGetValue(_shownId, out var shown) && shown.PausedSince != null)
            shown.PausedSince = now;
        _hovered = hovered;
        return Evaluate(now);
    }

    public NowPlayingState ArtReady(string trackKey, TimeSpan now)
    {
        if (_artReady.Count > 32) _artReady.Clear();
        _artReady.Add(trackKey);
        return Evaluate(now);
    }

    // Moves to the next (step 1) or previous (step -1) visible session, by first seen, and keeps it until it
    // stops or hides.
    public NowPlayingState CycleSession(TimeSpan now, int step = 1)
    {
        var visible = Visible(now);
        if (visible.Count < 2) return State;
        int index = visible.FindIndex(s => s.Snapshot.SessionId == _shownId);
        var next = visible[((index + step) % visible.Count + visible.Count) % visible.Count];
        _manualId = next.Snapshot.SessionId;
        if (next.PausedSince != null) next.PausedSince = now;
        return Evaluate(now);
    }

    // The apps the card can show, by first seen.
    public IReadOnlyList<(string SessionId, string AppId)> Apps(TimeSpan now) => Visible(now).Select(s => (s.Snapshot.SessionId, s.Snapshot.AppId)).ToList();

    public NowPlayingState SelectSession(string sessionId, TimeSpan now)
    {
        if (Visible(now).FirstOrDefault(s => s.Snapshot.SessionId == sessionId) is not { } session) return State;
        _manualId = sessionId;
        if (session.PausedSince != null) session.PausedSince = now;
        return Evaluate(now);
    }

    public void Clear()
    {
        _sessions.Clear(); _artReady.Clear(); _windowsCurrent = _manualId = null; _hovered = false;
        ShowLive(null); State = NowPlayingState.Hidden;
    }

    public TimeSpan? NextTick(TimeSpan now)
    {
        var due = new List<TimeSpan>();
        foreach (var session in _sessions.Values)
        {
            if (session.ChangingSince is { } changing && now - changing < ChangingGrace) due.Add(changing + ChangingGrace);
            if (PausedHide is { } hide && !session.Playing && session.PausedSince is { } paused && !(_hovered && session.Snapshot.SessionId == _shownId))
                if (now - paused < hide) due.Add(paused + hide);
        }
        if (_splitUntil is { } split) due.Add(split);
        else if (_pendingKey != null)
        {
            due.Add(Max(_pendingChanged + SettleTime, now));
            due.Add(_pendingStart + ArtWait);
            due.Add(_pendingStart + UnstableLimit);
        }
        if (State.Form == NowPlayingForm.Playing && State.Progress != null) due.Add(now + ProgressTick);
        var future = due.Where(d => d >= now).ToList();
        return future.Count == 0 ? null : future.Min();
    }

    private static TimeSpan Max(TimeSpan a, TimeSpan b) => a > b ? a : b;

    private void Ingest(Session session, TimeSpan now, DateTimeOffset wallNow)
    {
        var snapshot = session.Snapshot;
        var timeline = snapshot.Timeline;
        if (session.TimelineTrack != snapshot.TrackKey)
        {
            session.TimelineTrack = snapshot.TrackKey;
            session.HadDuration = session.TimelineLost = false;
        }
        if (timeline.HasDuration) session.HadDuration = true;
        // Some apps drop the timeline mid-song; keep the arc hidden for the rest of it instead of flickering.
        else if (session.HadDuration) session.TimelineLost = true;

        UpdateState(session, now);
        if (timeline.LastUpdated != session.ReportedAt)
        {
            session.ReportedAt = timeline.LastUpdated;
            var age = wallNow - timeline.LastUpdated;
            if (age < TimeSpan.Zero || timeline.LastUpdated == DateTimeOffset.MinValue) age = TimeSpan.Zero;
            var position = timeline.Position - timeline.Start;
            if (session.Playing) position += age * snapshot.PlaybackRate;
            session.AnchorPosition = position;
            session.AnchorAt = now;
            session.AnchorRunning = session.Playing;
        }
    }

    // Applies playback status, treating a short Changing as the previous state and a long one as paused.
    private void UpdateState(Session session, TimeSpan now)
    {
        var status = session.Snapshot.State;
        bool playing;
        if (status == MediaPlaybackState.Changing)
        {
            session.ChangingSince ??= now;
            playing = now - session.ChangingSince < ChangingGrace && session.Playing;
        }
        else
        {
            session.ChangingSince = null;
            playing = status == MediaPlaybackState.Playing;
        }
        bool paused = !playing && (status is MediaPlaybackState.Paused or MediaPlaybackState.Changing);
        if (playing && !session.Playing) { session.PlayingSince = now; }
        if (playing) session.PausedSince = null;
        else if (paused) session.PausedSince ??= now;
        else session.PausedSince = null;

        if (playing != session.AnchorRunning)
        {
            session.AnchorPosition = PositionAt(session, now);
            session.AnchorAt = now;
            session.AnchorRunning = playing;
        }
        session.Playing = playing;
    }

    private static TimeSpan PositionAt(Session session, TimeSpan now)
    {
        var position = session.AnchorPosition;
        if (session.AnchorRunning) position += (now - session.AnchorAt) * session.Snapshot.PlaybackRate;
        var duration = session.Snapshot.Timeline.Duration;
        if (position < TimeSpan.Zero) position = TimeSpan.Zero;
        return session.Snapshot.Timeline.HasDuration && position > duration ? duration : position;
    }

    private bool IsVisible(Session session, TimeSpan now)
    {
        if (_ignored.Contains(session.Snapshot.AppId)) return false;
        if (session.Playing) return true;
        if (session.PausedSince is not { } paused) return false;
        if (_hovered && session.Snapshot.SessionId == _shownId) return true;
        return PausedHide is not { } hide || now - paused < hide;
    }

    private List<Session> Visible(TimeSpan now) =>
        _sessions.Values.Where(s => IsVisible(s, now)).OrderBy(s => s.FirstSeen).ToList();

    private Session? Select(List<Session> visible)
    {
        if (_manualId != null)
        {
            var manual = visible.FirstOrDefault(s => s.Snapshot.SessionId == _manualId);
            if (manual != null) return manual;
            _manualId = null;
        }
        var current = visible.FirstOrDefault(s => s.Snapshot.SessionId == _windowsCurrent);
        if (current is { Playing: true }) return current;
        var playing = visible.Where(s => s.Playing).OrderByDescending(s => s.PlayingSince).FirstOrDefault();
        if (playing != null) return playing;
        // Windows often reports no current session while everything is paused: take the latest paused.
        return visible.OrderByDescending(s => s.PausedSince).FirstOrDefault();
    }

    private NowPlayingState Evaluate(TimeSpan now)
    {
        foreach (var session in _sessions.Values) UpdateState(session, now);
        var visible = Visible(now);
        var selected = Select(visible);
        if (selected == null) { ShowLive(null); return State = NowPlayingState.Hidden; }

        var live = selected.Snapshot;
        if (selected.Snapshot.SessionId != _shownId) ShowLive(live);
        else if (live.TrackKey == _shownKey) { _pendingKey = null; _splitUntil = null; }
        // A song's properties often arrive in pieces; an empty one keeps the current song on screen.
        else if (!live.Track.IsEmpty || _shownTrack.IsEmpty) Transition(selected, live, now);

        bool next = _splitUntil != null;
        bool settling = _pendingKey != null && !next;
        bool showingOld = next || settling;
        var position = PositionAt(selected, now);
        var duration = live.Timeline.Duration;
        double? progress = showingOld ? 1.0
            : live.Timeline.HasDuration && !selected.TimelineLost ? Math.Clamp(position.TotalSeconds / duration.TotalSeconds, 0, 1) : null;
        var controls = live.Controls with { Seek = live.Controls.Seek && live.Timeline.HasDuration && !selected.TimelineLost };
        return State = new NowPlayingState(
            next ? NowPlayingForm.Next : selected.Playing ? NowPlayingForm.Playing : NowPlayingForm.Paused,
            live.SessionId, live.AppId, _shownTrack, _shownKey, progress,
            showingOld ? TimeSpan.Zero : position, showingOld ? TimeSpan.Zero : duration, controls,
            next ? live.Track : null, next ? live.TrackKey : null,
            visible.Count, visible.IndexOf(selected));
    }

    private void Transition(Session session, MediaSessionSnapshot live, TimeSpan now)
    {
        bool animate = ShowTransition && !_hovered && session.Playing && !_shownTrack.IsEmpty;
        if (!animate) { ShowLive(live); return; }
        if (_splitUntil is { } split)
        {
            if (live.TrackKey != _pendingKey)
            {
                // A further change mid-transition: restart once, then stop animating until things settle.
                if (_restarts >= 1) { ShowLive(live); return; }
                _restarts++;
                _splitUntil = null;
                BeginPending(live, now);
                return;
            }
            if (now >= split) { ShowLive(live); _restarts = 0; }
            return;
        }
        if (_pendingKey != live.TrackKey)
        {
            if (_pendingKey == null) _pendingStart = now;
            _pendingKey = live.TrackKey;
            _pendingChanged = now;
        }
        if (now - _pendingStart >= UnstableLimit && now - _pendingChanged < SettleTime) { ShowLive(live); return; }
        if (now - _pendingChanged >= SettleTime && (_artReady.Contains(live.TrackKey) || now - _pendingStart >= ArtWait))
            _splitUntil = now + SplitTime;
    }

    private void BeginPending(MediaSessionSnapshot live, TimeSpan now)
    {
        _pendingKey = live.TrackKey;
        _pendingStart = _pendingChanged = now;
    }

    private void ShowLive(MediaSessionSnapshot? live)
    {
        _shownId = live?.SessionId;
        _shownTrack = live?.Track ?? MediaTrack.Empty;
        _shownKey = live?.TrackKey ?? "";
        _pendingKey = null;
        _splitUntil = null;
        if (live == null) _restarts = 0;
    }
}
