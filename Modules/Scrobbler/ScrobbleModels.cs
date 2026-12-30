using System.Text;

namespace AgyPet.Modules.Scrobbler;

// A song as it will be sent to Last.fm, after ScrobbleMetadata's cleanup.
public sealed record ScrobbleSong(string Artist, string Title, string Album)
{
    // Same artist and title, ignoring case and spacing: the album can change during a play without restarting it.
    public string Identity { get; } = ScrobbleIdentity.Of(Artist, Title);
}

// One play that passed the threshold: what track.scrobble needs. StartedUtc is when the play began.
public sealed record ScrobbleRequest(long PlayId, string AppId, string Artist, string Title, string Album, TimeSpan? Duration, DateTimeOffset StartedUtc)
{
    public long Timestamp => StartedUtc.ToUnixTimeSeconds();
}

// A play the tracker is counting, for the probe and the Settings status.
public sealed record ScrobblePlayStatus(long PlayId, string SessionId, string AppId, string Artist, string Title,
    TimeSpan Listened, TimeSpan? Due, bool Scrobbled, bool Settling);

public static class ScrobbleIdentity
{
    public static string Of(string artist, string title) => Normalize(artist) + "\u001f" + Normalize(title);

    private static string Normalize(string text)
    {
        var result = new StringBuilder(text.Length);
        bool space = false;
        foreach (char c in text.Trim())
        {
            if (char.IsWhiteSpace(c)) { space = true; continue; }
            if (space) result.Append(' ');
            space = false;
            result.Append(char.ToLowerInvariant(c));
        }
        return result.ToString();
    }
}
