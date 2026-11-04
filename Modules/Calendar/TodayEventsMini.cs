using System;
using System.Collections.Generic;
using System.Globalization;
using System.Windows;
using System.Windows.Media;
using System.Windows.Threading;
using AgyPet.Config;
using AgyPet.Controls;
using AgyPet.Modules.Minis;
using Microsoft.Win32;

namespace AgyPet.Modules.Calendar;

public sealed class TodayEventsMini : IMiniProvider
{
    public const string Id = "calendar.today";

    private readonly CalendarModule _module;
    private DispatcherTimer? _timer;
    private bool _showing;
    private string _lastSignature = "";
    private TodayEventsModel _model;
    private TodayEventsView? _activeView;

    public TodayEventsMini(CalendarModule module)
    {
        _module = module;
        _model = ComputeModel();
        _lastSignature = _model.Signature;
    }

    public string MiniId => Id;
    public string MiniName => "Today's events";
    public string MiniDescription => "Today's events at a glance; join meetings from the list";
    public Geometry MiniIcon => MaterialSymbols.EventNote;
    public bool DefaultEnabled => false;
    public bool IsExpandable => true;

    public event EventHandler? MiniPresentationChanged;

    public MiniPresentation MiniPresentation
    {
        get
        {
            if (!_module.IsTodayEventsMiniVisible()) return MiniPresentation.Hidden;
            return new MiniPresentation(true, MiniIcon, _model.Header, PodVisualSpec.White, _model.Secondary);
        }
    }

    public TodayEventsModel CurrentModel => _model;

    public TodayEventsModel ComputeModel()
    {
        var now = _module.CurrentNow;
        var zone = _module.Services.Zone();
        var culture = _module.Services.Culture();
        var settings = SettingsService.Instance.Calendar;
        var events = _module.TodayEvents(now);
        return TodayEventsRules.Build(events, now, zone, settings, _module.CalendarOfEvent, _module.IsPrivacy, culture, _module.IsTodayMiniDemo);
    }

    public void Refresh()
    {
        var model = ComputeModel();
        _model = model;
        _activeView?.Apply(model);
        if (model.Signature != _lastSignature)
        {
            _lastSignature = model.Signature;
            MiniPresentationChanged?.Invoke(this, EventArgs.Empty);
        }
    }

    public FrameworkElement? CreateExpandedView()
    {
        var view = new TodayEventsView(
            key => _module.More(key),
            key => _module.Join(key),
            () => _module.OpenCalendarDay());
        view.Apply(_model);
        _activeView = view;
        return view;
    }

    public void ApplyExpanded(FrameworkElement view)
    {
        if (view is TodayEventsView todayView)
        {
            _activeView = todayView;
            todayView.Apply(_model);
        }
    }

    public void SetMiniShowing(bool showing)
    {
        if (_showing == showing) return;
        _showing = showing;
        if (showing)
        {
            _timer ??= CreateTimer();
            if (_module.Services.UseSystemEvents) SystemEvents.TimeChanged += OnTimeChanged;
            Reschedule();
            Refresh();
        }
        else
        {
            _timer?.Stop();
            if (_module.Services.UseSystemEvents) SystemEvents.TimeChanged -= OnTimeChanged;
        }
    }

    private DispatcherTimer CreateTimer()
    {
        var timer = new DispatcherTimer(DispatcherPriority.Background);
        timer.Tick += (_, _) =>
        {
            Reschedule();
            Refresh();
        };
        return timer;
    }

    private void Reschedule()
    {
        if (_timer == null) return;
        var nowLocal = TimeZoneInfo.ConvertTime(_module.CurrentNow, _module.Services.Zone()).DateTime;
        _timer.Interval = DateTimeMini.UntilNextMinute(nowLocal);
        if (!_timer.IsEnabled) _timer.Start();
    }

    private void OnTimeChanged(object? sender, EventArgs e) => Reschedule();
}
