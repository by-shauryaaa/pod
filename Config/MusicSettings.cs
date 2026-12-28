namespace AgyPet.Config;

public enum BoostLevel { Low, Medium, High }

public sealed class MusicSettings
{
    public static readonly int[] PausedHideChoices = { 10, 30, 120, 0 }; // 0 = never hide

    public bool Enabled { get; set; }
    public bool UseArtColours { get; set; } = true;
    public bool ShowTransition { get; set; } = true;
    public int PausedHideSeconds { get; set; } = 30;
    public List<string> IgnoredApps { get; set; } = new();
    public string? LastAppId { get; set; }
    // Volume boost: the outputs it's on for, by Windows' ID, and one level for all of them.
    public List<string> BoostOutputs { get; set; } = new();
    public BoostLevel BoostLevel { get; set; } = BoostLevel.Medium;
    // +3, +6 and +9 dB.
    public static float BoostGain(BoostLevel level) => level switch { BoostLevel.Low => 1.413f, BoostLevel.High => 2.818f, _ => 1.995f };

    public void Normalize()
    {
        if (string.IsNullOrWhiteSpace(LastAppId)) LastAppId = null;
        if (!PausedHideChoices.Contains(PausedHideSeconds)) PausedHideSeconds = 30;
        if (!Enum.IsDefined(BoostLevel)) BoostLevel = BoostLevel.Medium;
        BoostOutputs = (BoostOutputs ?? new()).Where(o => !string.IsNullOrWhiteSpace(o)).Distinct(StringComparer.OrdinalIgnoreCase).ToList();
        IgnoredApps = (IgnoredApps ?? new()).Where(a => !string.IsNullOrWhiteSpace(a)).Distinct(StringComparer.OrdinalIgnoreCase).ToList();
    }
}
