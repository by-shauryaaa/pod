namespace AgyPet.Config;

// What was on when Files was switched off, so switching it on again brings the same back. Everything else is kept by the two themselves.
public sealed class FilesSettings
{
    public bool HadDownloads { get; set; } = true;
    public bool HadScreenshots { get; set; } = true;
}
