using System;
using System.Text.Json.Serialization;
using AgyPet.Controls.Festive;

namespace AgyPet.Config;

public enum FestiveSchedule { Off, ChristmasWeek, Always }

// Settings → Festive → Ultra Festive (docs/ultra-festive-plan.md).
public class FestiveSettings
{
    [JsonConverter(typeof(JsonStringEnumConverter<FestiveSchedule>))]
    public FestiveSchedule Schedule { get; set; } = FestiveSchedule.ChristmasWeek;
    public bool Lights { get; set; } = true;
    public bool Snowman { get; set; } = true;
    public bool Santa { get; set; } = true;
    // The lights come on for a Christmas song on any day of the year, whatever the schedule.
    public bool LightsForSongs { get; set; } = true;

    public bool IsOnAt(DateTime local) => Schedule switch
    {
        FestiveSchedule.Always => true,
        FestiveSchedule.ChristmasWeek => FestiveRules.IsSeason(local),
        _ => false
    };

    public void Normalize()
    {
        if (!Enum.IsDefined(Schedule)) Schedule = FestiveSchedule.ChristmasWeek;
    }
}
