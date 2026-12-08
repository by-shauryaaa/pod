using System;
using System.Runtime.InteropServices;

namespace AgyPet.Native;

public sealed record BatteryReading(bool HasBattery, int Percent, bool Charging, bool OnAc, TimeSpan? Remaining, TimeSpan? ToFull, bool EnergySaver = false);

public static class BatteryStatus
{
    [StructLayout(LayoutKind.Sequential)]
    private struct SYSTEM_POWER_STATUS
    {
        public byte ACLineStatus;
        public byte BatteryFlag;
        public byte BatteryLifePercent;
        public byte SystemStatusFlag;
        public int BatteryLifeTime;
        public int BatteryFullLifeTime;
    }

    [DllImport("kernel32.dll", SetLastError = true)]
    private static extern bool GetSystemPowerStatus(out SYSTEM_POWER_STATUS lpSystemPowerStatus);

    public static Func<BatteryReading> Reader { get; set; } = DefaultRead;

    public static BatteryReading Read() => Reader();

    public static bool HasBattery => Read().HasBattery;

    public static bool ShouldThrottlePower(BatteryReading reading) =>
        reading.EnergySaver || (reading.HasBattery && !reading.OnAc);

    public static BatteryReading DefaultRead()
    {
        if (!GetSystemPowerStatus(out var status))
            return new BatteryReading(false, 0, false, false, null, null);

        // BatteryFlag & 128: No system battery (§11.2)
        if ((status.BatteryFlag & 128) != 0)
            return new BatteryReading(false, 0, false, false, null, null);

        bool onAc = status.ACLineStatus == 1;
        bool charging = (status.BatteryFlag & 8) != 0;
        bool energySaver = status.SystemStatusFlag == 1;
        int percent = status.BatteryLifePercent == 255 ? -1 : status.BatteryLifePercent;

        TimeSpan? remaining = null;
        if (!onAc && !charging && status.BatteryLifeTime != -1 && (uint)status.BatteryLifeTime != 0xFFFFFFFF)
        {
            remaining = TimeSpan.FromSeconds(status.BatteryLifeTime);
        }

        TimeSpan? toFull = null;
        if (charging)
        {
            try
            {
                var report = Windows.Devices.Power.Battery.AggregateBattery.GetReport();
                if (report.ChargeRateInMilliwatts is int rate && rate > 0 &&
                    report.FullChargeCapacityInMilliwattHours is int full &&
                    report.RemainingCapacityInMilliwattHours is int rem &&
                    full > rem)
                {
                    double hours = (double)(full - rem) / rate;
                    if (hours >= 0 && hours <= 24)
                    {
                        toFull = TimeSpan.FromHours(hours);
                    }
                }
            }
            catch
            {
                // WinRT battery report unavailable or failed.
            }
        }

        return new BatteryReading(true, percent, charging, onAc, remaining, toFull, energySaver);
    }
}
