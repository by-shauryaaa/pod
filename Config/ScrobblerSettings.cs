namespace AgyPet.Config;

// The Last.fm key, secret and session live in Credential Manager, never here.
public sealed class ScrobblerSettings
{
    public bool Enabled { get; set; }
    // The two-second "Scrobbled" card after each song is logged.
    public bool ShowFlash { get; set; } = true;
    public List<string> IgnoredApps { get; set; } = new();

    public void Normalize() =>
        IgnoredApps = (IgnoredApps ?? new()).Where(a => !string.IsNullOrWhiteSpace(a)).Distinct(StringComparer.OrdinalIgnoreCase).ToList();
}
