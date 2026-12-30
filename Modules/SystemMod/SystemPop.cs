using System.Windows.Media;
using AgyPet.Config;
using AgyPet.Controls;

namespace AgyPet.Modules.SystemMod;

public enum PopKind
{
    CapsOn, CapsOff, NumOn, NumOff,
    PluggedIn, Unplugged, BatteryLow, LowSaver, Saver, LastWarning, Full,
    SignIn, Online, NoInternet, PlaneOn, PlaneOff,
    Mic, Camera, MicAndCamera, Update
}

// Pop-ups about the same thing. A new one takes the place of the last.
public enum PopGroup { Caps, Num, Power, Internet, Airplane, Devices, Update }

// Something the PC just did. Name is the network's or the app's; Time is how long the battery has left, or needs to fill.
public sealed record SystemPop(PopKind Kind, string Name = "", int Percent = 0, TimeSpan? Time = null, bool Charging = false, bool IsWlan = true)
{
    public PopSpec Spec => PopSpec.For(Kind);

    // The words of the full card.
    public (string Title, string Detail) Words(bool hideNetwork, bool hideApp)
    {
        string network = !hideNetwork && !string.IsNullOrWhiteSpace(Name) ? Name : IsWlan ? "Wi-Fi" : "Network";
        string app = !hideApp && !string.IsNullOrWhiteSpace(Name) ? Name : "An app";
        string left = Time is { } t ? Hours(t) + " left" : $"{Percent}% left";
        return Kind switch
        {
            PopKind.CapsOn => ("Caps Lock", "On"),
            PopKind.CapsOff => ("Caps Lock", "Off"),
            PopKind.NumOn => ("Num Lock", "On"),
            PopKind.NumOff => ("Num Lock", "Off"),
            PopKind.PluggedIn => ("Plugged in", Time is { } full ? Hours(full) + " to full" : Charging ? "Charging" : $"{Percent}% charged"),
            PopKind.Unplugged => ("On battery", left),
            PopKind.BatteryLow => ("Battery low", left),
            PopKind.LowSaver => ("Battery low", "Saver is on"),
            PopKind.Saver => ("Battery saver", "On"),
            PopKind.LastWarning => ("Plug in soon", left),
            PopKind.Full => ("Fully charged", "You can unplug"),
            PopKind.SignIn => (network, "Click to sign in"),
            PopKind.Online => ("Connected", network),
            PopKind.NoInternet => ("No internet", network),
            PopKind.PlaneOn => ("Airplane mode", "On"),
            PopKind.PlaneOff => ("Airplane mode", "Off"),
            PopKind.Mic => (app, "Using your mic"),
            PopKind.Camera => (app, "Using your camera"),
            PopKind.MicAndCamera => (app, "Mic and camera"),
            _ => ("Update ready", "Restart to finish")
        };
    }

    // "38 min", "5 h 10 min"
    private static string Hours(TimeSpan time)
    {
        int minutes = Math.Max(1, (int)Math.Round(time.TotalMinutes));
        return minutes < 60 ? $"{minutes} min" : minutes % 60 == 0 ? $"{minutes / 60} h" : $"{minutes / 60} h {minutes % 60} min";
    }
}

// What's fixed for each kind. Rank: 0 goes first. Lasts: kept however long it has to wait. Full: the open card's width.
public readonly record struct PopSpec(PopGroup Group, int Rank, int StayMs, double Full, Color Card, Color Fill, string Link, bool Lasts = false)
{
    public static readonly Color PaleGreen = Color.FromRgb(0x8F, 0xEF, 0xAF);
    private const string PowerPage = "ms-settings:powersleep", NetworkList = "ms-availablenetworks:";
    private const int Brief = 1400, Usual = 2800;

    public bool IsKey => Group is PopGroup.Caps or PopGroup.Num;
    public bool IsBattery => Group == PopGroup.Power;

    public static PopSpec For(PopKind kind) => kind switch
    {
        PopKind.CapsOn or PopKind.CapsOff => new(PopGroup.Caps, 0, Brief, 150, PodPalette.White, default, ""),
        PopKind.NumOn or PopKind.NumOff => new(PopGroup.Num, 0, Brief, 150, PodPalette.White, default, ""),
        PopKind.PluggedIn => new(PopGroup.Power, 4, Usual, 182, PodPalette.White, PodPalette.Green, PowerPage),
        PopKind.Unplugged => new(PopGroup.Power, 4, Usual, 160, PodPalette.White, PaleGreen, PowerPage),
        PopKind.BatteryLow => new(PopGroup.Power, 2, Usual, 160, PodPalette.White, PodPalette.Orange, PowerPage),
        PopKind.LowSaver => new(PopGroup.Power, 2, Usual, 182, PodPalette.White, PodPalette.Orange, PowerPage),
        PopKind.Saver => new(PopGroup.Power, 4, Usual, 182, PodPalette.White, PaleGreen, PowerPage),
        PopKind.LastWarning => new(PopGroup.Power, 1, 4000, 160, PodPalette.White, PodPalette.Red, PowerPage, Lasts: true),
        PopKind.Full => new(PopGroup.Power, 5, Usual, 160, PodPalette.White, PodPalette.Green, PowerPage),
        PopKind.SignIn => new(PopGroup.Internet, 1, 6000, 200, PodPalette.Canary, default, "", Lasts: true),
        PopKind.Online => new(PopGroup.Internet, 4, Usual, 160, PodPalette.Green, default, NetworkList),
        PopKind.NoInternet => new(PopGroup.Internet, 2, Usual, 160, PodPalette.Red, default, NetworkList),
        PopKind.PlaneOn or PopKind.PlaneOff => new(PopGroup.Airplane, 4, Usual, 160, PodPalette.White, default, "ms-settings:network-airplanemode"),
        PopKind.Mic => new(PopGroup.Devices, 3, Usual, 166, PodPalette.White, default, "ms-settings:privacy-microphone"),
        PopKind.Camera => new(PopGroup.Devices, 3, Usual, 184, PodPalette.White, default, "ms-settings:privacy-webcam"),
        PopKind.MicAndCamera => new(PopGroup.Devices, 3, Usual, 180, PodPalette.White, default, "ms-settings:privacy-microphone"),
        _ => new(PopGroup.Update, 5, Usual, 160, PodPalette.Canary, default, "ms-settings:windowsupdate", Lasts: true)
    };

    // Whether the switch for this kind is on.
    public static bool IsWanted(PopKind kind, SystemModSettings s) => kind switch
    {
        PopKind.CapsOn or PopKind.CapsOff => s.CapsLock,
        PopKind.NumOn or PopKind.NumOff => s.NumLock,
        PopKind.PluggedIn or PopKind.Unplugged => s.Plugged,
        PopKind.BatteryLow or PopKind.LastWarning => s.BatteryLow,
        PopKind.LowSaver => s.BatteryLow || s.BatterySaver,
        PopKind.Saver => s.BatterySaver,
        PopKind.Full => s.FullyCharged,
        PopKind.SignIn or PopKind.Online => s.WifiSignIn,
        PopKind.NoInternet => s.NoInternet,
        PopKind.PlaneOn or PopKind.PlaneOff => s.AirplaneMode,
        PopKind.Mic => s.Microphone,
        PopKind.Camera => s.Camera,
        PopKind.MicAndCamera => s.Microphone && s.Camera,
        _ => s.UpdateRestart
    };
}
