using System;
using System.Text.Json.Serialization;

namespace AgyPet.Config;

public enum SnowSchedule { Off, December, Always }

public enum SnowCoverage { WholeScreen, AroundPod }

// Settings → Festive → Snow (docs/snow-plan.md).
public class SnowSettings
{
    public static readonly string[] IntensityNames = { "Flurries", "Light", "Steady", "Heavy", "Blizzard" };
    public static readonly string[] SpeedNames = { "Floaty", "Slow", "Normal", "Brisk", "Fast" };

    // Flakes per second for each DIP of width; Steady is about 12 a second across a 1920-wide screen.
    private static readonly double[] IntensityDensity = { .0022, .0041, .0063, .0107, .0183 };
    private static readonly double[] SpeedFactors = { .45, .7, 1.0, 1.4, 2.0 };

    [JsonConverter(typeof(JsonStringEnumConverter<SnowSchedule>))]
    public SnowSchedule Schedule { get; set; } = SnowSchedule.December;
    public int Intensity { get; set; } = 2;
    public int Speed { get; set; } = 2;
    [JsonConverter(typeof(JsonStringEnumConverter<SnowCoverage>))]
    public SnowCoverage Coverage { get; set; } = SnowCoverage.WholeScreen;
    public bool SettleOnPod { get; set; } = true;
    public bool SettleOnTaskbar { get; set; } = true;
    // Frost creeps over the pod the longer it's up, then icicles grow under it.
    public bool FrostPod { get; set; } = true;
    // Pause new snow and fade out while on battery or Energy Saver.
    public bool OnBattery { get; set; } = false;

    public double Density => IntensityDensity[Math.Clamp(Intensity, 0, IntensityDensity.Length - 1)];
    public double SpeedFactor => SpeedFactors[Math.Clamp(Speed, 0, SpeedFactors.Length - 1)];

    // The festive season: 1 December to 6 January (Twelfth Night), in local time.
    public static bool IsSeason(DateTime local) => local.Month == 12 || (local.Month == 1 && local.Day <= 6);

    public bool IsOnAt(DateTime local) => Schedule switch
    {
        SnowSchedule.Always => true,
        SnowSchedule.December => IsSeason(local),
        _ => false
    };

    public void Normalize()
    {
        if (!Enum.IsDefined(Schedule)) Schedule = SnowSchedule.December;
        if (!Enum.IsDefined(Coverage)) Coverage = SnowCoverage.WholeScreen;
        Intensity = Math.Clamp(Intensity, 0, IntensityNames.Length - 1);
        Speed = Math.Clamp(Speed, 0, SpeedNames.Length - 1);
    }
}
