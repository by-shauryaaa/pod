using System;
using System.Text.Json.Serialization;
using System.Windows.Media;

namespace AgyPet.Config;

public enum EdgeLightMode { Off, WithCamera, Always }

// Settings → Edge light: a soft light around the screen's edges for video calls (docs/edge-light-plan.md).
public class EdgeLightSettings
{
    public static readonly string[] BrightnessNames = { "Dim", "Soft", "Medium", "Bright", "Max" };
    public static readonly string[] WarmthNames = { "Candle", "Warm", "Soft", "White", "Cool" };
    public static readonly string[] WidthNames = { "Slim", "Medium", "Wide", "Wider", "Widest" };

    private static readonly double[] BrightnessOpacity = { .45, .6, .75, .9, 1.0 };
    private static readonly int[] WarmthKelvin = { 2700, 3500, 4500, 6500, 8000 };
    // The band (glow included) as a share of the display's shorter side.
    private static readonly double[] WidthFraction = { .07, .1, .14, .19, .25 };

    [JsonConverter(typeof(JsonStringEnumConverter<EdgeLightMode>))]
    public EdgeLightMode Mode { get; set; } = EdgeLightMode.Off;
    public int Brightness { get; set; } = 3;
    public int Warmth { get; set; } = 3;
    public int Width { get; set; } = 1;
    public bool DodgePointer { get; set; } = true;

    public double Opacity => BrightnessOpacity[Math.Clamp(Brightness, 0, BrightnessOpacity.Length - 1)];
    public int Kelvin => WarmthKelvin[Math.Clamp(Warmth, 0, WarmthKelvin.Length - 1)];
    public Color Color => KelvinToColor(Kelvin);

    public double BandFor(double width, double height) =>
        Math.Round(Math.Min(width, height) * WidthFraction[Math.Clamp(Width, 0, WidthFraction.Length - 1)]);

    // Black-body colour for a temperature (Tanner Helland's fit), close enough for a light.
    public static Color KelvinToColor(double kelvin)
    {
        double t = Math.Clamp(kelvin, 1000, 40000) / 100;
        double r = t <= 66 ? 255 : 329.698727446 * Math.Pow(t - 60, -0.1332047592);
        double g = t <= 66 ? 99.4708025861 * Math.Log(t) - 161.1195681661 : 288.1221695283 * Math.Pow(t - 60, -0.0755148492);
        double b = t >= 66 ? 255 : t <= 19 ? 0 : 138.5177312231 * Math.Log(t - 10) - 305.0447927307;
        static byte C(double v) => (byte)Math.Round(Math.Clamp(v, 0, 255));
        return Color.FromRgb(C(r), C(g), C(b));
    }

    public void Normalize()
    {
        if (!Enum.IsDefined(Mode)) Mode = EdgeLightMode.Off;
        Brightness = Math.Clamp(Brightness, 0, BrightnessNames.Length - 1);
        Warmth = Math.Clamp(Warmth, 0, WarmthNames.Length - 1);
        Width = Math.Clamp(Width, 0, WidthNames.Length - 1);
    }
}
