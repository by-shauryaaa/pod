using System;
using System.Diagnostics;
using System.IO;
using System.Runtime.InteropServices;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Media;
using Microsoft.Win32;
using AgyPet.Config;
using AgyPet.Install;
using AgyPet.Native;
using AgyPet.State;
using AgyPet.Utils;

namespace AgyPet.Views;

public partial class SettingsWindow : Window
{
    [DllImport("dwmapi.dll", PreserveSig = true)]
    private static extern int DwmSetWindowAttribute(IntPtr hwnd, int attr, ref int attrValue, int attrSize);

    [DllImport("user32.dll")]
    private static extern bool SetWindowPos(IntPtr hWnd, IntPtr hWndInsertAfter, int X, int Y, int cx, int cy, uint uFlags);

    private const int DWMWA_USE_IMMERSIVE_DARK_MODE_BEFORE_20H1 = 19;
    private const int DWMWA_USE_IMMERSIVE_DARK_MODE = 20;
    private const uint SWP_NOMOVE = 0x0002;
    private const uint SWP_NOSIZE = 0x0001;
    private const uint SWP_NOZORDER = 0x0004;
    private const uint SWP_FRAMECHANGED = 0x0020;

    private readonly UserPreferenceChangedEventHandler _userPrefChangedHandler;
    private readonly EventHandler<AppConfigData> _configChangedHandler;
    private bool _isInitializing = true;

    public SettingsWindow()
    {
        InitializeComponent();

        _userPrefChangedHandler = (s, e) =>
        {
            Dispatcher.Invoke(() => ApplySettingsTheme(ThemeHelper.IsDarkTheme()));
        };
        SystemEvents.UserPreferenceChanged += _userPrefChangedHandler;

        _configChangedHandler = (s, cfg) =>
        {
            Dispatcher.Invoke(() => ApplySettingsTheme(ThemeHelper.IsDarkTheme()));
        };
        SettingsService.Instance.ConfigChanged += _configChangedHandler;

        ApplySettingsTheme(ThemeHelper.IsDarkTheme());
        InitializeCalendarPage();
        InitializeCaptivePortalPage();
        InitializePomodoroPage();
        InitializeDownloadsPage();
        InitializeScreenshotsPage();
        InitializeMusicPage();
        InitializeScrobblerPage();
        InitializeAodPage();
        LoadAllSettings();
        _isInitializing = false;
    }

    protected override void OnSourceInitialized(EventArgs e)
    {
        base.OnSourceInitialized(e);
        UpdateTitleBarTheme(ThemeHelper.IsDarkTheme());
    }

    protected override void OnClosed(EventArgs e)
    {
        SystemEvents.UserPreferenceChanged -= _userPrefChangedHandler;
        SettingsService.Instance.ConfigChanged -= _configChangedHandler;
        DisposeCalendarPage();
        DisposeCaptivePortalPage();
        DisposePomodoroPage();
        DisposeDownloadsPage();
        DisposeScreenshotsPage();
        DisposeMusicPage();
        DisposeScrobblerPage();
        DisposeAodPage();
        base.OnClosed(e);
    }

    private void UpdateTitleBarTheme(bool isDark)
    {
        try
        {
            IntPtr hwnd = new System.Windows.Interop.WindowInteropHelper(this).Handle;
            if (hwnd == IntPtr.Zero) return;
            int darkMode = isDark ? 1 : 0;
            int hr = DwmSetWindowAttribute(hwnd, DWMWA_USE_IMMERSIVE_DARK_MODE, ref darkMode, sizeof(int));
            if (hr != 0)
            {
                DwmSetWindowAttribute(hwnd, DWMWA_USE_IMMERSIVE_DARK_MODE_BEFORE_20H1, ref darkMode, sizeof(int));
            }
            SetWindowPos(hwnd, IntPtr.Zero, 0, 0, 0, 0, SWP_NOMOVE | SWP_NOSIZE | SWP_NOZORDER | SWP_FRAMECHANGED);
        }
        catch { }
    }

    private void ApplySettingsTheme(bool isDark)
    {
        UpdateTitleBarTheme(isDark);
        if (isDark)
        {
            Resources["SettingsWindowBackground"] = new SolidColorBrush(Color.FromRgb(0x20, 0x20, 0x20));
            Resources["SettingsSidebarBackground"] = new SolidColorBrush(Color.FromRgb(0x28, 0x28, 0x28));
            Resources["SettingsSidebarHover"] = new SolidColorBrush(Color.FromRgb(0x35, 0x35, 0x35));
            Resources["SettingsSidebarSelected"] = new SolidColorBrush(Color.FromRgb(0x3D, 0x3D, 0x3D));
            Resources["SettingsCardBackground"] = new SolidColorBrush(Color.FromRgb(0x2B, 0x2B, 0x2B));
            Resources["SettingsCardBorder"] = new SolidColorBrush(Color.FromRgb(0x38, 0x38, 0x38));
            Resources["SettingsTextPrimary"] = new SolidColorBrush(Color.FromRgb(0xFF, 0xFF, 0xFF));
            Resources["SettingsTextSecondary"] = new SolidColorBrush(Color.FromRgb(0xA6, 0xA6, 0xA6));
            Resources["SettingsAccent"] = new SolidColorBrush(Color.FromRgb(0x4C, 0xC2, 0xFF));
            Resources["SettingsAccentHover"] = new SolidColorBrush(Color.FromRgb(0x60, 0xCD, 0xFF));
            Resources["SettingsButtonBackground"] = new SolidColorBrush(Color.FromRgb(0x33, 0x33, 0x33));
            Resources["SettingsButtonBorder"] = new SolidColorBrush(Color.FromRgb(0x48, 0x48, 0x48));
            Resources["SettingsButtonHover"] = new SolidColorBrush(Color.FromRgb(0x3E, 0x3E, 0x3E));
            Resources["SettingsSwitchTrackOff"] = new SolidColorBrush(Color.FromRgb(0x9A, 0x9A, 0x9A));
        }
        else
        {
            Resources["SettingsWindowBackground"] = new SolidColorBrush(Color.FromRgb(0xF3, 0xF3, 0xF3));
            Resources["SettingsSidebarBackground"] = new SolidColorBrush(Color.FromRgb(0xEB, 0xEB, 0xEB));
            Resources["SettingsSidebarHover"] = new SolidColorBrush(Color.FromRgb(0xE2, 0xE2, 0xE2));
            Resources["SettingsSidebarSelected"] = new SolidColorBrush(Color.FromRgb(0xD8, 0xD8, 0xD8));
            Resources["SettingsCardBackground"] = new SolidColorBrush(Color.FromRgb(0xFF, 0xFF, 0xFF));
            Resources["SettingsCardBorder"] = new SolidColorBrush(Color.FromRgb(0xE5, 0xE5, 0xE5));
            Resources["SettingsTextPrimary"] = new SolidColorBrush(Color.FromRgb(0x1F, 0x1F, 0x1F));
            Resources["SettingsTextSecondary"] = new SolidColorBrush(Color.FromRgb(0x66, 0x66, 0x66));
            Resources["SettingsAccent"] = new SolidColorBrush(Color.FromRgb(0x00, 0x67, 0xC0));
            Resources["SettingsAccentHover"] = new SolidColorBrush(Color.FromRgb(0x18, 0x7B, 0xD0));
            Resources["SettingsButtonBackground"] = new SolidColorBrush(Color.FromRgb(0xFB, 0xFB, 0xFB));
            Resources["SettingsButtonBorder"] = new SolidColorBrush(Color.FromRgb(0xCC, 0xCC, 0xCC));
            Resources["SettingsButtonHover"] = new SolidColorBrush(Color.FromRgb(0xF0, 0xF0, 0xF0));
            Resources["SettingsSwitchTrackOff"] = new SolidColorBrush(Color.FromRgb(0x7A, 0x7A, 0x7A));
        }
    }

    private void LoadAllSettings()
    {
        var settings = SettingsService.Instance;

        // General
        SwitchLaunchStartup.IsChecked = ReadRegistryStartupState();
        SwitchShowTray.IsChecked = settings.ShowTrayIcon;
        SelectComboTheme(settings.Theme);

        // Appearance
        int opacityPercent = (int)Math.Round(settings.Opacity * 100);
        SliderOpacity.Value = opacityPercent;
        TextOpacityValue.Text = $"{opacityPercent}%";

        SelectComboPosition(settings.PositionPreset);
        SwitchAllowDragging.IsChecked = settings.AllowDragging;

        // Modules
        SwitchModuleAntigravity.IsChecked = settings.EnableAntigravity;
        SwitchAntigravityDetail.IsChecked = settings.EnableAntigravity;

        // Calendar Module
        LoadCalendarSettings();
        LoadCaptivePortalSettings();
        LoadPomodoroSettings();
        LoadDownloadsSettings();
        LoadScreenshotsSettings();
        LoadMusicSettings();
        LoadScrobblerSettings();

        // Antigravity Module Details
        RefreshHookStatus();
        SwitchNativeApprovals.IsChecked = settings.EnableNativeApprovals;
        SwitchAntigravityAnimatedGradient.IsChecked = settings.AntigravityAnimatedGradient;
        RefreshApprovalStatus();

        // Demo
        UpdateDemoActiveBanner();

        // About
        TextConfigPath.Text = PetConfig.GetConfigPath();
        TextAppVersion.Text = typeof(SettingsWindow).Assembly.GetName().Version?.ToString(3) ?? "1.0.0";
        TextRuntimeVersion.Text = RuntimeInformation.FrameworkDescription;
        TextAntigravityVersion.Text = DetectAntigravityVersion();
    }

    public void NavigateTo(string pageName)
    {
        PageGeneral.Visibility = Visibility.Collapsed;
        PageAppearance.Visibility = Visibility.Collapsed;
        PageModules.Visibility = Visibility.Collapsed;
        PageAntigravityModule.Visibility = Visibility.Collapsed;
        PageCalendarModule.Visibility = Visibility.Collapsed;
        PagePomodoroModule.Visibility = Visibility.Collapsed;
        _captivePortalPage.Visibility = Visibility.Collapsed;
        _downloadsPage.Visibility = Visibility.Collapsed;
        _screenshotsPage.Visibility = Visibility.Collapsed;
        _musicPage.Visibility = Visibility.Collapsed;
        _scrobblerPage.Visibility = Visibility.Collapsed;
        _aodPage.Visibility = Visibility.Collapsed;
        PageDemo.Visibility = Visibility.Collapsed;
        PageAbout.Visibility = Visibility.Collapsed;

        NavGeneral.IsChecked = false;
        NavAppearance.IsChecked = false;
        NavModules.IsChecked = false;
        NavAod.IsChecked = false;
        NavDemo.IsChecked = false;
        NavAbout.IsChecked = false;

        switch (pageName.ToLowerInvariant())
        {
            case "captiveportal":
                _captivePortalPage.Visibility = Visibility.Visible;
                NavModules.IsChecked = true;
                LoadCaptivePortalSettings();
                break;
            case "scrobbler":
                _scrobblerPage.Visibility = Visibility.Visible;
                NavModules.IsChecked = true;
                LoadScrobblerSettings();
                break;
            case "screenshots":
                _screenshotsPage.Visibility = Visibility.Visible;
                NavModules.IsChecked = true;
                ScreenshotsModule?.RetryFolder();
                LoadScreenshotsSettings();
                break;
            case "music":
                _musicPage.Visibility = Visibility.Visible;
                NavModules.IsChecked = true;
                LoadMusicSettings();
                break;
            case "downloads":
                _downloadsPage.Visibility = Visibility.Visible;
                NavModules.IsChecked = true;
                DownloadsModule?.RetryFolder();
                LoadDownloadsSettings();
                break;
            case "aod":
                _aodPage.Visibility = Visibility.Visible;
                NavAod.IsChecked = true;
                LoadAodSettings();
                break;
            case "appearance":
                PageAppearance.Visibility = Visibility.Visible;
                NavAppearance.IsChecked = true;
                break;
            case "modules":
                PageModules.Visibility = Visibility.Visible;
                NavModules.IsChecked = true;
                break;
            case "antigravity":
                PageAntigravityModule.Visibility = Visibility.Visible;
                NavModules.IsChecked = true;
                RefreshHookStatus();
                RefreshApprovalStatus();
                break;
            case "pomodoro":
                PagePomodoroModule.Visibility = Visibility.Visible;
                NavModules.IsChecked = true;
                LoadPomodoroSettings();
                break;
            case "calendar":
                PageCalendarModule.Visibility = Visibility.Visible;
                NavModules.IsChecked = true;
                LoadCalendarSettings();
                break;
            case "demo":
                PageDemo.Visibility = Visibility.Visible;
                NavDemo.IsChecked = true;
                UpdateDemoActiveBanner();
                break;
            case "about":
                PageAbout.Visibility = Visibility.Visible;
                NavAbout.IsChecked = true;
                break;
            case "general":
            default:
                PageGeneral.Visibility = Visibility.Visible;
                NavGeneral.IsChecked = true;
                SwitchLaunchStartup.IsChecked = ReadRegistryStartupState();
                break;
        }
    }

    #region Navigation Handlers
    private void NavGeneral_Click(object sender, RoutedEventArgs e) => NavigateTo("general");
    private void NavAppearance_Click(object sender, RoutedEventArgs e) => NavigateTo("appearance");
    private void NavModules_Click(object sender, RoutedEventArgs e) => NavigateTo("modules");
    private void NavAod_Click(object sender, RoutedEventArgs e) => NavigateTo("aod");
    private void NavDemo_Click(object sender, RoutedEventArgs e) => NavigateTo("demo");
    private void NavAbout_Click(object sender, RoutedEventArgs e) => NavigateTo("about");
    private void BtnOpenAntigravityModule_Click(object sender, RoutedEventArgs e) => NavigateTo("antigravity");
    private void BtnBackToModules_Click(object sender, RoutedEventArgs e) => NavigateTo("modules");
    #endregion

    #region General Page Logic
    private static bool ReadRegistryStartupState() => StartupRegistration.IsEnabled();

    private void SwitchLaunchStartup_Click(object sender, RoutedEventArgs e)
    {
        StartupRegistration.SetEnabled(SwitchLaunchStartup.IsChecked == true);
    }

    private void SwitchShowTray_Click(object sender, RoutedEventArgs e)
    {
        SettingsService.Instance.ShowTrayIcon = SwitchShowTray.IsChecked == true;
    }

    private void SelectComboTheme(string theme)
    {
        foreach (ComboBoxItem item in ComboTheme.Items)
        {
            if (string.Equals(item.Content?.ToString(), theme, StringComparison.OrdinalIgnoreCase))
            {
                ComboTheme.SelectedItem = item;
                return;
            }
        }
        ComboTheme.SelectedIndex = 0; // "System"
    }

    private void ComboTheme_SelectionChanged(object sender, SelectionChangedEventArgs e)
    {
        if (_isInitializing || ComboTheme.SelectedItem is not ComboBoxItem item) return;
        string theme = item.Content?.ToString() ?? "System";
        SettingsService.Instance.Theme = theme;
        ApplySettingsTheme(ThemeHelper.IsDarkTheme());
    }
    #endregion

    #region Appearance Page Logic
    private void SliderOpacity_ValueChanged(object sender, RoutedPropertyChangedEventArgs<double> e)
    {
        if (_isInitializing) return;
        int pct = (int)Math.Round(SliderOpacity.Value);
        TextOpacityValue.Text = $"{pct}%";
        SettingsService.Instance.Opacity = pct / 100.0;
    }

    private void SelectComboPosition(string preset)
    {
        foreach (ComboBoxItem item in ComboPosition.Items)
        {
            if (string.Equals(item.Content?.ToString(), preset, StringComparison.OrdinalIgnoreCase))
            {
                ComboPosition.SelectedItem = item;
                return;
            }
        }
        // Custom
        ComboPosition.SelectedIndex = 3;
    }

    private void ComboPosition_SelectionChanged(object sender, SelectionChangedEventArgs e)
    {
        if (_isInitializing) return;
        if (ComboPosition.SelectedItem is ComboBoxItem item)
        {
            string chosen = item.Content?.ToString() ?? "Top centre";
            if (chosen != "Custom")
            {
                SettingsService.Instance.PositionPreset = chosen;
            }
        }
    }

    private void SwitchAllowDragging_Click(object sender, RoutedEventArgs e)
    {
        SettingsService.Instance.AllowDragging = SwitchAllowDragging.IsChecked == true;
    }
    #endregion

    #region Modules Page Logic
    private void SwitchModuleAntigravity_Click(object sender, RoutedEventArgs e)
    {
        bool enable = (sender as CheckBox)?.IsChecked == true;
        SettingsService.Instance.EnableAntigravity = enable;
        SwitchModuleAntigravity.IsChecked = enable;
        TextPodHiddenNote.Visibility = !enable && !SettingsService.Instance.ShowTrayIcon ? Visibility.Visible : Visibility.Collapsed;
        SwitchAntigravityDetail.IsChecked = enable;
    }

    private void RefreshHookStatus()
    {
        var (statusText, _) = HookInstaller.GetDetailedStatus(PetStateManager.Instance.LastHookEventTime);
        TextHookStatus.Text = statusText;
    }

    private void BtnRepairHooks_Click(object sender, RoutedEventArgs e)
    {
        var (ok, msg) = HookInstaller.Install();
        RefreshHookStatus();
        MessageBox.Show(this, msg, ok ? "Hooks Repaired" : "Repair Failed", MessageBoxButton.OK,
            ok ? MessageBoxImage.Information : MessageBoxImage.Warning);
    }

    private void SwitchNativeApprovals_Click(object sender, RoutedEventArgs e)
    {
        SettingsService.Instance.EnableNativeApprovals = SwitchNativeApprovals.IsChecked == true;
        RefreshApprovalStatus();
    }

    private void SwitchAntigravityAnimatedGradient_Click(object sender, RoutedEventArgs e)
    {
        SettingsService.Instance.AntigravityAnimatedGradient = SwitchAntigravityAnimatedGradient.IsChecked == true;
    }

    private void RefreshApprovalStatus()
    {
        if (!SettingsService.Instance.EnableNativeApprovals)
        {
            TextApprovalStatus.Text = "Status: Disabled (notify-only layout)";
            return;
        }

        TextApprovalStatus.Text = "Status: Checking...";
        System.Threading.Tasks.Task.Run(async () =>
        {
            try
            {
                using var cts = new System.Threading.CancellationTokenSource(TimeSpan.FromSeconds(3));
                var endpoints = await NativeApi.DiscoverAsync(cts.Token);
                string status;
                if (endpoints.Length == 0)
                {
                    status = "Status: Unavailable: Antigravity is not running";
                }
                else
                {
                    var (canRespond, reason) = NativeApprovalMonitor.GetServerCapability(endpoints[0]);
                    status = canRespond ? "Status: Working" : $"Status: Unavailable: {reason ?? "Antigravity binary unverified"}";
                }

                _ = Dispatcher.BeginInvoke(() => TextApprovalStatus.Text = status);
            }
            catch (Exception ex)
            {
                _ = Dispatcher.BeginInvoke(() => TextApprovalStatus.Text = $"Status: Unavailable ({ex.Message})");
            }
        });
    }
    #endregion

    #region Demo Page Logic
    private void UpdateDemoActiveBanner()
    {
        BannerDemoActive.Visibility = PetStateManager.Instance.IsDemoMode ? Visibility.Visible : Visibility.Collapsed;
        SwitchCycleDemo.IsChecked = GetMainWindow()?.IsDemoCycling ?? false;
    }

    private MainWindow? GetMainWindow() => Application.Current.MainWindow as MainWindow;

    private void DemoReadyCollapsed_Click(object sender, RoutedEventArgs e) { PetStateManager.Instance.ShowReadyDemo(false); UpdateDemoActiveBanner(); }
    private void DemoReadyExpanded_Click(object sender, RoutedEventArgs e) { PetStateManager.Instance.ShowReadyDemo(true); UpdateDemoActiveBanner(); }
    private void DemoWorkingCollapsed_Click(object sender, RoutedEventArgs e) { PetStateManager.Instance.ShowWorkingCollapsedDemo(); UpdateDemoActiveBanner(); }
    private void DemoWorkingExpanded_Click(object sender, RoutedEventArgs e) { PetStateManager.Instance.ShowWorkingExpandedDemo(); UpdateDemoActiveBanner(); }
    private void DemoApproval_Click(object sender, RoutedEventArgs e) { PetStateManager.Instance.ShowApprovalDemo(); UpdateDemoActiveBanner(); }
    private void DemoApprovalTruncated_Click(object sender, RoutedEventArgs e) { PetStateManager.Instance.ShowApprovalTruncatedDemo(); UpdateDemoActiveBanner(); }
    private void DemoDoneCollapsed_Click(object sender, RoutedEventArgs e) { PetStateManager.Instance.ShowDoneDemo(false); UpdateDemoActiveBanner(); }
    private void DemoDoneExpanded_Click(object sender, RoutedEventArgs e) { PetStateManager.Instance.ShowDoneDemo(true); UpdateDemoActiveBanner(); }
    private void DemoErrorCollapsed_Click(object sender, RoutedEventArgs e) { PetStateManager.Instance.ShowErrorDemo(false); UpdateDemoActiveBanner(); }
    private void DemoErrorExpanded_Click(object sender, RoutedEventArgs e) { PetStateManager.Instance.ShowErrorDemo(true); UpdateDemoActiveBanner(); }
    private void DemoQuotaCollapsed_Click(object sender, RoutedEventArgs e) { PetStateManager.Instance.ShowQuotaReachedDemo(false); UpdateDemoActiveBanner(); }
    private void DemoQuotaExpanded_Click(object sender, RoutedEventArgs e) { PetStateManager.Instance.ShowQuotaReachedDemo(true); UpdateDemoActiveBanner(); }

    private void SwitchCycleDemo_Click(object sender, RoutedEventArgs e)
    {
        var mw = GetMainWindow();
        if (mw == null) return;

        if (SwitchCycleDemo.IsChecked == true)
        {
            mw.StartDemoCycle();
        }
        else
        {
            mw.StopDemoCycle();
        }
        UpdateDemoActiveBanner();
    }

    private void BtnStopDemo_Click(object sender, RoutedEventArgs e)
    {
        var mw = GetMainWindow();
        mw?.StopDemoCycle();
        PetStateManager.Instance.ResetToReady();
        CalendarModule?.StopDemo();
        PomodoroModule?.StopDemo();
        DownloadsModule?.StopDemo();
        ScreenshotsModule?.StopDemo();
        MusicModule?.StopDemo();
        ScrobblerModule?.StopDemo();
        UpdateDemoActiveBanner();
    }
    #endregion

    #region About Page Logic
    private void BtnOpenConfigFile_Click(object sender, RoutedEventArgs e)
    {
        try
        {
            string path = PetConfig.GetConfigPath();
            if (!File.Exists(path))
            {
                PetConfig.Save(SettingsService.Instance.CurrentConfig);
            }
            Process.Start(new ProcessStartInfo(path) { UseShellExecute = true });
        }
        catch (Exception ex)
        {
            MessageBox.Show(this, $"Could not open configuration file: {ex.Message}", "Error", MessageBoxButton.OK, MessageBoxImage.Warning);
        }
    }

    private void BtnShowConfigInFolder_Click(object sender, RoutedEventArgs e)
    {
        try
        {
            string path = PetConfig.GetConfigPath();
            if (!File.Exists(path))
            {
                PetConfig.Save(SettingsService.Instance.CurrentConfig);
            }
            Process.Start("explorer.exe", $"/select,\"{path}\"");
        }
        catch (Exception ex)
        {
            MessageBox.Show(this, $"Could not show folder: {ex.Message}", "Error", MessageBoxButton.OK, MessageBoxImage.Warning);
        }
    }

    private static string DetectAntigravityVersion() => AntigravityProbe.DetectVersion();

    private void BtnResetSettings_Click(object sender, RoutedEventArgs e)
    {
        var result = MessageBox.Show(this,
            "Are you sure you want to reset all settings to defaults?\n\nThis will restore default window position, opacity and options, but will not remove Antigravity hooks.",
            "Reset Settings",
            MessageBoxButton.YesNo,
            MessageBoxImage.Question);

        if (result == MessageBoxResult.Yes)
        {
            SettingsService.Instance.ResetToDefaults();
            LoadAllSettings();
            MessageBox.Show(this, "Settings restored to defaults.", "Reset Complete", MessageBoxButton.OK, MessageBoxImage.Information);
        }
    }
    #endregion
}
