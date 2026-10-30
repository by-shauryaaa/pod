namespace AgyPet.Config;

public sealed class MusicSettings
{
    public static readonly int[] PausedHideChoices = { 10, 30, 120, 0 }; // 0 = never hide

    public bool Enabled { get; set; }
    public bool UseArtColours { get; set; } = true;
    public bool ShowTransition { get; set; } = true;
    public int PausedHideSeconds { get; set; } = 30;
    public List<string> IgnoredApps { get; set; } = new();
    public string? LastAppId { get; set; }

    public void Normalize()
    {
        if (string.IsNullOrWhiteSpace(LastAppId)) LastAppId = null;
        if (!PausedHideChoices.Contains(PausedHideSeconds)) PausedHideSeconds = 30;
        IgnoredApps = (IgnoredApps ?? new()).Where(a => !string.IsNullOrWhiteSpace(a)).Distinct(StringComparer.OrdinalIgnoreCase).ToList();
    }
}
