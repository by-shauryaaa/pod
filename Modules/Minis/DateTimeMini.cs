using System;
using System.Collections.Generic;
using System.Globalization;
using System.Windows.Media;
using System.Windows.Threading;
using AgyPet.Config;
using AgyPet.Controls;
using Microsoft.Win32;

namespace AgyPet.Modules.Minis;

public sealed record DateTimeMiniOptions(
    bool ShowDate = true,
    string DateFormat = "ddd_mmm_d",
    bool ShowTime = true,
    string TimeFormat = "system",
    string Order = "date_first")
{
    public static DateTimeMiniOptions Default { get; } = new();
}

// Built-in "Fri, Oct 26  12:53pm" mini with configurable date and time formatting options (§10).
public sealed class DateTimeMini : IMiniProvider
{
    public const string Id = "datetime";
    public static readonly Color Surface = PodPalette.White;

    public static readonly MiniToggleOption ShowDateOption = new("showDate", "Show date", null, true);
    public static readonly MiniChoiceOption DateFormatOption = new("dateFormat", "Date format", null, new (string, string)[]
    {
        ("ddd_mmm_d", "Mon, Oct 26"),
        ("mmm_d", "Oct 26"),
        ("d_mmm", "26 Oct"),
        ("ddd_d", "Mon 26"),
        ("dddd", "Monday"),
        ("numeric", "Short date"),
        ("iso", "2026-10-26")
    }, "ddd_mmm_d");
    public static readonly MiniToggleOption ShowTimeOption = new("showTime", "Show time", null, true);
    public static readonly MiniChoiceOption TimeFormatOption = new("timeFormat", "Time format", null, new (string, string)[]
    {
        ("system", "Follow Windows"),
        ("12h", "12-hour (1:05pm)"),
        ("24h", "24-hour (13:05)")
    }, "system");
    public static readonly MiniChoiceOption OrderOption = new("order", "Order", null, new (string, string)[]
    {
        ("date_first", "Date then time"),
        ("time_first", "Time then date")
    }, "date_first");

    public IReadOnlyList<MiniOption> MiniOptions { get; } = new MiniOption[]
    {
        ShowDateOption,
        DateFormatOption,
        ShowTimeOption,
        TimeFormatOption,
        OrderOption
    };

    public string? ValidateMiniOptions(IReadOnlyDictionary<string, string> values)
    {
        bool showDate = values.TryGetValue("showDate", out string? sd) ? sd != "false" : true;
        bool showTime = values.TryGetValue("showTime", out string? st) ? st != "false" : true;
        if (!showDate && !showTime) return "Show at least the date or the time.";
        return null;
    }

    private readonly Func<DateTime> _now;
    private readonly bool _useTimer;
    private DispatcherTimer? _timer;
    private bool _showing;

    public DateTimeMini(Func<DateTime>? now = null, bool useTimer = true)
    {
        _now = now ?? (() => DateTime.Now);
        _useTimer = useTimer;
        SettingsService.Instance.PropertyChanged += (_, e) =>
        {
            if (e.PropertyName is nameof(SettingsService.Aod))
                MiniPresentationChanged?.Invoke(this, EventArgs.Empty);
        };
    }

    public string MiniId => Id;
    public string MiniName => "Date & time";
    public string MiniDescription => "Today's date and the current time";
    public Geometry MiniIcon => MaterialSymbols.Schedule;
    public bool DefaultEnabled => true;
    public event EventHandler? MiniPresentationChanged;

    public MiniPresentation MiniPresentation
    {
        get
        {
            var aod = SettingsService.Instance.Aod;
            var opts = new DateTimeMiniOptions(
                aod.GetToggle(Id, ShowDateOption),
                aod.GetChoice(Id, DateFormatOption),
                aod.GetToggle(Id, ShowTimeOption),
                aod.GetChoice(Id, TimeFormatOption),
                aod.GetChoice(Id, OrderOption));
            return new(true, MiniIcon, Format(_now(), CultureInfo.CurrentCulture, opts), Surface);
        }
    }

    // Whether the mini's time format ("system", "12h", "24h") shows a 24-hour clock.
    public static bool Uses24Hour(string timeFormat, CultureInfo culture) => timeFormat switch
    {
        "12h" => false,
        "24h" => true,
        _ => culture.DateTimeFormat.ShortTimePattern.Contains('H')
    };

    // The time format chosen for this mini in Settings → Always-on display.
    public static string CurrentTimeFormat => SettingsService.Instance.Aod.GetChoice(Id, TimeFormatOption);

    public static string Format(DateTime time, CultureInfo culture, DateTimeMiniOptions o)
    {
        string? dateStr = null;
        if (o.ShowDate)
        {
            dateStr = o.DateFormat switch
            {
                "mmm_d" => time.ToString("MMM d", culture),
                "d_mmm" => time.ToString("d MMM", culture),
                "ddd_d" => time.ToString("ddd d", culture),
                "dddd" => time.ToString("dddd", culture),
                "numeric" => time.ToString(culture.DateTimeFormat.ShortDatePattern, culture),
                "iso" => time.ToString("yyyy'-'MM'-'dd", CultureInfo.InvariantCulture),
                _ => time.ToString("ddd, MMM d", culture)
            };
        }

        string? timeStr = null;
        if (o.ShowTime)
        {
            timeStr = o.TimeFormat switch
            {
                "12h" => time.ToString("h':'mm", culture) + time.ToString("tt", culture).ToLower(culture),
                "24h" => time.ToString("HH':'mm", culture),
                _ => culture.DateTimeFormat.ShortTimePattern.Contains('H')
                    ? time.ToString("HH':'mm", culture)
                    : time.ToString("h':'mm", culture) + time.ToString("tt", culture).ToLower(culture)
            };
        }

        if (dateStr != null && timeStr != null)
        {
            return o.Order == "time_first" ? timeStr + "  " + dateStr : dateStr + "  " + timeStr;
        }
        return dateStr ?? timeStr ?? "";
    }

    public static string Format(DateTime time, CultureInfo culture) => Format(time, culture, DateTimeMiniOptions.Default);

    public static TimeSpan UntilNextMinute(DateTime now) =>
        TimeSpan.FromTicks(TimeSpan.TicksPerMinute - now.Ticks % TimeSpan.TicksPerMinute) + TimeSpan.FromMilliseconds(50);

    public void SetMiniShowing(bool showing)
    {
        if (_showing == showing || !_useTimer) { _showing = showing; return; }
        _showing = showing;
        if (showing)
        {
            _timer ??= CreateTimer();
            SystemEvents.TimeChanged += OnTimeChanged;
            Reschedule();
            MiniPresentationChanged?.Invoke(this, EventArgs.Empty);
        }
        else
        {
            _timer?.Stop();
            SystemEvents.TimeChanged -= OnTimeChanged;
        }
    }

    private DispatcherTimer CreateTimer()
    {
        var timer = new DispatcherTimer(DispatcherPriority.Background);
        timer.Tick += (_, _) =>
        {
            Reschedule();
            MiniPresentationChanged?.Invoke(this, EventArgs.Empty);
        };
        return timer;
    }

    private void Reschedule()
    {
        if (_timer == null) return;
        _timer.Stop();
        _timer.Interval = UntilNextMinute(_now());
        _timer.Start();
    }

    private void OnTimeChanged(object? sender, EventArgs e) =>
        _timer?.Dispatcher.BeginInvoke(() =>
        {
            if (!_showing) return;
            Reschedule();
            MiniPresentationChanged?.Invoke(this, EventArgs.Empty);
        });
}
