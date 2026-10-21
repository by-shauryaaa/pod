using System;
using System.ComponentModel;
using System.Runtime.CompilerServices;

namespace AgyPet.Config;

public class SettingsService : INotifyPropertyChanged
{
    private static readonly Lazy<SettingsService> _instance = new(() => new SettingsService());
    public static SettingsService Instance => _instance.Value;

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

    public bool CalendarEnabled
    {
        get => _currentConfig.Calendar.Enabled;
        set { if (_currentConfig.Calendar.Enabled != value) { _currentConfig.Calendar.Enabled = value; SaveAndNotify(); } }
    }

    public CalendarSettings Calendar => _currentConfig.Calendar;

    public bool PomodoroEnabled
    {
        get => _currentConfig.Pomodoro.Enabled;
        set { if (_currentConfig.Pomodoro.Enabled != value) { _currentConfig.Pomodoro.Enabled = value; SaveAndNotify(); } }
    }

    public PomodoroSettings Pomodoro => _currentConfig.Pomodoro;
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

    // Applies a calendar settings change, saves and notifies listeners of nameof(Calendar).
    public void UpdateCalendar(Action<CalendarSettings> mutate)
    {
        bool wasEnabled = _currentConfig.Calendar.Enabled;
        mutate(_currentConfig.Calendar);
        Save();
        OnPropertyChanged(nameof(Calendar));
        if (wasEnabled != _currentConfig.Calendar.Enabled) OnPropertyChanged(nameof(CalendarEnabled));
    }

    public string Theme
    {
        get => _currentConfig.Theme;
        set { if (_currentConfig.Theme != value) { _currentConfig.Theme = value; SaveAndNotify(); } }
    }

    public void ResetToDefaults()
    {
        var fresh = new AppConfigData();
        // Preserve position coordinates if available
        fresh.Left = _currentConfig.Left;
        fresh.Top = _currentConfig.Top;
        // Calendar accounts and selections are kept: their credentials stay in Credential Manager.
        fresh.Calendar = _currentConfig.Calendar;
        fresh.Pomodoro = _currentConfig.Pomodoro;
        fresh.Downloads = _currentConfig.Downloads;
        fresh.Screenshots = _currentConfig.Screenshots;
        fresh.Music = _currentConfig.Music;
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
        OnPropertyChanged(nameof(Theme));
        OnPropertyChanged(nameof(CalendarEnabled));
        OnPropertyChanged(nameof(Calendar));
        OnPropertyChanged(nameof(PomodoroEnabled));
        OnPropertyChanged(nameof(Pomodoro));
        OnPropertyChanged(nameof(DownloadsEnabled));
        OnPropertyChanged(nameof(Downloads));
        OnPropertyChanged(nameof(ScreenshotsEnabled));
        OnPropertyChanged(nameof(Screenshots));
        OnPropertyChanged(nameof(MusicEnabled));
        OnPropertyChanged(nameof(Music));
    }

    protected void OnPropertyChanged([CallerMemberName] string? propertyName = null)
    {
        PropertyChanged?.Invoke(this, new PropertyChangedEventArgs(propertyName));
    }
}
