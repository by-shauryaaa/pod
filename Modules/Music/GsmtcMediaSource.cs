using System.IO;
using System.Windows.Threading;
using Windows.Foundation;
using Windows.Media.Control;
using Windows.Storage.Streams;
using WinMediaType = Windows.Media.MediaPlaybackType;
using WinSession = Windows.Media.Control.GlobalSystemMediaTransportControlsSession;

namespace AgyPet.Modules.Music;

// Adapter over Windows' Global System Media Transport Controls (the source of the quick-settings media flyout).
// WinRT raises events on thread-pool threads; every event is posted to the dispatcher and all state lives there.
public sealed class GsmtcMediaSource : IMediaSource
{
    public const int MaxThumbnailBytes = 4 * 1024 * 1024;

    private sealed class Entry
    {
        public required WinSession Session { get; init; }
        public required string Id { get; init; }
        public MediaSessionSnapshot? Snapshot { get; set; }
        public int Version { get; set; }
        public long ThumbnailStamp { get; set; }
        public TypedEventHandler<WinSession, MediaPropertiesChangedEventArgs>? OnProperties { get; set; }
        public TypedEventHandler<WinSession, PlaybackInfoChangedEventArgs>? OnPlayback { get; set; }
        public TypedEventHandler<WinSession, TimelinePropertiesChangedEventArgs>? OnTimeline { get; set; }
    }

    private readonly GlobalSystemMediaTransportControlsSessionManager _manager;
    private readonly Dispatcher _dispatcher;
    private readonly List<Entry> _entries = new();
    private readonly TypedEventHandler<GlobalSystemMediaTransportControlsSessionManager, CurrentSessionChangedEventArgs> _onCurrent;
    private readonly TypedEventHandler<GlobalSystemMediaTransportControlsSessionManager, SessionsChangedEventArgs> _onSessions;
    private IReadOnlyList<MediaSessionSnapshot> _sessions = Array.Empty<MediaSessionSnapshot>();
    private int _nextId;
    private long _lastStamp; // Shared by all sessions, so a newer stamp always means a newer picture.
    private bool _disposed;

    public IReadOnlyList<MediaSessionSnapshot> Sessions => _sessions;
    public string? CurrentSessionId { get; private set; }
    public event EventHandler? Changed;

    private GsmtcMediaSource(GlobalSystemMediaTransportControlsSessionManager manager, Dispatcher dispatcher)
    {
        _manager = manager;
        _dispatcher = dispatcher;
        _onCurrent = (_, _) => Post(() => { UpdateCurrent(); Publish(); });
        _onSessions = (_, _) => Post(SyncSessions);
        _manager.CurrentSessionChanged += _onCurrent;
        _manager.SessionsChanged += _onSessions;
    }

    // Returns null when the API is unavailable (older Windows, policy, a broken media service).
    public static async Task<GsmtcMediaSource?> CreateAsync(Dispatcher dispatcher)
    {
        try
        {
            var manager = await GlobalSystemMediaTransportControlsSessionManager.RequestAsync();
            var source = new GsmtcMediaSource(manager, dispatcher);
            await source.SyncSessionsAsync();
            return source;
        }
        catch (Exception ex) when (ex is not OutOfMemoryException) { return null; }
    }

    public Task<bool> TogglePlayPauseAsync(string sessionId) => Command(sessionId, s => s.TryTogglePlayPauseAsync().AsTask());
    public Task<bool> NextAsync(string sessionId) => Command(sessionId, s => s.TrySkipNextAsync().AsTask());
    public Task<bool> PreviousAsync(string sessionId) => Command(sessionId, s => s.TrySkipPreviousAsync().AsTask());
    public Task<bool> SeekAsync(string sessionId, TimeSpan position) =>
        Command(sessionId, s => s.TryChangePlaybackPositionAsync(position.Ticks).AsTask());

    public void Dispose()
    {
        if (_disposed) return;
        _disposed = true;
        _manager.CurrentSessionChanged -= _onCurrent;
        _manager.SessionsChanged -= _onSessions;
        foreach (var entry in _entries) Unsubscribe(entry);
        _entries.Clear();
        _sessions = Array.Empty<MediaSessionSnapshot>();
    }

    private async Task<bool> Command(string sessionId, Func<WinSession, Task<bool>> run)
    {
        var entry = _entries.FirstOrDefault(e => e.Id == sessionId);
        if (entry == null || _disposed) return false;
        try { return await run(entry.Session); }
        catch (Exception ex) when (ex is not OutOfMemoryException) { return false; }
    }

    private void Post(Action action) => _dispatcher.BeginInvoke(() => { if (!_disposed) action(); });
    private void Post(Func<Task> action) => _dispatcher.BeginInvoke(async () => { if (!_disposed) await action(); });

    private void SyncSessions() => _ = SyncSessionsAsync();

    private async Task SyncSessionsAsync()
    {
        IReadOnlyList<WinSession> live;
        try { live = _manager.GetSessions(); }
        catch (Exception ex) when (ex is not OutOfMemoryException) { live = Array.Empty<WinSession>(); }

        // GetSessions reuses the managed wrapper for a session it already returned, so reference equality tracks it.
        foreach (var gone in _entries.Where(e => !live.Any(s => ReferenceEquals(s, e.Session))).ToList())
        {
            Unsubscribe(gone);
            _entries.Remove(gone);
        }
        var added = new List<Entry>();
        foreach (var session in live)
        {
            if (_entries.Any(e => ReferenceEquals(e.Session, session))) continue;
            var entry = new Entry { Session = session, Id = "s" + (++_nextId), ThumbnailStamp = ++_lastStamp };
            Subscribe(entry);
            _entries.Add(entry);
            added.Add(entry);
        }
        UpdateCurrent();
        Publish();
        await Task.WhenAll(added.Select(RefreshAsync));
    }

    private void Subscribe(Entry entry)
    {
        entry.OnProperties = (_, _) => Post(() => { entry.ThumbnailStamp = ++_lastStamp; return RefreshAsync(entry); });
        entry.OnPlayback = (_, _) => Post(() => RefreshAsync(entry));
        entry.OnTimeline = (_, _) => Post(() => RefreshAsync(entry));
        entry.Session.MediaPropertiesChanged += entry.OnProperties;
        entry.Session.PlaybackInfoChanged += entry.OnPlayback;
        entry.Session.TimelinePropertiesChanged += entry.OnTimeline;
    }

    public void Reread(string sessionId)
    {
        if (_disposed || _entries.FirstOrDefault(e => e.Id == sessionId) is not { } entry) return;
        entry.ThumbnailStamp = ++_lastStamp;
        _ = RefreshAsync(entry);
    }

    private static void Unsubscribe(Entry entry)
    {
        try
        {
            if (entry.OnProperties != null) entry.Session.MediaPropertiesChanged -= entry.OnProperties;
            if (entry.OnPlayback != null) entry.Session.PlaybackInfoChanged -= entry.OnPlayback;
            if (entry.OnTimeline != null) entry.Session.TimelinePropertiesChanged -= entry.OnTimeline;
        }
        catch (Exception ex) when (ex is not OutOfMemoryException) { /* The app's session is already gone. */ }
    }

    private void UpdateCurrent()
    {
        WinSession? current = null;
        try { current = _manager.GetCurrentSession(); }
        catch (Exception ex) when (ex is not OutOfMemoryException) { }
        CurrentSessionId = current == null ? null : MatchCurrent(current.SourceAppUserModelId);
    }

    // GetCurrentSession returns a separate object from the GetSessions ones (not even the same COM identity),
    // so it is matched by app. Several sessions from one app (browser tabs): prefer the playing one, else none.
    private string? MatchCurrent(string appId)
    {
        var candidates = _entries.Where(e => e.Session.SourceAppUserModelId == appId).ToList();
        if (candidates.Count <= 1) return candidates.FirstOrDefault()?.Id;
        var playing = candidates.Where(e => e.Snapshot?.State == MediaPlaybackState.Playing).ToList();
        return playing.Count == 1 ? playing[0].Id : null;
    }

    // Reads the whole session; overlapping refreshes (events often arrive in bursts) keep only the newest result.
    private async Task RefreshAsync(Entry entry)
    {
        int version = ++entry.Version;
        MediaSessionSnapshot? snapshot;
        try { snapshot = await ReadAsync(entry); }
        catch (Exception ex) when (ex is not OutOfMemoryException) { return; } // Closing mid-read; SessionsChanged removes it.
        if (_disposed || version != entry.Version || !_entries.Contains(entry) || snapshot == entry.Snapshot) return;
        entry.Snapshot = snapshot;
        Publish();
    }

    private static async Task<MediaSessionSnapshot> ReadAsync(Entry entry)
    {
        var session = entry.Session;
        long stamp = entry.ThumbnailStamp;
        var properties = await session.TryGetMediaPropertiesAsync();
        var playback = session.GetPlaybackInfo();
        var timeline = session.GetTimelineProperties();
        var controls = playback?.Controls;
        WinMediaType? type = properties?.PlaybackType ?? playback?.PlaybackType;
        return new MediaSessionSnapshot(
            entry.Id,
            MediaText.Clean(session.SourceAppUserModelId),
            MediaTrack.Create(properties?.Title, properties?.Artist, properties?.AlbumTitle),
            playback == null ? MediaPlaybackState.Closed : (MediaPlaybackState)(int)playback.PlaybackStatus,
            type switch
            {
                WinMediaType.Music => MediaKind.Music,
                WinMediaType.Video => MediaKind.Video,
                WinMediaType.Image => MediaKind.Image,
                _ => MediaKind.Unknown
            },
            playback?.PlaybackRate is double rate && rate > 0 ? rate : 1.0,
            timeline == null ? MediaTimeline.Unknown : new MediaTimeline(timeline.StartTime, timeline.EndTime, timeline.Position, timeline.LastUpdatedTime),
            controls == null ? MediaControls.None : new MediaControls(controls.IsPlayPauseToggleEnabled, controls.IsNextEnabled,
                controls.IsPreviousEnabled, controls.IsPlaybackPositionEnabled),
            OpenThumbnail(properties?.Thumbnail), stamp);
    }

    private static Func<CancellationToken, Task<Stream?>>? OpenThumbnail(IRandomAccessStreamReference? reference)
    {
        if (reference == null) return null;
        return async cancellation =>
        {
            try
            {
                using var stream = await reference.OpenReadAsync().AsTask(cancellation);
                if (stream.Size > MaxThumbnailBytes) return null;
                using var input = stream.AsStreamForRead();
                var copy = new MemoryStream();
                var buffer = new byte[81920];
                int read;
                while ((read = await input.ReadAsync(buffer, cancellation)) > 0)
                {
                    if (copy.Length + read > MaxThumbnailBytes) return null;
                    copy.Write(buffer, 0, read);
                }
                copy.Position = 0;
                return copy.Length == 0 ? null : copy;
            }
            catch (OperationCanceledException) { throw; }
            catch (Exception ex) when (ex is not OutOfMemoryException) { return null; }
        };
    }

    // Snapshots are published in session order; sessions whose first read hasn't finished are left out.
    private void Publish()
    {
        var next = _entries.Where(e => e.Snapshot != null).Select(e => e.Snapshot!).ToList();
        if (next.SequenceEqual(_sessions) && next.Count == _sessions.Count && _publishedCurrent == CurrentSessionId) return;
        _sessions = next;
        _publishedCurrent = CurrentSessionId;
        Changed?.Invoke(this, EventArgs.Empty);
    }

    private string? _publishedCurrent;
}
