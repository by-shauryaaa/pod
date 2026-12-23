namespace AgyPet.Modules.Music;

// The media sessions Windows knows about. Implementations raise Changed, and are read and
// commanded, only on the thread that created them (the UI dispatcher).
public interface IMediaSource : IDisposable
{
    IReadOnlyList<MediaSessionSnapshot> Sessions { get; }

    // The session Windows itself would show first (the media flyout's choice), if any.
    string? CurrentSessionId { get; }

    event EventHandler? Changed;

    // Reads a session again, its art included, for when the app hasn't caught up with its own song change.
    void Reread(string sessionId) { }

    // Commands return false when the app refuses or the session has gone; the next Changed re-syncs.
    Task<bool> TogglePlayPauseAsync(string sessionId);
    Task<bool> NextAsync(string sessionId);
    Task<bool> PreviousAsync(string sessionId);
    Task<bool> SeekAsync(string sessionId, TimeSpan position);
}
