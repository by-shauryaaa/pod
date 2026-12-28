using System;
using System.ComponentModel;
using System.Runtime.CompilerServices;

namespace AgyPet.Config;

public class SettingsService : INotifyPropertyChanged
{
    private static readonly object _lock = new();
    private static SettingsService? _instance;

    public static SettingsService Instance
    {
        get
        {
            if (_instance == null)
            {
                lock (_lock)
                {
                    _instance ??= new SettingsService();
                }
            }
            return _instance;
        }
    }

    private AppConfigData _currentConfig;

    public AppConfigData CurrentConfig
    {
        get => _currentConfig;
        private set
        {
            if (_currentConfig != value)
            {
                _currentConfig = value;
                OnPropertyChanged();
                ConfigChanged?.Invoke(this, _currentConfig);
            }
        }
    }

    public event EventHandler<AppConfigData>? ConfigChanged;
    public event PropertyChangedEventHandler? PropertyChanged;

    public SettingsService()
    {
        _instance = this;
        _currentConfig = new AppConfigData();
        _currentConfig = PetConfig.Load();
    }

    public void Reload()
    {
        CurrentConfig = PetConfig.Load();
        NotifyAllProperties();
    }

    public void Save()
    {
        PetConfig.Save(_currentConfig);
        ConfigChanged?.Invoke(this, _currentConfig);
    }

    public void Update(Action<AppConfigData> mutateAction)
    {
        mutateAction(_currentConfig);
        Save();
        NotifyAllProperties();
    }

    // Properties for easy data-binding in future settings window
    public double UiScale
    {
        get => _currentConfig.UiScale;
        set { if (Math.Abs(_currentConfig.UiScale - value) > 0.001) { _currentConfig.UiScale = value; SaveAndNotify(); } }
    }

    public bool EnableNativeApprovals
    {
        get => _currentConfig.EnableNativeApprovals;
        set { if (_currentConfig.EnableNativeApprovals != value) { _currentConfig.EnableNativeApprovals = value; SaveAndNotify(); } }
    }

    public int MaxVisibleFeedSteps
    {
        get => _currentConfig.MaxVisibleFeedSteps;
        set { if (_currentConfig.MaxVisibleFeedSteps != value) { _currentConfig.MaxVisibleFeedSteps = value; SaveAndNotify(); } }
    }

    public int LongTaskToastThresholdSeconds
    {
        get => _currentConfig.LongTaskToastThresholdSeconds;
        set { if (_currentConfig.LongTaskToastThresholdSeconds != value) { _currentConfig.LongTaskToastThresholdSeconds = value; SaveAndNotify(); } }
    }

    public int InactiveConversationRetentionMinutes
    {
        get => _currentConfig.InactiveConversationRetentionMinutes;
        set { if (_currentConfig.InactiveConversationRetentionMinutes != value) { _currentConfig.InactiveConversationRetentionMinutes = value; SaveAndNotify(); } }
    }

    public int DecisionLogRetentionDays
    {
        get => _currentConfig.DecisionLogRetentionDays;
        set { if (_currentConfig.DecisionLogRetentionDays != value) { _currentConfig.DecisionLogRetentionDays = value; SaveAndNotify(); } }
    }

    public bool EnableDecisionLogging
    {
        get => _currentConfig.EnableDecisionLogging;
        set { if (_currentConfig.EnableDecisionLogging != value) { _currentConfig.EnableDecisionLogging = value; SaveAndNotify(); } }
    }

    public bool EnableToasts
    {
        get => _currentConfig.EnableToasts;
        set { if (_currentConfig.EnableToasts != value) { _currentConfig.EnableToasts = value; SaveAndNotify(); } }
    }

    public bool ToastDoNotDisturb
    {
        get => _currentConfig.ToastDoNotDisturb;
        set { if (_currentConfig.ToastDoNotDisturb != value) { _currentConfig.ToastDoNotDisturb = value; SaveAndNotify(); } }
    }

    public bool EnableDangerousCommandWarnings
    {
        get => _currentConfig.EnableDangerousCommandWarnings;
        set { if (_currentConfig.EnableDangerousCommandWarnings != value) { _currentConfig.EnableDangerousCommandWarnings = value; SaveAndNotify(); } }
    }

    public bool ShowTrayIcon
    {
        get => _currentConfig.ShowTrayIcon;
        set { if (_currentConfig.ShowTrayIcon != value) { _currentConfig.ShowTrayIcon = value; SaveAndNotify(); } }
    }

    public double Opacity
    {
        get => _currentConfig.Opacity;
        set { if (Math.Abs(_currentConfig.Opacity - value) > 0.001) { _currentConfig.Opacity = Math.Clamp(value, 0.5, 1.0); SaveAndNotify(); } }
    }

    public string PositionPreset
    {
        get => _currentConfig.PositionPreset;
        set { if (_currentConfig.PositionPreset != value) { _currentConfig.PositionPreset = value; SaveAndNotify(); } }
    }

    public bool AllowDragging
    {
        get => _currentConfig.AllowDragging;
        set { if (_currentConfig.AllowDragging != value) { _currentConfig.AllowDragging = value; SaveAndNotify(); } }
    }

    public bool EnableAntigravity
    {
        get => _currentConfig.EnableAntigravity;
        set { if (_currentConfig.EnableAntigravity != value) { _currentConfig.EnableAntigravity = value; SaveAndNotify(); } }
    }

    public bool AntigravityAnimatedGradient
    {
        get => _currentConfig.AntigravityAnimatedGradient;
        set { if (_currentConfig.AntigravityAnimatedGradient != value) { _currentConfig.AntigravityAnimatedGradient = value; SaveAndNotify(); } }
    }

    public bool CaptivePortalEnabled
    {
        get => _currentConfig.CaptivePortal.Enabled;
        set { if (_currentConfig.CaptivePortal.Enabled != value) { _currentConfig.CaptivePortal.Enabled = value; SaveAndNotify(); } }
    }

    public CaptivePortalSettings CaptivePortal => _currentConfig.CaptivePortal;

    public bool SystemModEnabled
    {
        get => _currentConfig.SystemMod.Enabled;
        set { if (_currentConfig.SystemMod.Enabled != value) { _currentConfig.SystemMod.Enabled = value; SaveAndNotify(); } }
    }
    public SystemModSettings SystemMod => _currentConfig.SystemMod;

    public void UpdateSystemMod(Action<SystemModSettings> mutate)
    {
        bool wasEnabled = SystemModEnabled;
        mutate(_currentConfig.SystemMod); Save(); OnPropertyChanged(nameof(SystemMod));
        if (wasEnabled != SystemModEnabled) OnPropertyChanged(nameof(SystemModEnabled));
    }

    public void UpdateCaptivePortal(Action<CaptivePortalSettings> mutate)
    {
        bool wasEnabled = CaptivePortalEnabled;
        mutate(_currentConfig.CaptivePortal); Save(); OnPropertyChanged(nameof(CaptivePortal));
        if (wasEnabled != CaptivePortalEnabled) OnPropertyChanged(nameof(CaptivePortalEnabled));
    }

    public bool CalendarEnabled
    {
        get => _currentConfig.Calendar.Enabled;
        set { if (_currentConfig.Calendar.Enabled != value) { _currentConfig.Calendar.Enabled = value; SaveAndNotify(); OnPropertyChanged(nameof(CalendarActive)); } }
    }

    // Calendar ships after Google verification; until then only Developer mode unlocks it.
    public bool CalendarAvailable => DeveloperMode;

    // CalendarEnabled is the stored switch, kept while Calendar is unavailable; this is what the app acts on.
    public bool CalendarActive => CalendarEnabled && CalendarAvailable;

    public CalendarSettings Calendar => _currentConfig.Calendar;

    // Applies a calendar settings change, saves and notifies listeners of nameof(Calendar).
    public void UpdateCalendar(Action<CalendarSettings> mutate)
    {
        bool wasEnabled = _currentConfig.Calendar.Enabled;
        mutate(_currentConfig.Calendar);
        Save();
        OnPropertyChanged(nameof(Calendar));
        if (wasEnabled != _currentConfig.Calendar.Enabled) { OnPropertyChanged(nameof(CalendarEnabled)); OnPropertyChanged(nameof(CalendarActive)); }
    }

    public bool DictationEnabled
    {
        get => _currentConfig.Dictation.Enabled;
        set { if (_currentConfig.Dictation.Enabled != value) { _currentConfig.Dictation.Enabled = value; SaveAndNotify(); OnPropertyChanged(nameof(DictationActive)); } }
    }

    // Unfinished: only Developer mode unlocks it, and the stored switch is kept while it's locked.
    public bool DictationActive => DictationEnabled && DictationAvailable;
    // Its page, tile, circle and mini only exist while this is true.
    public bool DictationAvailable => DeveloperMode;

    public DictationSettings Dictation => _currentConfig.Dictation;

    public void UpdateDictation(Action<DictationSettings> change)
    {
        change(_currentConfig.Dictation);
        _currentConfig.Dictation.Normalize();
        SaveAndNotify(nameof(Dictation));
        OnPropertyChanged(nameof(DictationEnabled));
        OnPropertyChanged(nameof(DictationActive));
    }

    public bool SetupDone
    {
        get => _currentConfig.SetupVersion >= AppConfigData.CurrentSetupVersion;
        set
        {
            int v = value ? AppConfigData.CurrentSetupVersion : 0;
            if (_currentConfig.SetupVersion != v) { _currentConfig.SetupVersion = v; SaveAndNotify(); }
        }
    }

    public bool PomodoroEnabled
    {
        get => _currentConfig.Pomodoro.Enabled;
        set { if (_currentConfig.Pomodoro.Enabled != value) { _currentConfig.Pomodoro.Enabled = value; SaveAndNotify(); } }
    }

    public PomodoroSettings Pomodoro => _currentConfig.Pomodoro;

    // Applies a Pomodoro settings change, saves and notifies listeners of nameof(Pomodoro).
    public void UpdatePomodoro(Action<PomodoroSettings> mutate)
    {
        bool wasEnabled = _currentConfig.Pomodoro.Enabled;
        mutate(_currentConfig.Pomodoro);
        _currentConfig.Pomodoro.Normalize();
        Save();
        OnPropertyChanged(nameof(Pomodoro));
        if (wasEnabled != _currentConfig.Pomodoro.Enabled) OnPropertyChanged(nameof(PomodoroEnabled));
    }

    public bool DownloadsEnabled
    {
        get => _currentConfig.Downloads.Enabled;
        set { if (_currentConfig.Downloads.Enabled != value) { _currentConfig.Downloads.Enabled = value; SaveAndNotify(); } }
    }
    public DownloadsSettings Downloads => _currentConfig.Downloads;
    public void UpdateDownloads(Action<DownloadsSettings> mutate)
    {
        bool wasEnabled = DownloadsEnabled;
        mutate(_currentConfig.Downloads); Save(); OnPropertyChanged(nameof(Downloads));
        if (wasEnabled != DownloadsEnabled) OnPropertyChanged(nameof(DownloadsEnabled));
    }
    public bool ScreenshotsEnabled
    {
        get => _currentConfig.Screenshots.Enabled;
        set { if (_currentConfig.Screenshots.Enabled != value) { _currentConfig.Screenshots.Enabled = value; SaveAndNotify(); } }
    }
    public ScreenshotsSettings Screenshots => _currentConfig.Screenshots;
    public void UpdateScreenshots(Action<ScreenshotsSettings> mutate)
    {
        bool wasEnabled = ScreenshotsEnabled;
        mutate(_currentConfig.Screenshots); Save(); OnPropertyChanged(nameof(Screenshots));
        if (wasEnabled != ScreenshotsEnabled) OnPropertyChanged(nameof(ScreenshotsEnabled));
    }
    public bool MusicEnabled
    {
        get => _currentConfig.Music.Enabled;
        set { if (_currentConfig.Music.Enabled != value) { _currentConfig.Music.Enabled = value; SaveAndNotify(); } }
    }
    public MusicSettings Music => _currentConfig.Music;
    public void UpdateMusic(Action<MusicSettings> mutate)
    {
        bool wasEnabled = MusicEnabled;
        mutate(_currentConfig.Music); _currentConfig.Music.Normalize(); Save(); OnPropertyChanged(nameof(Music));
        if (wasEnabled != MusicEnabled) OnPropertyChanged(nameof(MusicEnabled));
    }

    public bool ScrobblerEnabled
    {
        get => _currentConfig.Scrobbler.Enabled;
        set { if (_currentConfig.Scrobbler.Enabled != value) { _currentConfig.Scrobbler.Enabled = value; SaveAndNotify(); } }
    }
    public ScrobblerSettings Scrobbler => _currentConfig.Scrobbler;
    public void UpdateScrobbler(Action<ScrobblerSettings> mutate)
    {
        bool wasEnabled = ScrobblerEnabled;
        mutate(_currentConfig.Scrobbler); Save(); OnPropertyChanged(nameof(Scrobbler));
        if (wasEnabled != ScrobblerEnabled) OnPropertyChanged(nameof(ScrobblerEnabled));
    }

    public bool AodEnabled
    {
        get => _currentConfig.Aod.Enabled;
        set { if (_currentConfig.Aod.Enabled != value) { _currentConfig.Aod.Enabled = value; SaveAndNotify(); } }
    }
    public SnowSettings Snow => _currentConfig.Snow;
    public void UpdateSnow(Action<SnowSettings> mutate)
    {
        mutate(_currentConfig.Snow); _currentConfig.Snow.Normalize(); Save(); OnPropertyChanged(nameof(Snow));
    }

    public FestiveSettings Festive => _currentConfig.Festive;
    public void UpdateFestive(Action<FestiveSettings> mutate)
    {
        mutate(_currentConfig.Festive); _currentConfig.Festive.Normalize(); Save(); OnPropertyChanged(nameof(Festive));
    }

    public EdgeLightSettings EdgeLight => _currentConfig.EdgeLight;
    public void UpdateEdgeLight(Action<EdgeLightSettings> mutate)
    {
        mutate(_currentConfig.EdgeLight); _currentConfig.EdgeLight.Normalize(); Save(); OnPropertyChanged(nameof(EdgeLight));
    }

    public AodSettings Aod => _currentConfig.Aod;
    public void UpdateAod(Action<AodSettings> mutate)
    {
        bool wasEnabled = AodEnabled;
        mutate(_currentConfig.Aod); _currentConfig.Aod.Normalize(); Save(); OnPropertyChanged(nameof(Aod));
        if (wasEnabled != AodEnabled) OnPropertyChanged(nameof(AodEnabled));
    }

    public string Theme
    {
        get => _currentConfig.Theme;
        set { if (_currentConfig.Theme != value) { _currentConfig.Theme = value; SaveAndNotify(); } }
    }

    public int PodLeaveDelayMs
    {
        get => _currentConfig.PodLeaveDelayMs;
        set { if (_currentConfig.PodLeaveDelayMs != value) { _currentConfig.PodLeaveDelayMs = value; SaveAndNotify(); } }
    }

    public TrayClickAction TrayClickAction
    {
        get => _currentConfig.TrayClickAction;
        set { if (_currentConfig.TrayClickAction != value) { _currentConfig.TrayClickAction = value; SaveAndNotify(); } }
    }

    public bool HideInFullscreen
    {
        get => _currentConfig.HideInFullscreen;
        set { if (_currentConfig.HideInFullscreen != value) { _currentConfig.HideInFullscreen = value; SaveAndNotify(); } }
    }

    public AnimationMode AnimationMode
    {
        get => _currentConfig.AnimationMode;
        set { if (_currentConfig.AnimationMode != value) { _currentConfig.AnimationMode = value; SaveAndNotify(); } }
    }

    public string Display
    {
        get => _currentConfig.Display;
        set { if (_currentConfig.Display != value) { _currentConfig.Display = value ?? ""; SaveAndNotify(); } }
    }

    public bool AntigravityHideWhenIdle
    {
        get => _currentConfig.AntigravityHideWhenIdle;
        set { if (_currentConfig.AntigravityHideWhenIdle != value) { _currentConfig.AntigravityHideWhenIdle = value; SaveAndNotify(); } }
    }

    public bool AntigravityApprovalToasts
    {
        get => _currentConfig.AntigravityApprovalToasts;
        set { if (_currentConfig.AntigravityApprovalToasts != value) { _currentConfig.AntigravityApprovalToasts = value; SaveAndNotify(); } }
    }

    public bool CheckForUpdates
    {
        get => _currentConfig.CheckForUpdates;
        set { if (_currentConfig.CheckForUpdates != value) { _currentConfig.CheckForUpdates = value; SaveAndNotify(); } }
    }

    public bool PrivacyMode
    {
        get => _currentConfig.PrivacyMode;
        set { if (_currentConfig.PrivacyMode != value) { _currentConfig.PrivacyMode = value; SaveAndNotify(); } }
    }

    public string PrivacyHotkey
    {
        get => _currentConfig.PrivacyHotkey;
        set { string v = value ?? ""; if (_currentConfig.PrivacyHotkey != v) { _currentConfig.PrivacyHotkey = v; SaveAndNotify(); } }
    }

    public IReadOnlyDictionary<string, bool> PrivacyHides => _currentConfig.PrivacyHides;

    public void SetPrivacyHide(string area, bool hide)
    {
        _currentConfig.PrivacyHides[area] = hide;
        Save();
        OnPropertyChanged(nameof(PrivacyHides));
    }

    // Records the latest release found by the update check (never writes anything the user chose).
    public void SetUpdateCheck(DateTime checkedUtc, string? latestVersion, string? url)
    {
        _currentConfig.LastUpdateCheckUtc = checkedUtc;
        _currentConfig.LatestVersion = latestVersion;
        _currentConfig.LatestVersionUrl = url;
        Save();
        OnPropertyChanged(nameof(LatestVersion));
    }

    public string? LatestVersion => _currentConfig.LatestVersion;

    public bool DeveloperMode
    {
        get => _currentConfig.DeveloperMode;
        set { if (_currentConfig.DeveloperMode != value) { _currentConfig.DeveloperMode = value; SaveAndNotify(); OnPropertyChanged(nameof(CalendarActive)); OnPropertyChanged(nameof(DictationActive)); } }
    }

    public void ResetToDefaults()
    {
        var fresh = new AppConfigData();
        // Preserve position coordinates if available
        fresh.Left = _currentConfig.Left;
        fresh.Top = _currentConfig.Top;
        // Calendar accounts and selections are kept: their credentials stay in Credential Manager.
        fresh.Calendar = _currentConfig.Calendar;
        fresh.CaptivePortal = _currentConfig.CaptivePortal;
        fresh.SystemMod = _currentConfig.SystemMod;
        fresh.Pomodoro = _currentConfig.Pomodoro;
        fresh.Downloads = _currentConfig.Downloads;
        fresh.Screenshots = _currentConfig.Screenshots;
        fresh.Music = _currentConfig.Music;
        fresh.Scrobbler = _currentConfig.Scrobbler;
        fresh.Dictation = _currentConfig.Dictation;
        // Like every other mod, Antigravity stays as it was; and a reset isn't a new PC, so setup doesn't run again.
        fresh.EnableAntigravity = _currentConfig.EnableAntigravity;
        fresh.SetupVersion = _currentConfig.SetupVersion;
        CurrentConfig = fresh;
        Save();
        NotifyAllProperties();
    }

    private void SaveAndNotify([CallerMemberName] string? propertyName = null)
    {
        Save();
        OnPropertyChanged(propertyName);
    }

    private void NotifyAllProperties()
    {
        OnPropertyChanged(nameof(CurrentConfig));
        OnPropertyChanged(nameof(UiScale));
        OnPropertyChanged(nameof(EnableNativeApprovals));
        OnPropertyChanged(nameof(MaxVisibleFeedSteps));
        OnPropertyChanged(nameof(LongTaskToastThresholdSeconds));
        OnPropertyChanged(nameof(InactiveConversationRetentionMinutes));
        OnPropertyChanged(nameof(DecisionLogRetentionDays));
        OnPropertyChanged(nameof(EnableDecisionLogging));
        OnPropertyChanged(nameof(EnableToasts));
        OnPropertyChanged(nameof(ToastDoNotDisturb));
        OnPropertyChanged(nameof(EnableDangerousCommandWarnings));
        OnPropertyChanged(nameof(ShowTrayIcon));
        OnPropertyChanged(nameof(Opacity));
        OnPropertyChanged(nameof(PositionPreset));
        OnPropertyChanged(nameof(AllowDragging));
        OnPropertyChanged(nameof(EnableAntigravity));
        OnPropertyChanged(nameof(AntigravityAnimatedGradient));
        OnPropertyChanged(nameof(Theme));
        OnPropertyChanged(nameof(PodLeaveDelayMs));
        OnPropertyChanged(nameof(TrayClickAction));
        OnPropertyChanged(nameof(DeveloperMode));
        OnPropertyChanged(nameof(HideInFullscreen));
        OnPropertyChanged(nameof(AnimationMode));
        OnPropertyChanged(nameof(Display));
        OnPropertyChanged(nameof(AntigravityHideWhenIdle));
        OnPropertyChanged(nameof(AntigravityApprovalToasts));
        OnPropertyChanged(nameof(CheckForUpdates));
        OnPropertyChanged(nameof(PrivacyMode));
        OnPropertyChanged(nameof(PrivacyHotkey));
        OnPropertyChanged(nameof(PrivacyHides));
        OnPropertyChanged(nameof(LatestVersion));
        OnPropertyChanged(nameof(CaptivePortalEnabled));
        OnPropertyChanged(nameof(CaptivePortal));
        OnPropertyChanged(nameof(SystemModEnabled));
        OnPropertyChanged(nameof(SystemMod));
        OnPropertyChanged(nameof(CalendarEnabled));
        OnPropertyChanged(nameof(CalendarActive));
        OnPropertyChanged(nameof(Calendar));
        OnPropertyChanged(nameof(PomodoroEnabled));
        OnPropertyChanged(nameof(Pomodoro));
        OnPropertyChanged(nameof(DownloadsEnabled));
        OnPropertyChanged(nameof(Downloads));
        OnPropertyChanged(nameof(ScreenshotsEnabled));
        OnPropertyChanged(nameof(Screenshots));
        OnPropertyChanged(nameof(MusicEnabled));
        OnPropertyChanged(nameof(Music));
        OnPropertyChanged(nameof(ScrobblerEnabled));
        OnPropertyChanged(nameof(Scrobbler));
        OnPropertyChanged(nameof(DictationEnabled));
        OnPropertyChanged(nameof(DictationActive));
        OnPropertyChanged(nameof(Dictation));
        OnPropertyChanged(nameof(AodEnabled));
        OnPropertyChanged(nameof(Aod));
        OnPropertyChanged(nameof(EdgeLight));
        OnPropertyChanged(nameof(Festive));
        OnPropertyChanged(nameof(Snow));
        OnPropertyChanged(nameof(HideInFullscreen));
        OnPropertyChanged(nameof(AnimationMode));
        OnPropertyChanged(nameof(PodLeaveDelayMs));
        OnPropertyChanged(nameof(TrayClickAction));
        OnPropertyChanged(nameof(DeveloperMode));
    }

    protected void OnPropertyChanged([CallerMemberName] string? propertyName = null)
    {
        PropertyChanged?.Invoke(this, new PropertyChangedEventArgs(propertyName));
    }
}
