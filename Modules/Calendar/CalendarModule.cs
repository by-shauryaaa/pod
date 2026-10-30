using System;
using System.Collections.Generic;
using System.ComponentModel;
using System.Diagnostics;
using System.Globalization;
using System.Linq;
using System.Net.Http;
using System.Net.NetworkInformation;
using System.Runtime.CompilerServices;
using System.Threading;
using System.Threading.Tasks;
using System.Windows;
using System.Windows.Media;
using System.Windows.Threading;
using AgyPet.Config;
using AgyPet.Controls;
using AgyPet.Modules.Calendar.Google;
using AgyPet.Modules.Minis;
using AgyPet.Notifications;
using AgyPet.Security;
using AgyPet.Utils;
using Microsoft.Win32;

namespace AgyPet.Modules.Calendar;

// Replaceable dependencies, so tests can run the module against fakes.
public sealed class CalendarServices
{
    public static readonly HttpClient SharedHttp = CreateHttp();

    public ISecretStore Secrets { get; init; } = CredentialManagerStore.Instance;
    public HttpClient Http { get; init; } = SharedHttp;
    public Func<DateTimeOffset> Now { get; init; } = () => DateTimeOffset.UtcNow;
    public Func<TimeZoneInfo> Zone { get; init; } = () => TimeZoneInfo.Local;
    // A fresh culture picks up the user's current 12/24-hour override.
    public Func<CultureInfo> Culture { get; init; } = () => new CultureInfo(CultureInfo.CurrentCulture.Name, useUserOverride: true);
    public Func<IUserActivity> Activity { get; init; } = () => UserActivity.Instance;
    public string CacheDirectory { get; init; } = CalendarCache.DefaultDirectory;
    public Action<Uri> OpenUri { get; init; } = uri => Process.Start(new ProcessStartInfo(uri.AbsoluteUri) { UseShellExecute = true });
    public Action<string, string, string, bool, DateTimeOffset> ShowReminder { get; init; } = ToastNotificationService.ShowCalendarReminder;
    public Action<string> RemoveReminder { get; init; } = ToastNotificationService.RemoveCalendarReminder;
    public Action<CalendarEvent, string, Action?> ShowDetails { get; init; } = ShowDetailsWindow;
    public bool UseSystemEvents { get; init; } = true;

    private static HttpClient CreateHttp()
    {
        var http = new HttpClient { Timeout = TimeSpan.FromSeconds(30) };
        http.DefaultRequestHeaders.UserAgent.ParseAdd("agPod/1.0");
        return http;
    }

    private static void ShowDetailsWindow(CalendarEvent e, string calendarName, Action? join)
    {
        var window = new Views.EventDetailsWindow(e, calendarName, TimeZoneInfo.Local, CultureInfo.CurrentCulture, join);
        window.Show();
        window.Activate();
    }
}

public enum CalendarDemoKind
{
    Upcoming,
    StartingNow,
    InPersonExpanded,
    EndingSoon,
    MeetingExpanded,
    LongEventMini,
    Birthday,
    Privacy,
    Overlap,
    TodayMini
}

// The Calendar module: shows the next relevant Google Calendar event as an M-width card.
public sealed partial class CalendarModule : IPodCardModule, IModuleLifecycle, IPodModuleAccess, IMiniSource
{
    public const string ModuleId = "calendar";
    public static readonly Color CardSurface = Color.FromRgb(0xED, 0xED, 0xED);
    private const int PrivacyHotkeyId = 0xCA1;
    private static readonly TimeSpan SyncInterval = TimeSpan.FromMinutes(5);
    private static readonly TimeSpan ListRefreshInterval = TimeSpan.FromHours(6);
    private static readonly TimeSpan[] Backoff = { TimeSpan.FromMinutes(1), TimeSpan.FromMinutes(2), TimeSpan.FromMinutes(5), TimeSpan.FromMinutes(15) };
    private static readonly TimeSpan PreReminderRefresh = TimeSpan.FromMinutes(2);
    private static readonly TimeSpan StatusDuration = TimeSpan.FromSeconds(4);

    private CalendarSyncService _sync;
    private CalendarCache _cache;
    private readonly TodayEventsMini _todayMini;
    private CalendarCacheData _data = new();
    private DispatcherTimer? _timer;
    private bool _started;
    private bool _active;
    private PhaseResult? _result;
    private bool _hovered;
    private IReadOnlyList<PhaseItem> _hoverEvents = Array.Empty<PhaseItem>();
    private bool _pinned;
    private string? _autoExpandKey;
    private DateTimeOffset _autoExpandUntil;
    private bool _autoExpandEntered;
    private string? _statusText;
    private DateTimeOffset _statusUntil;
    private CancellationTokenSource? _syncCts;
    private DateTimeOffset _nextSyncUtc = DateTimeOffset.MinValue;
    private DateTimeOffset _lastListRefreshUtc = DateTimeOffset.MinValue;
    private int _failures;
    private string _registeredHotkey = "";
    private string _selectionSignature = "";
    private List<CalendarEvent>? _demoEvents;
    private bool _demoPrivacy;
    private bool _demoWholeDuration;
    private bool _todayMiniDemo;
    private DateTimeOffset? _demoNow;

    public IReadOnlyList<IMiniProvider> Minis { get; }
    public TodayEventsMini TodayMini => _todayMini;

    public CalendarModule(CalendarServices? services = null)
    {
        Services = services ?? new CalendarServices();
        _sync = new CalendarSyncService(Services.Secrets, Services.Http, () => _demoNow ?? Services.Now());
        _cache = new CalendarCache(Services.CacheDirectory);
        _todayMini = new TodayEventsMini(this);
        Minis = new IMiniProvider[] { _todayMini };
        PresentationChanged += (_, _) => _todayMini.Refresh();
        StatusChanged += (_, _) => _todayMini.Refresh();
    }

    public CalendarServices Services { get; private set; }

    // Tests swap in fakes before Start.
    public void UseServices(CalendarServices services)
    {
        Services = services;
        _sync = new CalendarSyncService(services.Secrets, services.Http, () => _demoNow ?? services.Now());
        _cache = new CalendarCache(services.CacheDirectory);
    }

    public string Id => ModuleId;
    public string Name => "Calendar";
    public string Description => "Your current and upcoming Google Calendar events";
    public bool HasSettings => true;
    public NormalPodSize NormalSize => NormalPodSize.Medium;

    public bool IsEnabled
    {
        get => SettingsService.Instance.CalendarEnabled;
        set => SettingsService.Instance.CalendarEnabled = value;
    }

    public event PropertyChangedEventHandler? PropertyChanged;
    public event EventHandler? PresentationChanged;
    // Sync/account status for the settings page.
    public event EventHandler? StatusChanged;

    public DateTimeOffset? LastSyncUtc { get; private set; }
    public SyncProblem LastProblem { get; private set; }
    public bool IsSyncing { get; private set; }
    public bool HotkeyFailed { get; private set; }
    public bool IsActive => _active;
    public PhaseResult? CurrentResult => _result;
    public bool IsDemo => _demoEvents != null;
    public bool HasClient => _sync.HasClient;
    public string? ClientId => OAuthClientStore.Load(Services.Secrets)?.ClientId;

    private static CalendarSettings Settings => SettingsService.Instance.Calendar;
    private bool Privacy => PodPrivacy.IsOn || _demoPrivacy;

    #region Lifecycle

    public void Start()
    {
        if (_started) return;
        _started = true;
        SettingsService.Instance.PropertyChanged += OnSettingsChanged;
        ToastNotificationService.CalendarToastActivated += OnToastActivated;
        if (Services.UseSystemEvents)
        {
            SystemEvents.TimeChanged += OnClockChanged;
            SystemEvents.UserPreferenceChanged += OnUserPreferenceChanged;
            SystemEvents.PowerModeChanged += OnPowerModeChanged;
            NetworkChange.NetworkAvailabilityChanged += OnNetworkChanged;
            if (Services.Activity() is UserActivity activity) activity.SessionChanged += OnSessionChanged;
        }
        if (IsEnabled) Activate();
    }

    public void Stop()
    {
        if (!_started) return;
        Deactivate();
        _started = false;
        SettingsService.Instance.PropertyChanged -= OnSettingsChanged;
        ToastNotificationService.CalendarToastActivated -= OnToastActivated;
        if (Services.UseSystemEvents)
        {
            SystemEvents.TimeChanged -= OnClockChanged;
            SystemEvents.UserPreferenceChanged -= OnUserPreferenceChanged;
            SystemEvents.PowerModeChanged -= OnPowerModeChanged;
            NetworkChange.NetworkAvailabilityChanged -= OnNetworkChanged;
            if (Services.Activity() is UserActivity activity) activity.SessionChanged -= OnSessionChanged;
        }
    }

    private void Activate()
    {
        if (_active) return;
        _active = true;
        _data = _cache.Load();
        _selectionSignature = SelectionSignature();
        _nextSyncUtc = Services.Now();
        RegisterHotkey();
        _timer ??= CreateTimer();
        Evaluate();
    }

    private void Deactivate()
    {
        if (!_active) return;
        _active = false;
        _timer?.Stop();
        _syncCts?.Cancel();
        GlobalHotkeys.Unregister(PrivacyHotkeyId);
        _registeredHotkey = "";
        _hovered = _pinned = false;
        _hoverEvents = Array.Empty<PhaseItem>();
        _autoExpandKey = null;
        _result = _demoEvents != null ? _result : null;
        if (_demoEvents == null) RaisePresentation();
    }

    private DispatcherTimer CreateTimer()
    {
        var timer = new DispatcherTimer();
        timer.Tick += (s, e) => Evaluate();
        return timer;
    }

    private void OnSettingsChanged(object? sender, PropertyChangedEventArgs e)
    {
        if (e.PropertyName == nameof(SettingsService.CalendarEnabled))
        {
            if (IsEnabled) Activate(); else Deactivate();
            OnPropertyChanged(nameof(IsEnabled));
        }
        else if (e.PropertyName == nameof(SettingsService.Calendar) && _active)
        {
            if (Settings.PrivacyHotkey != _registeredHotkey) RegisterHotkey();
            string signature = SelectionSignature();
            if (signature != _selectionSignature)
            {
                _selectionSignature = signature;
                DropUnselectedEvents();
                _nextSyncUtc = Services.Now();
            }
            Evaluate();
        }
        else if (e.PropertyName is nameof(SettingsService.EnableToasts) or nameof(SettingsService.ToastDoNotDisturb))
        {
            StatusChanged?.Invoke(this, EventArgs.Empty);
        }
    }

    private void OnClockChanged(object? sender, EventArgs e) => OnUi(() =>
    {
        TimeZoneInfo.ClearCachedData();
        CultureInfo.CurrentCulture.ClearCachedData();
        Evaluate();
    });

    private void OnUserPreferenceChanged(object? sender, UserPreferenceChangedEventArgs e)
    {
        if (e.Category == UserPreferenceCategory.Locale) OnUi(() =>
        {
            CultureInfo.CurrentCulture.ClearCachedData();
            Evaluate();
        });
    }

    private void OnPowerModeChanged(object? sender, PowerModeChangedEventArgs e)
    {
        if (e.Mode == PowerModes.Resume) OnUi(() =>
        {
            _nextSyncUtc = Services.Now();
            Evaluate();
        });
    }

    private void OnNetworkChanged(object? sender, NetworkAvailabilityEventArgs e)
    {
        if (e.IsAvailable) OnUi(() =>
        {
            if (LastProblem == SyncProblem.Network) _nextSyncUtc = Services.Now();
            Evaluate();
        });
    }

    private void OnSessionChanged(object? sender, EventArgs e) => OnUi(Evaluate);

    private static void OnUi(Action action)
    {
        var dispatcher = Application.Current?.Dispatcher;
        if (dispatcher == null) return;
        if (dispatcher.CheckAccess()) action(); else dispatcher.BeginInvoke(action);
    }

    #endregion

    #region Evaluation, reminders and presentation

    public void Evaluate()
    {
        var now = Services.Now();
        var zone = Services.Zone();
        var events = CurrentEvents();
        var today = DateOnly.FromDateTime(TimeZoneInfo.ConvertTime(now, zone).DateTime);
        bool birthdayHovered = _hovered && _result?.Primary?.Phase == CalendarPhase.Birthday;

        PhaseInput Input(BirthdayState birthday) => new(events, now, zone,
            new PhaseOptions(Settings.ShowAllDay, Settings.ShowBirthdays, Settings.ShowWholeDuration || _demoWholeDuration),
            birthday, Services.Activity().IsActive(), CalendarOrder);

        var result = PhaseEngine.Evaluate(Input(new BirthdayState(_data.BirthdayShownDate, _data.BirthdayDisplayStartedUtc, birthdayHovered)));
        if (result.StartBirthdayDisplay && _demoEvents == null)
        {
            _data.BirthdayShownDate = today;
            _data.BirthdayDisplayStartedUtc = now;
            _cache.Save(_data, now);
            result = PhaseEngine.Evaluate(Input(new BirthdayState(today, now, birthdayHovered)));
        }
        result = PreserveHoveredEvents(result, events, now, zone);
        _result = result;

        if (_active && _demoEvents == null) ProcessReminders(now, events, result);

        if (_autoExpandKey != null && (now >= _autoExpandUntil || result.Primary?.Event.InstanceKey != _autoExpandKey))
            _autoExpandKey = null;
        if (_statusText != null && now >= _statusUntil) _statusText = null;
        if (result.Primary == null) _pinned = false;

        if (_active && !IsSyncing && now >= _nextSyncUtc) _ = SyncAsync(refreshLists: false);
        ScheduleTimer(now, events, result);
        RaisePresentation();
    }

    // Notification windows can expire during the hover delay or while reading. Keep the
    // events the card advertised, using current data, until they end, move or disappear.
    private PhaseResult PreserveHoveredEvents(PhaseResult result, IReadOnlyList<CalendarEvent> events,
        DateTimeOffset now, TimeZoneInfo zone)
    {
        if (!_hovered || _hoverEvents.Count == 0) return result;
        var today = DateOnly.FromDateTime(TimeZoneInfo.ConvertTime(now, zone).DateTime);
        var current = events.ToDictionary(e => e.InstanceKey, StringComparer.Ordinal);
        var eligible = (result.Primary == null ? result.Others : new[] { result.Primary }.Concat(result.Others))
            .ToDictionary(p => p.Event.InstanceKey, StringComparer.Ordinal);
        var held = new List<PhaseItem>();
        foreach (var previous in _hoverEvents)
        {
            if (!current.TryGetValue(previous.Event.InstanceKey, out var e)) continue;
            if (e.StartUtc != previous.Event.StartUtc || e.IsAllDay != previous.Event.IsAllDay
                || e.IsBirthday != previous.Event.IsBirthday || (Settings.HideDeclined && e.Self == SelfResponse.Declined)) continue;
            if (e.IsAllDay || e.IsBirthday)
            {
                if (!e.CoversDate(today) || (e.IsBirthday ? !Settings.ShowBirthdays : !Settings.ShowAllDay)) continue;
            }
            else if (e.EndUtc <= now) continue;
            held.Add(eligible.TryGetValue(e.InstanceKey, out var item) ? item
                : new PhaseItem(e, e.StartUtc > now ? CalendarPhase.Upcoming : CalendarPhase.InProgress));
        }
        if (held.Count == 0) return result;
        var keys = held.Select(p => p.Event.InstanceKey).ToHashSet(StringComparer.Ordinal);
        held.AddRange(eligible.Values.Where(p => !keys.Contains(p.Event.InstanceKey)));
        _hoverEvents = held.ToArray();
        return result with { Primary = held[0], Others = held.Skip(1).ToArray(), Form = CalendarCardForm.Normal };
    }

    private IReadOnlyList<CalendarEvent> CurrentEvents()
    {
        if (_demoEvents != null) return _demoEvents;
        if (!_active) return Array.Empty<CalendarEvent>();
        var enabled = Settings.Calendars.Where(c => c.Enabled && c.IsAvailable)
            .Select(c => CalendarCacheData.CalendarKey(c.AccountId, c.CalendarId))
            .ToHashSet();
        return _data.EventsByCalendar.Where(kv => enabled.Contains(kv.Key)).SelectMany(kv => kv.Value).ToList();
    }

    private int CalendarOrder(CalendarEvent e) =>
        Settings.Calendars.FirstOrDefault(c => c.AccountId == e.AccountId && c.CalendarId == e.CalendarId)?.Order ?? int.MaxValue;

    private CalendarSelection? CalendarOf(CalendarEvent e)
    {
        if (_demoEvents != null) return DemoCalendar(e.CalendarId);
        return Settings.Calendars.FirstOrDefault(c => c.AccountId == e.AccountId && c.CalendarId == e.CalendarId);
    }

    internal DateTimeOffset CurrentNow => _demoNow ?? Services.Now();
    internal IReadOnlyList<CalendarEvent> TodayEvents(DateTimeOffset now) => CurrentEvents();
    internal CalendarSelection? CalendarOfEvent(CalendarEvent e) => CalendarOf(e);
    internal bool IsPrivacy => Privacy;
    internal bool IsTodayMiniDemo => _todayMiniDemo;
    internal bool IsTodayEventsMiniVisible() => IsDemo || (Settings.Accounts.Any(a => a.Status == CalendarAccountStatus.Connected) && Settings.Calendars.Any(c => c.Enabled && c.IsAvailable));
    public void OpenCalendarDay()
    {
        try { Services.OpenUri(new Uri("https://calendar.google.com/calendar/r/day")); }
        catch { }
    }

    // Toasts follow the event's own Google Calendar notification reminders.
    private void ProcessReminders(DateTimeOffset now, IReadOnlyList<CalendarEvent> events, PhaseResult result)
    {
        var settings = Settings;
        foreach (var e in events)
        {
            if (e.IsAllDay || e.IsBirthday || e.Self == SelfResponse.Declined) continue;
            var start = e.StartUtc;

            // Refresh shortly before the earliest reminder, so a moved or cancelled event isn't announced.
            if (e.ReminderMinutes.Count > 0)
            {
                var firstAt = start - TimeSpan.FromMinutes(e.ReminderMinutes.Max());
                if (now >= firstAt - PreReminderRefresh && now < firstAt && Fire("pre", e)) _nextSyncUtc = now;
            }

            // A reminder whose time has passed fires once (even late, after sleep), but never
            // after the start; an "at time of event" reminder fires during the first minute.
            int? due = e.ReminderMinutes
                .Where(m => now >= start - TimeSpan.FromMinutes(m) && now < (m == 0 ? start + TimeSpan.FromMinutes(1) : start))
                .Select(m => (int?)m)
                .DefaultIfEmpty(null)
                .Min();
            if (due is { } minutes && Fire($"toast{minutes}", e))
            {
                var (title, body) = CalendarPresenter.ReminderText(e, now, CalendarOf(e), Services.Zone(), Services.Culture(), Privacy);
                Services.ShowReminder(e.InstanceKey, title, body, e.Meeting != null, e.EndUtc);
            }

            // Meetings open automatically at the auto-expand lead, but never before the card appears.
            var autoAt = start - TimeSpan.FromMinutes(Math.Max(0, settings.AutoExpandLeadMinutes));
            var visibleFrom = PhaseEngine.VisibleFrom(e);
            if (autoAt < visibleFrom) autoAt = visibleFrom;
            if (settings.AutoExpandEnabled && e.Meeting != null && result.Primary?.Event.InstanceKey == e.InstanceKey
                && now >= autoAt && now < start + PhaseEngine.StartingNowAfter && Fire("auto", e))
            {
                _autoExpandKey = e.InstanceKey;
                _autoExpandUntil = start + PhaseEngine.StartingNowAfter;
                _autoExpandEntered = _hovered;
            }
        }
    }

    private bool Fire(string kind, CalendarEvent e)
    {
        string key = $"{kind}:{e.InstanceKey}:{e.StartUtc.UtcTicks}";
        if (_data.FiredKeys.ContainsKey(key)) return false;
        _data.FiredKeys[key] = e.StartUtc + TimeSpan.FromDays(1);
        _cache.Save(_data, Services.Now());
        return true;
    }

    private void ScheduleTimer(DateTimeOffset now, IReadOnlyList<CalendarEvent> events, PhaseResult result)
    {
        if (_timer == null) return;
        if (!_active && _demoEvents == null) { _timer.Stop(); return; }

        var candidates = new List<DateTimeOffset> { result.NextChangeUtc };
        if (_active && _demoEvents == null)
        {
            candidates.Add(_nextSyncUtc);
            var autoLead = TimeSpan.FromMinutes(Math.Max(0, Settings.AutoExpandLeadMinutes));
            foreach (var e in events.Where(e => !e.IsAllDay && !e.IsBirthday))
            {
                foreach (int m in e.ReminderMinutes)
                {
                    candidates.Add(e.StartUtc - TimeSpan.FromMinutes(m));
                    candidates.Add(e.StartUtc - TimeSpan.FromMinutes(m) - PreReminderRefresh);
                }
                candidates.Add(e.StartUtc - autoLead);
                candidates.Add(PhaseEngine.VisibleFrom(e));
            }
        }
        if (_autoExpandKey != null) candidates.Add(_autoExpandUntil);
        if (_statusText != null) candidates.Add(_statusUntil);

        var next = candidates.Where(c => c > now).DefaultIfEmpty(now + TimeSpan.FromMinutes(5)).Min();
        var maxWait = result.Primary != null ? TimeSpan.FromSeconds(60) : TimeSpan.FromMinutes(5);
        var wait = next - now;
        if (wait < TimeSpan.FromSeconds(1)) wait = TimeSpan.FromSeconds(1);
        if (wait > maxWait) wait = maxWait;
        _timer.Stop();
        // Land just after the boundary so the next evaluation sees the new phase.
        _timer.Interval = wait + TimeSpan.FromMilliseconds(50);
        _timer.Start();
    }

    private void RaisePresentation() => PresentationChanged?.Invoke(this, EventArgs.Empty);

    public CardPresentation Presentation
    {
        get
        {
            var primary = _result?.Primary;
            if (primary == null || (!_active && _demoEvents == null)) return CardPresentation.Hidden;
            bool userExpanded = _hovered || _pinned;
            CardVisibility visibility = _result!.Form == CalendarCardForm.Mini
                ? (userExpanded ? CardVisibility.Expanded : CardVisibility.Compact)
                : (userExpanded || _autoExpandKey != null ? CardVisibility.Expanded : CardVisibility.Normal);
            return new CardPresentation(visibility, CardSurface,
                $"{visibility}|{primary.Event.InstanceKey}|{primary.Phase}|{Privacy}");
        }
    }

    public FrameworkElement CreateContentView()
    {
        var view = new CalendarCardView();
        view.JoinRequested += (s, key) => Join(key);
        view.MoreRequested += (s, key) => More(key);
        return view;
    }

    public void ApplyContent(FrameworkElement view)
    {
        if (view is not CalendarCardView card || _result == null) return;
        var layout = Presentation.Visibility switch
        {
            CardVisibility.Compact => CardLayout.Mini,
            CardVisibility.Expanded => CardLayout.Expanded,
            _ => CardLayout.Normal
        };
        card.Apply(CalendarPresenter.Build(new PresenterInput(_result, Services.Now(), Services.Zone(), Services.Culture(),
            layout, Privacy, CalendarOf, _statusText)));
    }

    public void SetHovered(bool hovered)
    {
        if (hovered && !_hovered && _result?.Primary is { } primary)
            _hoverEvents = new[] { primary }.Concat(_result.Others).ToArray();
        if (!hovered) _hoverEvents = Array.Empty<PhaseItem>();
        _hovered = hovered;
        if (hovered && _autoExpandKey != null) _autoExpandEntered = true;
        if (!hovered)
        {
            _pinned = false;
            // Auto-expanded cards close once the pointer has been in and left.
            if (_autoExpandEntered) _autoExpandKey = null;
        }
        Evaluate();
    }

    public void OnCardClicked()
    {
        _pinned = !_pinned;
        RaisePresentation();
    }

    #endregion

    #region Actions

    private CalendarEvent? FindEvent(string key) =>
        (_demoEvents ?? _data.AllEvents).FirstOrDefault(e => e.InstanceKey == key);

    public void Join(string key)
    {
        var e = FindEvent(key);
        if (e?.Meeting == null) return;
        // Re-validate at launch time; only allowlisted https links are ever opened.
        if (!MeetingLinkDetector.TryValidate(e.Meeting.Uri.AbsoluteUri, out var link))
        {
            ShowStatus("Couldn't open link");
            return;
        }
        try
        {
            Services.OpenUri(link.Uri);
        }
        catch (Exception ex) when (ex is Win32Exception or InvalidOperationException or System.IO.FileNotFoundException)
        {
            ShowStatus("Couldn't open link");
        }
    }

    public void More(string key)
    {
        var e = FindEvent(key);
        if (e == null || Privacy) return;
        if (e.EventPage != null)
        {
            try
            {
                Services.OpenUri(e.EventPage);
                return;
            }
            catch (Exception ex) when (ex is Win32Exception or InvalidOperationException or System.IO.FileNotFoundException)
            {
                // Fall back to local details.
            }
        }
        Services.ShowDetails(e, CalendarOf(e)?.Name ?? "", e.Meeting != null ? () => Join(key) : null);
    }

    private void OnToastActivated(string action, string key)
    {
        if (action == "join") Join(key);
        else More(key);
    }

    private void ShowStatus(string text)
    {
        _statusText = text;
        _statusUntil = Services.Now() + StatusDuration;
        Evaluate();
    }

    public void TogglePrivacy() => SettingsService.Instance.UpdateCalendar(c => c.PrivacyMode = !c.PrivacyMode);

    private void RegisterHotkey()
    {
        string gesture = Settings.PrivacyHotkey ?? "";
        _registeredHotkey = gesture;
        if (string.IsNullOrWhiteSpace(gesture))
        {
            GlobalHotkeys.Unregister(PrivacyHotkeyId);
            HotkeyFailed = false;
        }
        else
        {
            HotkeyFailed = !GlobalHotkeys.Register(PrivacyHotkeyId, gesture, () => OnUi(TogglePrivacy));
        }
        StatusChanged?.Invoke(this, EventArgs.Empty);
    }

    #endregion

    #region Sync, accounts and client

    public Task SyncNowAsync(bool refreshLists = false) => SyncAsync(refreshLists);

    private async Task SyncAsync(bool refreshLists)
    {
        if (IsSyncing || !_active) return;
        IsSyncing = true;
        StatusChanged?.Invoke(this, EventArgs.Empty);

        var now = Services.Now();
        refreshLists |= now - _lastListRefreshUtc > ListRefreshInterval;
        var accounts = Settings.Accounts.Select(a => new CalendarAccountConfig { Id = a.Id, Label = a.Label, Status = a.Status }).ToList();
        var selections = Settings.Calendars.ToList();
        bool hideDeclined = Settings.HideDeclined;
        _syncCts?.Dispose();
        _syncCts = new CancellationTokenSource();
        var cancel = _syncCts.Token;

        SyncResult result;
        try
        {
            result = accounts.Count == 0
                ? new SyncResult { Problem = _sync.HasClient ? SyncProblem.None : SyncProblem.NotConfigured }
                : await Task.Run(() => _sync.SyncAsync(accounts, selections, refreshLists, hideDeclined, cancel), cancel);
        }
        catch (OperationCanceledException)
        {
            IsSyncing = false;
            return;
        }
        catch (Exception)
        {
            // Never surface exception text: it may contain request details.
            result = new SyncResult { Problem = SyncProblem.ServerError };
        }
        IsSyncing = false;
        if (!_active) return;

        ApplySyncResult(result, refreshLists);
        StatusChanged?.Invoke(this, EventArgs.Empty);
        Evaluate();
    }

    private void ApplySyncResult(SyncResult result, bool listsRefreshed)
    {
        var now = Services.Now();
        if (result.Selections != null || result.AccountStatus.Count > 0)
        {
            SettingsService.Instance.UpdateCalendar(c =>
            {
                if (result.Selections != null) c.Calendars = result.Selections;
                foreach (var account in c.Accounts)
                    if (result.AccountStatus.TryGetValue(account.Id, out var status)) account.Status = status;
            });
            _selectionSignature = SelectionSignature();
        }
        if (listsRefreshed && result.Problem == SyncProblem.None) _lastListRefreshUtc = now;

        foreach (var (key, events) in result.Events)
        {
            // Withdraw delivered reminders for events that disappeared or were cancelled.
            if (_data.EventsByCalendar.TryGetValue(key, out var previous))
            {
                var current = events.Select(e => e.InstanceKey).ToHashSet();
                foreach (var gone in previous.Where(p => !current.Contains(p.InstanceKey))) Services.RemoveReminder(gone.InstanceKey);
            }
            _data.EventsByCalendar[key] = events;
        }
        DropUnselectedEvents();
        _cache.Save(_data, now);

        LastProblem = result.Problem;
        if (result.Problem == SyncProblem.None)
        {
            LastSyncUtc = now;
            _failures = 0;
            _nextSyncUtc = now + SyncInterval;
        }
        else
        {
            _nextSyncUtc = now + (result.Problem == SyncProblem.NotConfigured ? SyncInterval : Backoff[Math.Min(_failures, Backoff.Length - 1)]);
            _failures++;
        }
    }

    private void DropUnselectedEvents()
    {
        var keep = Settings.Calendars.Where(c => c.Enabled && c.IsAvailable)
            .Select(c => CalendarCacheData.CalendarKey(c.AccountId, c.CalendarId)).ToHashSet();
        foreach (var key in _data.EventsByCalendar.Keys.Where(k => !keep.Contains(k)).ToList())
            _data.EventsByCalendar.Remove(key);
    }

    private static string SelectionSignature() => string.Join("|",
        Settings.Accounts.Select(a => a.Id + ":" + a.Status)
            .Concat(Settings.Calendars.Where(c => c.Enabled).Select(c => c.AccountId + "/" + c.CalendarId)));

    // Opens the browser for Google sign-in; returns a user-facing error, or null on success.
    public async Task<string?> ConnectAccountAsync(CancellationToken cancel)
    {
        if (!_sync.HasClient) return "Set up Google access first (steps 1–5).";
        var result = await _sync.ConnectAsync(Services.OpenUri, cancel);
        if (result.Error != AuthError.None || result.RefreshToken == null) return ConnectErrorMessage(result.Error);

        var existing = Settings.Accounts.FirstOrDefault(a => string.Equals(a.Label, result.AccountLabel, StringComparison.OrdinalIgnoreCase));
        string accountId = existing?.Id ?? Guid.NewGuid().ToString("N");
        try
        {
            _sync.StoreAccount(accountId, result.RefreshToken);
        }
        catch (SecretStoreException)
        {
            return "Couldn't save the sign-in to Windows Credential Manager.";
        }
        _sync.ForgetAccessTokens();

        SettingsService.Instance.UpdateCalendar(c =>
        {
            var account = c.Accounts.FirstOrDefault(a => a.Id == accountId);
            if (account == null)
            {
                account = new CalendarAccountConfig { Id = accountId, Label = result.AccountLabel };
                c.Accounts.Add(account);
            }
            account.Status = CalendarAccountStatus.Connected;
            c.Calendars = CalendarSyncService.MergeSelections(c.Calendars, accountId, result.Calendars);
        });
        _lastListRefreshUtc = Services.Now();
        _nextSyncUtc = Services.Now();
        if (_active) Evaluate();
        StatusChanged?.Invoke(this, EventArgs.Empty);
        return null;
    }

    public static string ConnectErrorMessage(AuthError error) => error switch
    {
        AuthError.Cancelled => "Sign-in was cancelled.",
        AuthError.TimedOut => "Sign-in timed out. Try again.",
        AuthError.AccessDenied => "Access wasn't granted. Try again and allow agPod to see your calendars.",
        AuthError.BlockedByAdmin => "Your organization doesn't allow this app to read your Google Calendar.",
        AuthError.ScopeMissing => "agPod needs permission to read your calendars. Connect again and keep both calendar boxes ticked.",
        AuthError.InvalidClient => "Google rejected the client ID or secret. Check step 5.",
        AuthError.Network => "Couldn't reach Google. Check your connection and try again.",
        _ => "Google sign-in didn't complete. Try again."
    };

    public async Task DisconnectAccountAsync(string accountId)
    {
        await _sync.DisconnectAsync(accountId, CancellationToken.None);
        SettingsService.Instance.UpdateCalendar(c =>
        {
            c.Accounts.RemoveAll(a => a.Id == accountId);
            c.Calendars.RemoveAll(s => s.AccountId == accountId);
        });
        foreach (var key in _data.EventsByCalendar.Keys.Where(k => k.StartsWith(accountId + "\n", StringComparison.Ordinal)).ToList())
            _data.EventsByCalendar.Remove(key);
        _cache.Save(_data, Services.Now());
        if (_active) Evaluate();
        StatusChanged?.Invoke(this, EventArgs.Empty);
    }

    // Saves the user's OAuth client. Changing an existing client disconnects every account,
    // because Google binds refresh tokens to the client that issued them.
    public async Task<string?> SaveClientAsync(OAuthClient client)
    {
        string? problem = OAuthClientStore.Validate(client.ClientId, client.ClientSecret);
        if (problem != null) return problem;
        var current = OAuthClientStore.Load(Services.Secrets);
        if (current != null && current.ClientId != client.ClientId)
        {
            foreach (var account in Settings.Accounts.ToList()) await DisconnectAccountAsync(account.Id);
        }
        try
        {
            OAuthClientStore.Save(Services.Secrets, client);
        }
        catch (SecretStoreException)
        {
            return "Couldn't save to Windows Credential Manager.";
        }
        SettingsService.Instance.UpdateCalendar(c => c.GoogleClientConfigured = true);
        StatusChanged?.Invoke(this, EventArgs.Empty);
        return null;
    }

    public async Task RemoveClientAsync()
    {
        foreach (var account in Settings.Accounts.ToList()) await DisconnectAccountAsync(account.Id);
        try { OAuthClientStore.Delete(Services.Secrets); }
        catch (SecretStoreException) { }
        SettingsService.Instance.UpdateCalendar(c => c.GoogleClientConfigured = false);
        StatusChanged?.Invoke(this, EventArgs.Empty);
    }

    #endregion

    #region Demo

    public void ShowDemo(CalendarDemoKind kind)
    {
        var now = Services.Now();
        CalendarEvent Make(string key, string title, string calendar, TimeSpan startIn, TimeSpan duration, bool meeting = false, bool birthday = false)
        {
            var start = now + startIn;
            var today = DateOnly.FromDateTime(TimeZoneInfo.ConvertTime(now, Services.Zone()).DateTime);
            MeetingLinkDetector.TryValidate("https://meet.google.com/abc-pqr-xyz", out var link);
            return new CalendarEvent
            {
                InstanceKey = "demo-" + key,
                AccountId = "demo",
                CalendarId = calendar,
                Title = title,
                StartUtc = start,
                EndUtc = start + duration,
                IsAllDay = birthday,
                IsBirthday = birthday,
                StartDate = birthday ? today : null,
                EndDateExclusive = birthday ? today.AddDays(1) : null,
                EventTimeZoneId = TimeZoneInfo.Local.Id,
                Location = meeting || birthday ? null : "Lab 204 · Engineering Block",
                AttendeeNames = birthday ? new List<string>() : new List<string> { "Alicia Keys", "Josh Williams" },
                AttendeeCount = birthday ? 0 : 9,
                Description = meeting || birthday ? null : "Goal: Planning design direction for the upcoming event",
                Meeting = meeting ? link : null,
                ReminderMinutes = new List<int> { 10 },
                EventPage = new Uri("https://calendar.google.com/calendar/")
            };
        }

        _demoPrivacy = kind == CalendarDemoKind.Privacy;
        // The Mini only exists when events show for their whole duration.
        _demoWholeDuration = kind == CalendarDemoKind.LongEventMini;
        _pinned = kind is CalendarDemoKind.InPersonExpanded or CalendarDemoKind.MeetingExpanded or CalendarDemoKind.Privacy;
        _demoEvents = kind switch
        {
            CalendarDemoKind.Upcoming => new() { Make("upcoming", "Database Systems Lab", "classes", TimeSpan.FromMinutes(5), TimeSpan.FromMinutes(90)) },
            CalendarDemoKind.StartingNow => new() { Make("now", "Weekly Design Meet-Up", "design", TimeSpan.Zero, TimeSpan.FromMinutes(90)) },
            CalendarDemoKind.InPersonExpanded => new() { Make("inperson", "Weekly Design Meet-Up", "design", TimeSpan.Zero, TimeSpan.FromMinutes(90)) },
            CalendarDemoKind.EndingSoon => new() { Make("ending", "Weekly Design Meet-Up", "design", TimeSpan.FromMinutes(-86), TimeSpan.FromMinutes(90)) },
            CalendarDemoKind.MeetingExpanded => new() { Make("meeting", "Weekly Design Meet-Up", "design", TimeSpan.FromMinutes(5), TimeSpan.FromMinutes(60), meeting: true) },
            CalendarDemoKind.LongEventMini => new() { Make("long", "Hackathon", "design", TimeSpan.FromMinutes(-30), TimeSpan.FromHours(6)) },
            CalendarDemoKind.Birthday => new() { Make("birthday", "Alicia's birthday", "classes", TimeSpan.Zero, TimeSpan.FromDays(1), birthday: true) },
            CalendarDemoKind.Privacy => new() { Make("privacy", "Weekly Design Meet-Up", "design", TimeSpan.FromMinutes(5), TimeSpan.FromMinutes(60), meeting: true) },
            CalendarDemoKind.Overlap => new()
            {
                Make("overlap1", "Weekly Design Meet-Up", "design", TimeSpan.FromMinutes(5), TimeSpan.FromMinutes(60), meeting: true),
                Make("overlap2", "Database Systems Lab", "classes", TimeSpan.FromMinutes(10), TimeSpan.FromMinutes(60))
            },
            _ => null
        };
        // Birthday demo shows immediately rather than waiting for the morning window.
        if (kind == CalendarDemoKind.Birthday)
        {
            _result = new PhaseResult(new PhaseItem(_demoEvents![0], CalendarPhase.Birthday), Array.Empty<PhaseItem>(),
                CalendarCardForm.Normal, now + TimeSpan.FromMinutes(5), false, _demoEvents);
            _timer?.Stop();
            RaisePresentation();
            return;
        }
        if (kind == CalendarDemoKind.TodayMini)
        {
            _todayMiniDemo = true;
            var zone = Services.Zone();
            var demoDate = new DateOnly(2026, 10, 28);
            var offset = zone.GetUtcOffset(demoDate.ToDateTime(new TimeOnly(13, 58)));
            var baseTime = new DateTimeOffset(2026, 10, 28, 0, 0, 0, offset);
            _demoNow = new DateTimeOffset(2026, 10, 28, 13, 58, 0, offset);

            MeetingLinkDetector.TryValidate("https://meet.google.com/abc-pqr-xyz", out var meetLink);

            _demoEvents = new List<CalendarEvent>
            {
                new CalendarEvent
                {
                    InstanceKey = "demo-birthday",
                    AccountId = "demo",
                    CalendarId = "birthdays",
                    Title = "Alicia's Birthday",
                    IsAllDay = true,
                    IsBirthday = true,
                    StartDate = demoDate,
                    EndDateExclusive = demoDate.AddDays(1),
                    StartUtc = baseTime.ToUniversalTime(),
                    EndUtc = baseTime.AddDays(1).ToUniversalTime(),
                    EventTimeZoneId = zone.Id
                },
                new CalendarEvent
                {
                    InstanceKey = "demo-lab",
                    AccountId = "demo",
                    CalendarId = "classes",
                    Title = "Database System Lab",
                    StartUtc = new DateTimeOffset(2026, 10, 28, 9, 10, 0, offset).ToUniversalTime(),
                    EndUtc = new DateTimeOffset(2026, 10, 28, 10, 50, 0, offset).ToUniversalTime(),
                    EventTimeZoneId = zone.Id
                },
                new CalendarEvent
                {
                    InstanceKey = "demo-ml",
                    AccountId = "demo",
                    CalendarId = "classes",
                    Title = "Machine Learning Essentials",
                    StartUtc = new DateTimeOffset(2026, 10, 28, 11, 40, 0, offset).ToUniversalTime(),
                    EndUtc = new DateTimeOffset(2026, 10, 28, 12, 30, 0, offset).ToUniversalTime(),
                    EventTimeZoneId = zone.Id
                },
                new CalendarEvent
                {
                    InstanceKey = "demo-meeting",
                    AccountId = "demo",
                    CalendarId = "work",
                    Title = "Weekly Review Meeting",
                    StartUtc = new DateTimeOffset(2026, 10, 28, 14, 0, 0, offset).ToUniversalTime(),
                    EndUtc = new DateTimeOffset(2026, 10, 28, 14, 30, 0, offset).ToUniversalTime(),
                    Meeting = meetLink,
                    EventTimeZoneId = zone.Id
                }
            };

            _todayMini.Refresh();
            RaisePresentation();
            return;
        }
        _timer ??= CreateTimer();
        Evaluate();
    }

    public void StopDemo()
    {
        if (_demoEvents == null) return;
        _demoEvents = null;
        _demoPrivacy = false;
        _demoWholeDuration = false;
        _todayMiniDemo = false;
        _demoNow = null;
        _pinned = false;
        _hoverEvents = Array.Empty<PhaseItem>();
        _todayMini.Refresh();
        if (_active) Evaluate();
        else
        {
            _result = null;
            _timer?.Stop();
            RaisePresentation();
        }
    }

    private static CalendarSelection DemoCalendar(string id) => id switch
    {
        "classes" => new CalendarSelection { AccountId = "demo", CalendarId = id, Name = "Classes", ColorHex = "#6CECFA", Enabled = true },
        "birthdays" => new CalendarSelection { AccountId = "demo", CalendarId = id, Name = "Birthdays", ColorHex = "#E5BA2B", Enabled = true },
        "work" => new CalendarSelection { AccountId = "demo", CalendarId = id, Name = "Work", ColorHex = "#BC77D1", Enabled = true },
        _ => new CalendarSelection { AccountId = "demo", CalendarId = id, Name = "Design Club", ColorHex = "#D084E7", Enabled = true }
    };

    #endregion

    private void OnPropertyChanged([CallerMemberName] string? name = null) =>
        PropertyChanged?.Invoke(this, new PropertyChangedEventArgs(name));
}
