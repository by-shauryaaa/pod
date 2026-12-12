using System;

namespace AgyPet.Controls.Festive;

// Calendar schedule for Avengers: Doomsday (all day Dec 17) and rare Dune/Doomsday cameos (~once every 3 hours, Dec 17-31).
public static class CinemaRules
{
    public const double CameoMinutes = 3.5;

    public static bool IsDoomsdayDay(DateTime local) => local.Month == 12 && local.Day == 17;

    // Rare cameos from Dec 17 through Dec 31 (except Dec 17 which is all-day Doomsday, and the final 5 min before midnight on Dec 31).
    public static CinemaTheme CameoAt(DateTime local)
    {
        if (local.Month != 12 || local.Day < 18) return CinemaTheme.None;
        if (local.Day == 31 && local.Hour == 23 && local.Minute >= 55) return CinemaTheme.None;

        int block = local.Hour / 3; // 0..7 (8 three-hour windows per day)
        int startHour = block * 3;
        int offsetMinutes = 12 + ((local.Day * 29 + block * 53) % 140); // deterministic minute within the 3h window
        var start = new DateTime(local.Year, 12, local.Day, startHour, 0, 0, local.Kind).AddMinutes(offsetMinutes);
        if (local.Day == 24 && start.Minute < 2) start = start.AddMinutes(3);
        if (local.Day == 24 && start.Minute >= 56) start = start.AddMinutes(-5);
        var end = start.AddMinutes(CameoMinutes);

        if (local < start || local >= end) return CinemaTheme.None;
        return ((local.Day + block) & 1) == 0 ? CinemaTheme.Doomsday : CinemaTheme.Dune;
    }
}
