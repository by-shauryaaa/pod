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

    private static readonly TimeSpan ThrottleCacheFor = TimeSpan.FromSeconds(2);
    private static long _throttleCheckedAt = long.MinValue;
    private static bool _throttled;

    // For animation loops: whether to save power, re-read at most every 2 s. Reads only GetSystemPowerStatus,
    // never the WinRT battery report that DefaultRead fetches while charging.
    public static bool IsPowerThrottled()
    {
        if (Reader != DefaultRead) return ShouldThrottlePower(Reader());
        long now = Environment.TickCount64;
        if (_throttleCheckedAt != long.MinValue && now - _throttleCheckedAt < ThrottleCacheFor.TotalMilliseconds) return _throttled;
        _throttleCheckedAt = now;
        _throttled = GetSystemPowerStatus(out var s) && ThrottleFromStatus(s.ACLineStatus, s.BatteryFlag, s.SystemStatusFlag);
        return _throttled;
    }

    // The same answer as ShouldThrottlePower(DefaultRead()). ACLineStatus 1 = on AC; BatteryFlag 128 = no battery;
    // SystemStatusFlag 1 = Energy Saver on.
    internal static bool ThrottleFromStatus(byte acLineStatus, byte batteryFlag, byte systemStatusFlag) =>
        (batteryFlag & 128) == 0 && (systemStatusFlag == 1 || acLineStatus != 1);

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
