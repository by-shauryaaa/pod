using System.Globalization;
using System.IO;
using System.Text;

namespace AgyPet.Modules.Music;

// Mirrors GlobalSystemMediaTransportControlsSessionPlaybackStatus so the rest of the module has no WinRT types.
public enum MediaPlaybackState { Closed, Opened, Changing, Stopped, Playing, Paused }

public enum MediaKind { Unknown, Music, Video, Image }

public sealed record MediaTrack(string Title, string Artist, string Album)
{
    public static MediaTrack Empty { get; } = new("", "", "");
    public bool IsEmpty => Title.Length == 0 && Artist.Length == 0 && Album.Length == 0;

    public static MediaTrack Create(string? title, string? artist, string? album) =>
        new(MediaText.Clean(title), MediaText.Clean(artist), MediaText.Clean(album));
}

public sealed record MediaControls(bool PlayPause, bool Next, bool Previous, bool Seek)
{
    public static MediaControls None { get; } = new(false, false, false, false);
}

// Position is as reported at LastUpdated; the tracker extrapolates while playing.
public sealed record MediaTimeline(TimeSpan Start, TimeSpan End, TimeSpan Position, DateTimeOffset LastUpdated)
{
    public static MediaTimeline Unknown { get; } = new(TimeSpan.Zero, TimeSpan.Zero, TimeSpan.Zero, DateTimeOffset.MinValue);
    public bool HasDuration => End > Start;
    public TimeSpan Duration => HasDuration ? End - Start : TimeSpan.Zero;
}

// One app's media session at one moment. Immutable; the source publishes a new one per change.
public sealed record MediaSessionSnapshot(
    string SessionId,
    string AppId,
    MediaTrack Track,
    MediaPlaybackState State,
    MediaKind Kind,
    double PlaybackRate,
    MediaTimeline Timeline,
    MediaControls Controls,
    // Opens the album art, or returns null when the session has none; never throws.
    Func<CancellationToken, Task<Stream?>>? OpenThumbnail = null,
    // Grows whenever the app may have changed the art, so a picture that arrives after the title is noticed.
    long ThumbnailStamp = 0)
{
    // Same app and same song: the tracker treats a change of this key as a track change.
    public string TrackKey => string.Join('\u001f', AppId, Track.Title, Track.Artist, Track.Album);
    public bool IsActive => State is MediaPlaybackState.Playing or MediaPlaybackState.Paused or MediaPlaybackState.Changing;
}

public static class MediaText
{
    public const int MaxLength = 200;

    // App- and website-supplied text: drop format/control characters (bidi overrides, zero-width), collapse whitespace, cap.
    public static string Clean(string? text)
    {
        if (string.IsNullOrEmpty(text)) return "";
        var result = new StringBuilder();
        bool space = false;
        foreach (var rune in text.EnumerateRunes())
        {
            var category = Rune.GetUnicodeCategory(rune);
            if (category is UnicodeCategory.Format or UnicodeCategory.Control) continue;
            if (Rune.IsWhiteSpace(rune)) { space = result.Length > 0; continue; }
            if (space) result.Append(' ');
            space = false;
            result.Append(rune.ToString());
        }
        if (result.Length <= MaxLength) return result.ToString();
        int cut = MaxLength - 1;
        if (char.IsHighSurrogate(result[cut - 1])) cut--;
        return result.ToString(0, cut) + "…";
    }
}
