namespace AgyPet.Config;

public enum BoostLevel { Low = 1, Medium, High }

// What an output's boost is set to, and the level it goes back to when it's turned on again.
public sealed class OutputBoost
{
    public bool On { get; set; }
    public BoostLevel Level { get; set; } = BoostLevel.Medium;
}

public sealed class MusicSettings
{
    public static readonly int[] PausedHideChoices = { 10, 30, 120, 0 }; // 0 = never hide

    public bool Enabled { get; set; }
    public bool UseArtColours { get; set; } = true;
    public bool ShowTransition { get; set; } = true;
    public int PausedHideSeconds { get; set; } = 30;
    public List<string> IgnoredApps { get; set; } = new();
    public string? LastAppId { get; set; }
    // Volume boost: whether the volume can go past 100 %, and each output's own setting, by Windows' ID.
    public bool AllowBoost { get; set; } = true;
    public Dictionary<string, OutputBoost> Boost { get; set; } = new();
    // +3, +6 and +9 dB.
    public static float BoostGain(BoostLevel level) => level switch { BoostLevel.Low => 1.413f, BoostLevel.High => 2.818f, _ => 1.995f };

    public void Normalize()
    {
        if (string.IsNullOrWhiteSpace(LastAppId)) LastAppId = null;
        if (!PausedHideChoices.Contains(PausedHideSeconds)) PausedHideSeconds = 30;
        Boost = (Boost ?? new()).Where(b => !string.IsNullOrWhiteSpace(b.Key) && b.Value != null).ToDictionary();
        foreach (var boost in Boost.Values) if (!Enum.IsDefined(boost.Level)) boost.Level = BoostLevel.Medium;
        IgnoredApps = (IgnoredApps ?? new()).Where(a => !string.IsNullOrWhiteSpace(a)).Distinct(StringComparer.OrdinalIgnoreCase).ToList();
    }
}
