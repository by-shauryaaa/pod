namespace AgyPet.Config;

// The System mod. It isn't called SystemSettings, or "System" in AppConfigData, so it can't hide .NET's System.
public class SystemModSettings
{
    public bool Enabled { get; set; }

    public bool CapsLock { get; set; } = true;
    public bool NumLock { get; set; } = true;
    public bool Plugged { get; set; } = true;
    public bool BatteryLow { get; set; } = true;
    public bool BatterySaver { get; set; } = true;
    public bool FullyCharged { get; set; } = true;
    public bool WifiSignIn { get; set; } = true;
    public bool OpenSignInPage { get; set; }
    public bool NoInternet { get; set; } = true;
    public bool AirplaneMode { get; set; } = true;
    public bool Microphone { get; set; } = true;
    public bool Camera { get; set; } = true;
    public bool UpdateRestart { get; set; } = true;
}
