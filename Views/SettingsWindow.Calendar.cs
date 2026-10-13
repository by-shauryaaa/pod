using System;
using System.ComponentModel;
using System.Diagnostics;
using System.IO;
using System.Linq;
using System.Threading;
using System.Windows;
using System.Windows.Automation;
using System.Windows.Controls;
using System.Windows.Input;
using System.Windows.Media;
using AgyPet.Config;
using AgyPet.Modules;
using AgyPet.Modules.Calendar;
using AgyPet.Modules.Calendar.Google;
using AgyPet.Utils;
using Microsoft.Win32;

namespace AgyPet.Views;

// Calendar module settings page: Google setup guide, accounts, calendars, timing, privacy, sync.
public partial class SettingsWindow
{
    private bool _calendarLoading;
    private bool _guideExpanded;
    private CancellationTokenSource? _connectCts;
    private PropertyChangedEventHandler? _calendarSettingsHandler;
    private EventHandler? _calendarStatusHandler;

    private static CalendarModule? CalendarModule => ModuleRegistry.Get(Modules.Calendar.CalendarModule.ModuleId) as CalendarModule;

    private void InitializeCalendarPage()
    {
        FillCombo(ComboLookAhead, CalendarSettings.LookAheadChoices, m => m < 60 ? $"{m} minutes" : $"{m / 60} hour{(m == 60 ? "" : "s")}");
        FillCombo(ComboReminderLead, CalendarSettings.ReminderLeadChoices, m => m == 0 ? "At start" : $"{m} min before");
        FillCombo(ComboAutoExpandLead, CalendarSettings.AutoExpandLeadChoices, m => m == 0 ? "At start" : $"{m} min before");
        BuildGuide();

        _calendarSettingsHandler = (s, e) =>
        {
            if (e.PropertyName is nameof(SettingsService.Calendar) or nameof(SettingsService.CalendarEnabled)
                or nameof(SettingsService.EnableToasts) or nameof(SettingsService.ToastDoNotDisturb) or nameof(SettingsService.EnableAntigravity))
                Dispatcher.BeginInvoke(LoadCalendarSettings);
        };
        SettingsService.Instance.PropertyChanged += _calendarSettingsHandler;
        if (CalendarModule is { } module)
        {
            _calendarStatusHandler = (s, e) => Dispatcher.BeginInvoke(RefreshCalendarStatus);
            module.StatusChanged += _calendarStatusHandler;
        }
        _guideExpanded = !SettingsService.Instance.Calendar.GoogleClientConfigured;
    }

    private void DisposeCalendarPage()
    {
        if (_calendarSettingsHandler != null) SettingsService.Instance.PropertyChanged -= _calendarSettingsHandler;
        if (_calendarStatusHandler != null && CalendarModule is { } module) module.StatusChanged -= _calendarStatusHandler;
        _connectCts?.Cancel();
    }

    private static void FillCombo(ComboBox combo, int[] values, Func<int, string> label)
    {
        combo.Items.Clear();
        foreach (int v in values) combo.Items.Add(new ComboBoxItem { Content = label(v), Tag = v });
    }

    private static void SelectCombo(ComboBox combo, int value)
    {
        foreach (ComboBoxItem item in combo.Items)
        {
            if (item.Tag is int v && v == value) { combo.SelectedItem = item; return; }
        }
        // Not one of the choices (edited config): select the nearest.
        combo.SelectedItem = combo.Items.Cast<ComboBoxItem>().OrderBy(i => Math.Abs((int)i.Tag - value)).FirstOrDefault();
    }

    private void LoadCalendarSettings()
    {
        _calendarLoading = true;
        try
        {
            var settings = SettingsService.Instance;
            var c = settings.Calendar;
            SwitchModuleCalendar.IsChecked = c.Enabled;
            SwitchCalendarDetail.IsChecked = c.Enabled;
            TextPodHiddenNote.Visibility = !settings.EnableAntigravity && !settings.ShowTrayIcon ? Visibility.Visible : Visibility.Collapsed;

            SelectCombo(ComboLookAhead, c.LookAheadMinutes);
            SelectCombo(ComboReminderLead, c.ReminderLeadMinutes);
            SelectCombo(ComboAutoExpandLead, c.AutoExpandLeadMinutes);
            SwitchAutoExpand.IsChecked = c.AutoExpandEnabled;
            ComboAutoExpandLead.IsEnabled = c.AutoExpandEnabled;
            SwitchShowAllDay.IsChecked = c.ShowAllDay;
            SwitchShowBirthdays.IsChecked = c.ShowBirthdays;
            SwitchHideDeclined.IsChecked = c.HideDeclined;
            SwitchCalendarToasts.IsChecked = c.ToastsEnabled;
            SwitchPrivacy.IsChecked = c.PrivacyMode;
            TextHotkey.Text = string.IsNullOrEmpty(c.PrivacyHotkey) ? "Not set" : c.PrivacyHotkey;
            TextToastNote.Text = !settings.EnableToasts || settings.ToastDoNotDisturb
                ? "Notifications are off for agPod (General settings or Do not disturb), so reminders won't appear."
                : "A Windows notification with Join at the reminder time";

            RenderAccounts();
            RenderCalendars();
            RefreshCalendarStatus();
        }
        finally
        {
            _calendarLoading = false;
        }
    }

    private void RefreshCalendarStatus()
    {
        var module = CalendarModule;
        var c = SettingsService.Instance.Calendar;
        bool client = module?.HasClient ?? false;
        string? clientId = client ? module!.ClientId : null;

        TextSetupStatus.Text = !client ? "Not set up. Follow the steps to create your own Google client."
            : c.Accounts.Count == 0 ? $"Client configured ✓  ·  Next: connect your Google account"
            : $"Client configured ✓  ·  {c.Accounts.Count} account{(c.Accounts.Count == 1 ? "" : "s")} connected ✓";
        if (clientId != null && string.IsNullOrEmpty(TextClientId.Text)) TextClientId.Text = clientId;
        BtnRemoveClient.IsEnabled = client;
        PanelSetupGuide.Visibility = _guideExpanded ? Visibility.Visible : Visibility.Collapsed;
        BtnToggleGuide.Content = _guideExpanded ? "Hide steps" : "Show steps";
        BtnConnectAccount.IsEnabled = client && _connectCts == null;

        if (module == null) return;
        string status;
        if (!c.Enabled) status = "Turn on the module to sync.";
        else if (module.IsSyncing) status = "Syncing…";
        else
        {
            string last = module.LastSyncUtc is { } t ? $"Last synced {TimeFormatter.FormatTime(t, TimeZoneInfo.Local, System.Globalization.CultureInfo.CurrentCulture)}" : "Not synced yet";
            status = module.LastProblem switch
            {
                SyncProblem.Network => $"{last}. Couldn't reach Google; showing saved events.",
                SyncProblem.RateLimited => $"{last}. Google asked agPod to slow down; retrying shortly.",
                SyncProblem.ServerError => $"{last}. Google had a problem; retrying shortly.",
                SyncProblem.NotConfigured => "Set up Google access to sync.",
                _ => last
            };
        }
        TextSyncStatus.Text = status;
        BtnSyncNow.IsEnabled = c.Enabled && !module.IsSyncing && c.Accounts.Count > 0;

        TextHotkeyStatus.Text = string.IsNullOrEmpty(c.PrivacyHotkey) ? "No shortcut. Click the box and press a key combination."
            : module.HotkeyFailed && c.Enabled ? "That shortcut is used by another app. Choose a different one."
            : "Click the box and press a key combination to change it";
    }

    private void BuildGuide()
    {
        PanelGuideSteps.Children.Clear();
        foreach (var step in GoogleSetupGuide.Steps)
        {
            var panel = new StackPanel { Margin = new Thickness(0, 0, 0, 10) };
            panel.Children.Add(new TextBlock { Text = step.Title, FontWeight = FontWeights.SemiBold, FontSize = 12 });
            var body = new TextBlock { Text = step.Body, FontSize = 11, TextWrapping = TextWrapping.Wrap, Margin = new Thickness(0, 2, 0, 0) };
            body.SetResourceReference(TextBlock.ForegroundProperty, "SettingsTextSecondary");
            panel.Children.Add(body);
            if (step.Link != null)
            {
                var open = ActionButton(step.LinkLabel!);
                open.HorizontalAlignment = HorizontalAlignment.Left;
                open.Margin = new Thickness(0, 6, 0, 0);
                open.Tag = step.Link;
                open.Click += (s, e) => OpenExternal((string)((Button)s).Tag);
                panel.Children.Add(open);
            }
            PanelGuideSteps.Children.Add(panel);
        }

        PanelCopyValues.Children.Clear();
        var heading = new TextBlock { Text = "Copy into Google (step 3)", FontWeight = FontWeights.SemiBold, FontSize = 11, Margin = new Thickness(0, 0, 0, 4) };
        PanelCopyValues.Children.Add(heading);
        foreach (var (label, value) in new[]
        {
            ("Scope", GoogleSetupGuide.CalendarListScopeName),
            ("Scope", GoogleSetupGuide.EventsScopeName),
            ("Application home page", GoogleSetupGuide.HomepageUrl),
            ("Privacy policy link", GoogleSetupGuide.PrivacyPolicyUrl),
            ("Authorized domain", GoogleSetupGuide.AuthorizedDomain)
        })
        {
            var row = new Grid { Margin = new Thickness(0, 2, 0, 2) };
            row.ColumnDefinitions.Add(new ColumnDefinition { Width = new GridLength(140) });
            row.ColumnDefinitions.Add(new ColumnDefinition { Width = new GridLength(1, GridUnitType.Star) });
            row.ColumnDefinitions.Add(new ColumnDefinition { Width = GridLength.Auto });
            var name = new TextBlock { Text = label, FontSize = 11, VerticalAlignment = VerticalAlignment.Center };
            name.SetResourceReference(TextBlock.ForegroundProperty, "SettingsTextSecondary");
            var text = new TextBlock { Text = value, FontSize = 11, VerticalAlignment = VerticalAlignment.Center, TextTrimming = TextTrimming.CharacterEllipsis, ToolTip = value };
            Grid.SetColumn(text, 1);
            var copy = ActionButton("Copy");
            copy.Padding = new Thickness(8, 2, 8, 2);
            copy.Margin = new Thickness(8, 0, 0, 0);
            copy.Tag = value;
            copy.Click += (s, e) => CopyText((string)((Button)s).Tag);
            Grid.SetColumn(copy, 2);
            row.Children.Add(name);
            row.Children.Add(text);
            row.Children.Add(copy);
            PanelCopyValues.Children.Add(row);
        }
    }

    private void RenderAccounts()
    {
        PanelAccounts.Children.Clear();
        var c = SettingsService.Instance.Calendar;
        if (c.Accounts.Count == 0)
        {
            var none = new TextBlock { Text = "No accounts connected.", FontSize = 11, Margin = new Thickness(0, 0, 0, 6) };
            none.SetResourceReference(TextBlock.ForegroundProperty, "SettingsTextSecondary");
            PanelAccounts.Children.Add(none);
            return;
        }
        foreach (var account in c.Accounts)
        {
            var row = new Grid { Margin = new Thickness(0, 0, 0, 8) };
            row.ColumnDefinitions.Add(new ColumnDefinition { Width = new GridLength(1, GridUnitType.Star) });
            row.ColumnDefinitions.Add(new ColumnDefinition { Width = GridLength.Auto });
            row.ColumnDefinitions.Add(new ColumnDefinition { Width = GridLength.Auto });
            var info = new StackPanel { VerticalAlignment = VerticalAlignment.Center };
            info.Children.Add(new TextBlock { Text = account.Label, FontWeight = FontWeights.SemiBold, TextTrimming = TextTrimming.CharacterEllipsis });
            var status = new TextBlock { Text = AccountStatusText(account.Status), FontSize = 11, TextWrapping = TextWrapping.Wrap };
            status.SetResourceReference(TextBlock.ForegroundProperty, "SettingsTextSecondary");
            info.Children.Add(status);
            row.Children.Add(info);

            if (account.Status != CalendarAccountStatus.Connected)
            {
                var reconnect = ActionButton("Reconnect");
                reconnect.Margin = new Thickness(8, 0, 0, 0);
                reconnect.VerticalAlignment = VerticalAlignment.Center;
                reconnect.Click += BtnConnectAccount_Click;
                Grid.SetColumn(reconnect, 1);
                row.Children.Add(reconnect);
            }
            var disconnect = ActionButton("Disconnect");
            disconnect.Margin = new Thickness(8, 0, 0, 0);
            disconnect.VerticalAlignment = VerticalAlignment.Center;
            disconnect.Tag = account.Id;
            disconnect.Click += BtnDisconnectAccount_Click;
            AutomationProperties.SetName(disconnect, $"Disconnect {account.Label}");
            Grid.SetColumn(disconnect, 2);
            row.Children.Add(disconnect);
            PanelAccounts.Children.Add(row);
        }
    }

    private static string AccountStatusText(string status) => status switch
    {
        CalendarAccountStatus.Connected => "Connected",
        CalendarAccountStatus.ReconnectNeeded => "Reconnect needed. If this happens every week, your Google project may still be in Testing (step 3).",
        CalendarAccountStatus.BlockedByAdmin => "Blocked by your organization. An admin can allow your client ID under API controls → App access control.",
        CalendarAccountStatus.ScopeMissing => "Permission missing. Reconnect and keep both calendar boxes ticked.",
        CalendarAccountStatus.InvalidClient => "Google rejected the client. Check step 5, then reconnect.",
        _ => status
    };

    private void RenderCalendars()
    {
        PanelCalendars.Children.Clear();
        var c = SettingsService.Instance.Calendar;
        if (c.Calendars.Count == 0)
        {
            var none = new TextBlock { Text = "Connect an account to choose calendars.", FontSize = 11 };
            none.SetResourceReference(TextBlock.ForegroundProperty, "SettingsTextSecondary");
            PanelCalendars.Children.Add(none);
            return;
        }
        var ordered = c.Calendars.OrderBy(s => s.Order).ToList();
        foreach (var group in ordered.GroupBy(s => s.AccountId))
        {
            string label = c.Accounts.FirstOrDefault(a => a.Id == group.Key)?.Label ?? "";
            var header = new TextBlock { Text = label, FontSize = 11, FontWeight = FontWeights.SemiBold, Margin = new Thickness(0, 4, 0, 4) };
            header.SetResourceReference(TextBlock.ForegroundProperty, "SettingsTextSecondary");
            PanelCalendars.Children.Add(header);
            foreach (var sel in group)
            {
                var row = new Grid { Margin = new Thickness(0, 0, 0, 6), IsEnabled = sel.IsAvailable };
                row.ColumnDefinitions.Add(new ColumnDefinition { Width = GridLength.Auto });
                row.ColumnDefinitions.Add(new ColumnDefinition { Width = new GridLength(1, GridUnitType.Star) });
                row.ColumnDefinitions.Add(new ColumnDefinition { Width = GridLength.Auto });
                row.ColumnDefinitions.Add(new ColumnDefinition { Width = GridLength.Auto });
                row.ColumnDefinitions.Add(new ColumnDefinition { Width = GridLength.Auto });

                var swatch = new Border
                {
                    Width = 12, Height = 12, CornerRadius = new CornerRadius(3), Margin = new Thickness(0, 0, 10, 0), VerticalAlignment = VerticalAlignment.Center,
                    Background = new SolidColorBrush(TimeFormatter.ParseColor(sel.ColorHex, CalendarPresenter.DefaultChipColor))
                };
                row.Children.Add(swatch);
                string suffix = !sel.IsAvailable ? "  (no longer available)" : sel.IsPrimary ? "  (primary)" : sel.FreeBusyOnly ? "  (free/busy only)" : "";
                var name = new TextBlock { Text = sel.Name + suffix, VerticalAlignment = VerticalAlignment.Center, TextTrimming = TextTrimming.CharacterEllipsis };
                Grid.SetColumn(name, 1);
                row.Children.Add(name);

                var up = SmallButton("▲", $"Move {sel.Name} up");
                up.Click += (s, e) => MoveCalendar(sel, -1);
                up.IsEnabled = ordered.IndexOf(sel) > 0;
                Grid.SetColumn(up, 2);
                var down = SmallButton("▼", $"Move {sel.Name} down");
                down.Click += (s, e) => MoveCalendar(sel, +1);
                down.IsEnabled = ordered.IndexOf(sel) < ordered.Count - 1;
                Grid.SetColumn(down, 3);
                row.Children.Add(up);
                row.Children.Add(down);

                var toggle = new CheckBox { IsChecked = sel.Enabled, VerticalAlignment = VerticalAlignment.Center, Margin = new Thickness(12, 0, 0, 0) };
                toggle.Style = (Style)FindResource("ToggleSwitchStyle");
                AutomationProperties.SetName(toggle, $"Show {sel.Name}");
                toggle.Click += (s, e) =>
                {
                    bool on = toggle.IsChecked == true;
                    SettingsService.Instance.UpdateCalendar(cfg =>
                    {
                        var target = cfg.Calendars.FirstOrDefault(x => x.AccountId == sel.AccountId && x.CalendarId == sel.CalendarId);
                        if (target != null) target.Enabled = on;
                    });
                };
                Grid.SetColumn(toggle, 4);
                row.Children.Add(toggle);
                PanelCalendars.Children.Add(row);
            }
        }
    }

    private Button SmallButton(string glyph, string name)
    {
        var b = ActionButton(glyph, 9);
        b.Width = 26;
        b.Height = 24;
        b.Padding = new Thickness(0);
        b.Margin = new Thickness(4, 0, 0, 0);
        AutomationProperties.SetName(b, name);
        return b;
    }

    // Code-created buttons: the label is themed explicitly, because the app-wide TextBlock style
    // (black pod text) otherwise wins inside the button template.
    private Button ActionButton(string text, double fontSize = 12)
    {
        var label = new TextBlock { Text = text, FontSize = fontSize, FontWeight = FontWeights.SemiBold, FontFamily = FontFamily };
        label.SetResourceReference(TextBlock.ForegroundProperty, "SettingsTextPrimary");
        return new Button { Content = label, Style = (Style)FindResource("SettingsActionBtnStyle") };
    }

    private static void MoveCalendar(CalendarSelection sel, int delta)
    {
        SettingsService.Instance.UpdateCalendar(cfg =>
        {
            var list = cfg.Calendars.OrderBy(s => s.Order).ToList();
            int i = list.FindIndex(s => s.AccountId == sel.AccountId && s.CalendarId == sel.CalendarId);
            int j = i + delta;
            if (i < 0 || j < 0 || j >= list.Count) return;
            (list[i], list[j]) = (list[j], list[i]);
            for (int k = 0; k < list.Count; k++) list[k].Order = k;
            cfg.Calendars = list;
        });
    }

    #region Handlers

    private void SwitchModuleCalendar_Click(object sender, RoutedEventArgs e)
    {
        bool enable = (sender as CheckBox)?.IsChecked == true;
        SettingsService.Instance.CalendarEnabled = enable;
        SwitchModuleCalendar.IsChecked = enable;
        SwitchCalendarDetail.IsChecked = enable;
    }

    private void BtnOpenCalendarModule_Click(object sender, RoutedEventArgs e) => NavigateTo("calendar");

    private void BtnToggleGuide_Click(object sender, RoutedEventArgs e)
    {
        _guideExpanded = !_guideExpanded;
        RefreshCalendarStatus();
    }

    private void CalendarCombo_SelectionChanged(object sender, SelectionChangedEventArgs e)
    {
        if (_calendarLoading || _isInitializing || sender is not ComboBox { SelectedItem: ComboBoxItem { Tag: int value } } combo) return;
        SettingsService.Instance.UpdateCalendar(c =>
        {
            if (combo == ComboLookAhead)
            {
                c.LookAheadMinutes = value;
                // Reminders can't come before the card appears.
                c.ReminderLeadMinutes = Math.Min(c.ReminderLeadMinutes, value);
                c.AutoExpandLeadMinutes = Math.Min(c.AutoExpandLeadMinutes, value);
            }
            else if (combo == ComboReminderLead) c.ReminderLeadMinutes = Math.Min(value, c.LookAheadMinutes);
            else if (combo == ComboAutoExpandLead) c.AutoExpandLeadMinutes = Math.Min(value, c.LookAheadMinutes);
        });
    }

    private void CalendarSwitch_Click(object sender, RoutedEventArgs e)
    {
        if (_calendarLoading) return;
        bool on = (sender as CheckBox)?.IsChecked == true;
        SettingsService.Instance.UpdateCalendar(c =>
        {
            if (sender == SwitchAutoExpand) c.AutoExpandEnabled = on;
            else if (sender == SwitchShowAllDay) c.ShowAllDay = on;
            else if (sender == SwitchShowBirthdays) c.ShowBirthdays = on;
            else if (sender == SwitchHideDeclined) c.HideDeclined = on;
            else if (sender == SwitchCalendarToasts) c.ToastsEnabled = on;
            else if (sender == SwitchPrivacy) c.PrivacyMode = on;
        });
        // Declined events are filtered at sync time, so resync to apply the change.
        if (sender == SwitchHideDeclined && CalendarModule is { } module) _ = module.SyncNowAsync();
    }

    private void TextHotkey_PreviewKeyDown(object sender, KeyEventArgs e)
    {
        e.Handled = true;
        var key = e.Key == Key.System ? e.SystemKey : e.Key;
        if (key is Key.Tab or Key.Escape && Keyboard.Modifiers == ModifierKeys.None) { e.Handled = key == Key.Escape; return; }
        string? gesture = GlobalHotkeys.Format(Keyboard.Modifiers, key);
        if (gesture == null)
        {
            TextHotkeyStatus.Text = "Use at least one of Ctrl, Alt, Shift or Win with a key.";
            return;
        }
        SettingsService.Instance.UpdateCalendar(c => c.PrivacyHotkey = gesture);
    }

    private void BtnClearHotkey_Click(object sender, RoutedEventArgs e) =>
        SettingsService.Instance.UpdateCalendar(c => c.PrivacyHotkey = "");

    private async void BtnSaveClient_Click(object sender, RoutedEventArgs e)
    {
        if (CalendarModule is not { } module) return;
        var client = new OAuthClient { ClientId = TextClientId.Text.Trim(), ClientSecret = TextClientSecret.Password.Trim() };
        if (!ConfirmClientChange(module, client.ClientId)) return;
        string? error = await module.SaveClientAsync(client);
        TextClientSecret.Clear();
        ShowMessage(TextClientMessage, error ?? "Client saved. Next: connect your Google account.");
        RefreshCalendarStatus();
    }

    private async void BtnImportClient_Click(object sender, RoutedEventArgs e)
    {
        if (CalendarModule is not { } module) return;
        var dialog = new OpenFileDialog
        {
            Title = "Import Google OAuth client",
            Filter = "Google client file (*.json)|*.json",
            InitialDirectory = Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.UserProfile), "Downloads")
        };
        if (dialog.ShowDialog(this) != true) return;
        string json;
        try
        {
            var info = new FileInfo(dialog.FileName);
            if (info.Length > 64 * 1024) { ShowMessage(TextClientMessage, "That file is too large to be a Google client file."); return; }
            json = File.ReadAllText(dialog.FileName);
        }
        catch (Exception ex) when (ex is IOException or UnauthorizedAccessException)
        {
            ShowMessage(TextClientMessage, "Couldn't read that file.");
            return;
        }
        if (!OAuthClientStore.TryParseJson(json, out var client, out var parseError))
        {
            ShowMessage(TextClientMessage, parseError);
            return;
        }
        if (!ConfirmClientChange(module, client!.ClientId)) return;
        string? error = await module.SaveClientAsync(client);
        TextClientId.Text = client.ClientId;
        TextClientSecret.Clear();
        ShowMessage(TextClientMessage, error ?? $"Client imported. You can now delete {Path.GetFileName(dialog.FileName)} from your Downloads. Next: connect your Google account.");
        RefreshCalendarStatus();
    }

    private bool ConfirmClientChange(CalendarModule module, string newClientId)
    {
        var current = module.ClientId;
        if (current == null || current == newClientId || SettingsService.Instance.Calendar.Accounts.Count == 0) return true;
        return MessageBox.Show(this,
            "Changing the Google client disconnects every connected account. You'll need to connect them again.\n\nContinue?",
            "Change Google client", MessageBoxButton.YesNo, MessageBoxImage.Question, MessageBoxResult.No) == MessageBoxResult.Yes;
    }

    private async void BtnRemoveClient_Click(object sender, RoutedEventArgs e)
    {
        if (CalendarModule is not { } module) return;
        if (MessageBox.Show(this,
                "Remove the Google client from agPod? This also disconnects every account and deletes saved calendar events.",
                "Remove Google client", MessageBoxButton.YesNo, MessageBoxImage.Question, MessageBoxResult.No) != MessageBoxResult.Yes) return;
        await module.RemoveClientAsync();
        TextClientId.Clear();
        TextClientSecret.Clear();
        _guideExpanded = true;
        ShowMessage(TextClientMessage, "Client removed.");
        LoadCalendarSettings();
    }

    private async void BtnConnectAccount_Click(object sender, RoutedEventArgs e)
    {
        if (CalendarModule is not { } module || _connectCts != null) return;
        _connectCts = new CancellationTokenSource();
        BtnConnectAccount.IsEnabled = false;
        BtnCancelConnect.Visibility = Visibility.Visible;
        ShowMessage(TextConnectMessage, "Opening your browser… Finish signing in there. If Google says \"Access blocked\", your organization doesn't allow this app.");
        string? error;
        try
        {
            error = await module.ConnectAccountAsync(_connectCts.Token);
        }
        finally
        {
            _connectCts.Dispose();
            _connectCts = null;
            BtnCancelConnect.Visibility = Visibility.Collapsed;
        }
        ShowMessage(TextConnectMessage, error ?? "Connected. Your primary calendar is on; turn on others below.");
        if (error == null && !SettingsService.Instance.CalendarEnabled) SettingsService.Instance.CalendarEnabled = true;
        LoadCalendarSettings();
    }

    private void BtnCancelConnect_Click(object sender, RoutedEventArgs e) => _connectCts?.Cancel();

    private async void BtnDisconnectAccount_Click(object sender, RoutedEventArgs e)
    {
        if (CalendarModule is not { } module || sender is not Button { Tag: string accountId }) return;
        string label = SettingsService.Instance.Calendar.Accounts.FirstOrDefault(a => a.Id == accountId)?.Label ?? "this account";
        if (MessageBox.Show(this, $"Disconnect {label}? agPod's access is revoked and its saved events are deleted.",
                "Disconnect account", MessageBoxButton.YesNo, MessageBoxImage.Question, MessageBoxResult.No) != MessageBoxResult.Yes) return;
        await module.DisconnectAccountAsync(accountId);
        LoadCalendarSettings();
    }

    private async void BtnRefreshCalendars_Click(object sender, RoutedEventArgs e)
    {
        if (CalendarModule is { } module) await module.SyncNowAsync(refreshLists: true);
    }

    private async void BtnSyncNow_Click(object sender, RoutedEventArgs e)
    {
        if (CalendarModule is { } module) await module.SyncNowAsync();
    }

    private void DemoCalendar_Click(object sender, RoutedEventArgs e)
    {
        if (sender is Button { Tag: string tag } && Enum.TryParse<CalendarDemoKind>(tag, out var kind))
            CalendarModule?.ShowDemo(kind);
    }

    #endregion

    private static void ShowMessage(TextBlock target, string text)
    {
        target.Text = text;
        target.Visibility = string.IsNullOrEmpty(text) ? Visibility.Collapsed : Visibility.Visible;
    }

    private static void OpenExternal(string url)
    {
        try { Process.Start(new ProcessStartInfo(url) { UseShellExecute = true }); }
        catch (Exception ex) when (ex is System.ComponentModel.Win32Exception or InvalidOperationException) { }
    }

    private static void CopyText(string text)
    {
        try { Clipboard.SetText(text); }
        catch (System.Runtime.InteropServices.COMException) { }
    }
}
