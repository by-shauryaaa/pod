namespace AgyPet.Config;

public sealed class DownloadsSettings
{
    public bool Enabled { get; set; }
    public bool ShowFinished { get; set; } = true;
    public bool NotificationsEnabled { get; set; }
}
