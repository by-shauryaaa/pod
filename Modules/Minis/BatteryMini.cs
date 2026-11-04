using System;
using System.Collections.Generic;
using System.Diagnostics;
using System.Linq;
using System.Windows.Media;
using System.Windows.Threading;
using AgyPet.Config;
using AgyPet.Controls;
using AgyPet.Native;
using Microsoft.Win32;

namespace AgyPet.Modules.Minis;

// Built-in battery mini: percentage and time remaining on AOD (§11).
public sealed class BatteryMini : IMiniProvider
{
    public const string Id = "battery";

    public static readonly MiniToggleOption ShowTimeOption = new("showTime", "Show time remaining", null, true);
    public static readonly MiniToggleOption HideWhenFullOption = new("hideWhenFull", "Hide when plugged in and full", null, false);

    public IReadOnlyList<MiniOption> MiniOptions { get; } = new MiniOption[]
    {
        ShowTimeOption,
        HideWhenFullOption
    };

    private readonly Func<BatteryReading> _reader;
    private readonly bool _useTimer;
    private readonly Queue<TimeSpan> _toFullHistory = new(3);
    private TimeSpan? _smoothedToFull;
    private DispatcherTimer? _timer;
    private bool _showing;
    private MiniPresentation _lastPresentation = MiniPresentation.Hidden;
    private BatteryReading? _currentReading;

    public BatteryMini(Func<BatteryReading>? reader = null, bool useTimer = true)
    {
        _reader = reader ?? (() => BatteryStatus.Read());
        _useTimer = useTimer;

        SettingsService.Instance.PropertyChanged += (_, e) =>
        {
            if (e.PropertyName is nameof(SettingsService.Aod))
                Update();
        };
    }

    public string MiniId => Id;
    public string MiniName => "Battery";
    public string MiniDescription => "Battery level and time remaining";
    public Geometry MiniIcon => MaterialSymbols.BatteryFull;
    public bool DefaultEnabled => false;

    public event EventHandler? MiniPresentationChanged;

    public MiniPresentation MiniPresentation
    {
        get
        {
            if (_currentReading == null) Update();
            return ComputePresentation(_currentReading ?? _reader(), SettingsService.Instance.Aod);
        }
    }

    public MiniPresentation UpdateReading(BatteryReading reading)
    {
        _currentReading = reading;
        if (reading.Charging && reading.ToFull is TimeSpan tf)
        {
            if (_toFullHistory.Count >= 3) _toFullHistory.Dequeue();
            _toFullHistory.Enqueue(tf);
            _smoothedToFull = TimeSpan.FromTicks((long)_toFullHistory.Average(t => t.Ticks));
        }
        else
        {
            _toFullHistory.Clear();
            _smoothedToFull = null;
        }

        var next = ComputePresentation(reading, SettingsService.Instance.Aod);
        if (_lastPresentation != next)
        {
            _lastPresentation = next;
            MiniPresentationChanged?.Invoke(this, EventArgs.Empty);
        }
        return next;
    }

    public void Update()
    {
        UpdateReading(_reader());
    }

    private MiniPresentation ComputePresentation(BatteryReading reading, AodSettings settings)
    {
        if (!reading.HasBattery) return MiniPresentation.Hidden;

        bool showTime = settings.GetToggle(Id, ShowTimeOption);
        bool hideWhenFull = settings.GetToggle(Id, HideWhenFullOption);

        if (hideWhenFull && reading.OnAc && reading.Percent >= 98)
            return MiniPresentation.Hidden;

        string primary = reading.Percent >= 0 ? $"{reading.Percent}%" : "";
        string? secondary = null;

        if (showTime)
        {
            if (reading.OnAc)
            {
                if (reading.Charging)
                {
                    if (_smoothedToFull is TimeSpan sToFull)
                        secondary = $"{FormatDuration(sToFull)} to full";
                    else
                        secondary = "Charging";
                }
                else
                {
                    secondary = "Plugged in";
                }
            }
            else
            {
                if (reading.Remaining is TimeSpan rem)
                    secondary = $"{FormatDuration(rem)} left";
            }
        }

        Color surface = Colors.White;
        if (reading.Charging)
            surface = PodVisualSpec.Malachite;
        else if (!reading.OnAc && reading.Percent <= 20)
            surface = PodVisualSpec.Canary;

        var icon = IconFor(reading);
        return new MiniPresentation(true, icon, primary, surface, secondary);
    }

    public static string FormatDuration(TimeSpan d)
    {
        int totalMinutes = (int)Math.Floor(d.TotalMinutes);
        if (totalMinutes < 1) return "<1 min";
        if (totalMinutes < 60) return $"{totalMinutes} min";
        int h = totalMinutes / 60;
        int m = totalMinutes % 60;
        return m == 0 ? $"{h} h" : $"{h} h {m} min";
    }

    public static Geometry IconFor(BatteryReading reading)
    {
        if (!reading.HasBattery || reading.Percent < 0) return MaterialSymbols.BatteryUnknown;
        if (reading.Charging) return MaterialSymbols.BatteryChargingFull;
        if (!reading.OnAc && reading.Percent <= 10) return MaterialSymbols.BatteryAlert;
        if (reading.Percent >= 98) return MaterialSymbols.BatteryFull;
        int bar = Math.Clamp((int)(reading.Percent / (100.0 / 7.0)), 0, 6);
        return bar switch
        {
            0 => MaterialSymbols.Battery0Bar,
            1 => MaterialSymbols.Battery1Bar,
            2 => MaterialSymbols.Battery2Bar,
            3 => MaterialSymbols.Battery3Bar,
            4 => MaterialSymbols.Battery4Bar,
            5 => MaterialSymbols.Battery5Bar,
            _ => MaterialSymbols.Battery6Bar,
        };
    }

    public void OnMiniClicked()
    {
        try
        {
            Process.Start(new ProcessStartInfo("ms-settings:batterysaver") { UseShellExecute = true });
        }
        catch { }
    }

    public void SetMiniShowing(bool showing)
    {
        if (_showing == showing || !_useTimer) { _showing = showing; return; }
        _showing = showing;
        if (showing)
        {
            _timer ??= CreateTimer();
            _timer.Start();
            SystemEvents.PowerModeChanged += OnPowerModeChanged;
            try { Windows.Devices.Power.Battery.AggregateBattery.ReportUpdated += OnReportUpdated; } catch { }
            Update();
        }
        else
        {
            _timer?.Stop();
            SystemEvents.PowerModeChanged -= OnPowerModeChanged;
            try { Windows.Devices.Power.Battery.AggregateBattery.ReportUpdated -= OnReportUpdated; } catch { }
        }
    }

    private void OnPowerModeChanged(object? sender, PowerModeChangedEventArgs e)
    {
        if (e.Mode == PowerModes.StatusChange)
            App.Current?.Dispatcher?.BeginInvoke(Update);
    }

    private void OnReportUpdated(object? sender, object? args)
    {
        App.Current?.Dispatcher?.BeginInvoke(Update);
    }

    private DispatcherTimer CreateTimer()
    {
        var timer = new DispatcherTimer(DispatcherPriority.Background)
        {
            Interval = TimeSpan.FromSeconds(60)
        };
        timer.Tick += (_, _) => Update();
        return timer;
    }
}
