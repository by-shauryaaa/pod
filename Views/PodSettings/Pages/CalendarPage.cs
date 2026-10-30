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
using AgyPet.Controls;
using AgyPet.Modules;
using AgyPet.Modules.Calendar;
using AgyPet.Modules.Calendar.Google;
using AgyPet.Utils;
using Microsoft.Win32;

namespace AgyPet.Views.PodSettings.Pages;

public sealed class CalendarPage : SettingsPage
{
    public override string Id => "calendar";

    private readonly Action<string, string?> _navigate;
    private readonly StackPanel _mainStack;
    private readonly CheckBox _enableSwitch;

    // Google access controls
    private TextBlock _setupStatusTb = null!;
    private System.Windows.Controls.Button _toggleGuideBtn = null!;
    private StackPanel _expandedGuideBlock = null!;
    private TextBox _clientIdTb = null!;
    private PasswordBox _clientSecretPb = null!;
    private System.Windows.Controls.Button _removeClientBtn = null!;
    private TextBlock _clientMessageTb = null!;
    private bool _guideExpanded;

    // Accounts controls
    private Border _accountsCard = null!;
    private System.Windows.Controls.Button _connectAccountBtn = null!;
    private System.Windows.Controls.Button _cancelConnectBtn = null!;
    private TextBlock _connectMessageTb = null!;
    private CancellationTokenSource? _connectCts;

    // Calendars controls
    private Border _calendarsCard = null!;

    // When events appear controls
    private ComboBox _autoExpandLeadSelect = null!;
    private CheckBox _autoExpandSwitch = null!;

    // Sync controls
    private TextBlock _syncStatusTb = null!;
    private System.Windows.Controls.Button _syncNowBtn = null!;

    // Notification note
    private TextBlock _toastNoteTb = null!;

    // Preview states container
    private StackPanel? _previewSection;

    private PropertyChangedEventHandler? _settingsHandler;
    private EventHandler? _statusHandler;
    private bool _loading;

    private static CalendarModule? CalendarModule => ModuleRegistry.Get(CalendarModule.ModuleId) as CalendarModule;

    public CalendarPage(Action<string> navigate) : this((p, _) => navigate(p)) { }

    public CalendarPage(Action<string, string?> navigate)
    {
        _navigate = navigate;

        var modInfo = new ModInfo(
            "calendar",
            "Calendar",
            "Your Google Calendar events, with one-click Join. Read-only: agPod never changes events.",
            ModColors.Calendar,
            SettingsIcons.Calendar);

        _enableSwitch = (CheckBox)SettingsUi.Switch(SettingsService.Instance.CalendarEnabled, on =>
        {
            if (_loading) return;
            SettingsService.Instance.CalendarEnabled = on;
            RefreshCalendarStatus();
        }, "Enable Calendar");

        var (root, body) = SettingsUi.ModPage(modInfo, _enableSwitch);
        _mainStack = body;
        Content = root;

        _guideExpanded = !SettingsService.Instance.Calendar.GoogleClientConfigured;

        BuildGoogleAccessSection();
        BuildAccountsSection();
        BuildCalendarsSection();
        BuildTimingSection();
        BuildMiniSection();
        BuildNotificationsSection();
        BuildPrivacySection();
        BuildSyncSection();
        BuildPreviewStatesSection();

        RefreshCalendarStatus();
        RenderAccounts();
        RenderCalendars();
    }

    private void BuildGoogleAccessSection()
    {
        _setupStatusTb = SettingsUi.CreateTextBlock("", 12, FontWeights.Medium, "Ps.TextSecondary");

        _toggleGuideBtn = SettingsUi.Button(
            _guideExpanded ? "Hide steps" : "Show steps",
            () =>
            {
                _guideExpanded = !_guideExpanded;
                _expandedGuideBlock.Visibility = _guideExpanded ? Visibility.Visible : Visibility.Collapsed;
                _toggleGuideBtn.Content = _guideExpanded ? "Hide steps" : "Show steps";
            });

        var setupRow = SettingsUi.Row(
            "Set up Google access",
            _setupStatusTb,
            _toggleGuideBtn);

        // Expanded guide block (inside same card)
        _expandedGuideBlock = new StackPanel
        {
            Margin = new Thickness(16, 0, 16, 16),
            Visibility = _guideExpanded ? Visibility.Visible : Visibility.Collapsed
        };

        // Steps
        foreach (var step in GoogleSetupGuide.Steps)
        {
            var stepPanel = new StackPanel { Margin = new Thickness(0, 0, 0, 10) };
            var title = SettingsUi.CreateTextBlock(step.Title, 13, FontWeights.SemiBold, "Ps.Text");
            var body = SettingsUi.CreateTextBlock(step.Body, 12, FontWeights.Medium, "Ps.TextSecondary");
            body.TextWrapping = TextWrapping.Wrap;
            body.Margin = new Thickness(0, 2, 0, 0);
            stepPanel.Children.Add(title);
            stepPanel.Children.Add(body);

            if (step.Link != null)
            {
                var linkBtn = SettingsUi.Button(step.LinkLabel ?? "Open", () => OpenExternal(step.Link));
                linkBtn.HorizontalAlignment = HorizontalAlignment.Left;
                linkBtn.Margin = new Thickness(0, 6, 0, 0);
                stepPanel.Children.Add(linkBtn);
            }
            _expandedGuideBlock.Children.Add(stepPanel);
        }

        // Copy values block
        var copyHeading = SettingsUi.CreateTextBlock("Copy into Google (step 3)", 12, FontWeights.SemiBold, "Ps.Text");
        copyHeading.Margin = new Thickness(0, 4, 0, 6);
        _expandedGuideBlock.Children.Add(copyHeading);

        foreach (var (label, value) in new[]
        {
            ("Scope", GoogleSetupGuide.CalendarListScopeName),
            ("Scope", GoogleSetupGuide.EventsScopeName),
            ("Application home page", GoogleSetupGuide.HomepageUrl),
            ("Privacy policy link", GoogleSetupGuide.PrivacyPolicyUrl),
            ("Authorized domain", GoogleSetupGuide.AuthorizedDomain)
        })
        {
            var copyRow = new Grid { Margin = new Thickness(0, 3, 0, 3) };
            copyRow.ColumnDefinitions.Add(new ColumnDefinition { Width = new GridLength(140) });
            copyRow.ColumnDefinitions.Add(new ColumnDefinition { Width = new GridLength(1, GridUnitType.Star) });
            copyRow.ColumnDefinitions.Add(new ColumnDefinition { Width = GridLength.Auto });

            var nameTb = SettingsUi.CreateTextBlock(label, 12, FontWeights.Medium, "Ps.TextSecondary");
            nameTb.VerticalAlignment = VerticalAlignment.Center;

            var valTb = SettingsUi.CreateTextBlock(value, 12, FontWeights.Medium, "Ps.Text");
            valTb.VerticalAlignment = VerticalAlignment.Center;
            valTb.TextTrimming = TextTrimming.CharacterEllipsis;
            valTb.ToolTip = value;
            Grid.SetColumn(valTb, 1);

            string captureVal = value;
            var copyBtn = SettingsUi.Button("Copy", () => CopyText(captureVal));
            copyBtn.Height = 28;
            copyBtn.Padding = new Thickness(10, 0, 10, 0);
            copyBtn.Margin = new Thickness(8, 0, 0, 0);
            Grid.SetColumn(copyBtn, 2);

            copyRow.Children.Add(nameTb);
            copyRow.Children.Add(valTb);
            copyRow.Children.Add(copyBtn);
            _expandedGuideBlock.Children.Add(copyRow);
        }

        // Client ID & Secret
        var cidLabel = SettingsUi.CreateTextBlock("Client ID", 12, FontWeights.SemiBold, "Ps.TextSecondary");
        cidLabel.Margin = new Thickness(0, 10, 0, 4);
        _expandedGuideBlock.Children.Add(cidLabel);

        _clientIdTb = new TextBox();
        _clientIdTb.SetResourceReference(TextBox.StyleProperty, "PsTextBox");
        _expandedGuideBlock.Children.Add(_clientIdTb);

        var secretLabel = SettingsUi.CreateTextBlock("Client secret", 12, FontWeights.SemiBold, "Ps.TextSecondary");
        secretLabel.Margin = new Thickness(0, 10, 0, 4);
        _expandedGuideBlock.Children.Add(secretLabel);

        _clientSecretPb = new PasswordBox();
        _clientSecretPb.SetResourceReference(PasswordBox.StyleProperty, "PsPasswordBox");
        _expandedGuideBlock.Children.Add(_clientSecretPb);

        // Buttons
        var btnWrap = new WrapPanel { Margin = new Thickness(0, 12, 0, 0) };
        var saveBtn = SettingsUi.ButtonPrimary("Save client", SaveClient);
        saveBtn.Margin = new Thickness(0, 0, 8, 0);

        var importBtn = SettingsUi.Button("Import client file…", ImportClient);
        importBtn.Margin = new Thickness(0, 0, 8, 0);

        _removeClientBtn = SettingsUi.ButtonDanger("Remove client…", RemoveClient);

        btnWrap.Children.Add(saveBtn);
        btnWrap.Children.Add(importBtn);
        btnWrap.Children.Add(_removeClientBtn);
        _expandedGuideBlock.Children.Add(btnWrap);

        // Client message line
        _clientMessageTb = SettingsUi.CreateTextBlock("", 12, FontWeights.Medium, "Ps.TextSecondary");
        _clientMessageTb.Margin = new Thickness(0, 8, 0, 0);
        _clientMessageTb.TextWrapping = TextWrapping.Wrap;
        _clientMessageTb.Visibility = Visibility.Collapsed;
        _expandedGuideBlock.Children.Add(_clientMessageTb);

        var accessContainer = new StackPanel();
        accessContainer.Children.Add(setupRow);
        accessContainer.Children.Add(_expandedGuideBlock);

        var card = SettingsUi.Card(accessContainer);
        var gSec = SettingsUi.Section("GOOGLE ACCESS", card); gSec.Tag = "google"; _mainStack.Children.Add(gSec);
    }

    private void BuildAccountsSection()
    {
        _accountsCard = SettingsUi.Card();

        _connectAccountBtn = SettingsUi.ButtonPrimary("Connect Google account", ConnectAccount);
        _cancelConnectBtn = SettingsUi.Button("Cancel", CancelConnect);
        _cancelConnectBtn.Visibility = Visibility.Collapsed;
        _cancelConnectBtn.Margin = new Thickness(8, 0, 0, 0);

        _connectMessageTb = SettingsUi.CreateTextBlock("", 12, FontWeights.Medium, "Ps.TextSecondary");
        _connectMessageTb.Margin = new Thickness(16, 0, 16, 12);
        _connectMessageTb.TextWrapping = TextWrapping.Wrap;
        _connectMessageTb.Visibility = Visibility.Collapsed;

        var accSec = SettingsUi.Section("ACCOUNTS", _accountsCard); accSec.Tag = "accounts"; _mainStack.Children.Add(accSec);
    }

    private void RenderAccounts()
    {
        var c = SettingsService.Instance.Calendar;
        var rows = new List<UIElement>();

        if (c.Accounts.Count == 0)
        {
            var noneRow = SettingsUi.Row("No accounts connected.", (string?)null);
            rows.Add(noneRow);
        }
        else
        {
            foreach (var account in c.Accounts)
            {
                var trailing = new List<UIElement>();
                if (account.Status != CalendarAccountStatus.Connected)
                {
                    var reconnectBtn = SettingsUi.Button("Reconnect", ConnectAccount);
                    trailing.Add(reconnectBtn);
                }

                string accId = account.Id;
                string accLabel = account.Label;
                var disconnectBtn = SettingsUi.Button("Disconnect", () => DisconnectAccount(accId, accLabel), $"Disconnect {accLabel}");
                trailing.Add(disconnectBtn);

                var accRow = SettingsUi.Row(account.Label, AccountStatusText(account.Status), trailing.ToArray());
                rows.Add(accRow);
            }
        }

        // Action row
        var actionPanel = new StackPanel { Orientation = Orientation.Horizontal };
        actionPanel.Children.Add(_connectAccountBtn);
        actionPanel.Children.Add(_cancelConnectBtn);

        var actionContainer = new StackPanel();
        actionContainer.Children.Add(SettingsUi.Row("Connect account", "Sign in with your Google account to sync calendars", actionPanel));
        actionContainer.Children.Add(_connectMessageTb);
        rows.Add(actionContainer);

        var newCard = SettingsUi.Card(rows.ToArray());
        var inner = newCard.Child;
        newCard.Child = null;
        _accountsCard.Child = inner;
        _accountsCard.CornerRadius = newCard.CornerRadius;
        _accountsCard.Background = newCard.Background;
        _accountsCard.BorderBrush = newCard.BorderBrush;
        _accountsCard.BorderThickness = newCard.BorderThickness;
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

    private void BuildCalendarsSection()
    {
        var refreshBtn = SettingsUi.Button("Refresh list", async () =>
        {
            if (CalendarModule is { } m) await m.SyncNowAsync(refreshLists: true);
            RenderCalendars();
        });

        _calendarsCard = SettingsUi.Card();

        var headerGrid = new Grid { Margin = new Thickness(0, 0, 0, 8) };
        headerGrid.ColumnDefinitions.Add(new ColumnDefinition { Width = new GridLength(1, GridUnitType.Star) });
        headerGrid.ColumnDefinitions.Add(new ColumnDefinition { Width = GridLength.Auto });

        var headerTb = SettingsUi.CreateTextBlock("CALENDARS", 12, FontWeights.SemiBold, "Ps.TextSecondary");
        Grid.SetColumn(headerTb, 0);
        headerGrid.Children.Add(headerTb);

        Grid.SetColumn(refreshBtn, 1);
        headerGrid.Children.Add(refreshBtn);

        var section = new StackPanel { Margin = new Thickness(0, 0, 0, 18) };
        section.Children.Add(headerGrid);
        section.Children.Add(_calendarsCard);
        _mainStack.Children.Add(section);
    }

    private void RenderCalendars()
    {
        var c = SettingsService.Instance.Calendar;
        var rows = new List<UIElement>();

        if (c.Calendars.Count == 0)
        {
            var noneRow = SettingsUi.Row("Connect an account to choose calendars.", (string?)null);
            rows.Add(noneRow);
        }
        else
        {
            var ordered = c.Calendars.OrderBy(s => s.Order).ToList();
            foreach (var group in ordered.GroupBy(s => s.AccountId))
            {
                string label = c.Accounts.FirstOrDefault(a => a.Id == group.Key)?.Label ?? "";
                var groupHeader = SettingsUi.CreateTextBlock(label, 12, FontWeights.SemiBold, "Ps.TextSecondary");
                groupHeader.Margin = new Thickness(16, 10, 16, 4);
                rows.Add(groupHeader);

                foreach (var sel in group)
                {
                    var swatch = new Border
                    {
                        Width = 12,
                        Height = 12,
                        CornerRadius = new CornerRadius(3),
                        VerticalAlignment = VerticalAlignment.Center,
                        Background = new SolidColorBrush(TimeFormatter.ParseColor(sel.ColorHex, CalendarPresenter.DefaultChipColor))
                    };

                    string suffix = !sel.IsAvailable ? "  (no longer available)" : sel.IsPrimary ? "  (primary)" : sel.FreeBusyOnly ? "  (free/busy only)" : "";
                    string title = sel.Name + suffix;

                    var upBtn = SettingsUi.IconButton(SettingsIcons.ExpandLess, $"Move {sel.Name} up", () => MoveCalendar(sel, -1));
                    upBtn.IsEnabled = ordered.IndexOf(sel) > 0;

                    var downBtn = SettingsUi.IconButton(SettingsIcons.ExpandMore, $"Move {sel.Name} down", () => MoveCalendar(sel, 1));
                    downBtn.IsEnabled = ordered.IndexOf(sel) < ordered.Count - 1;

                    var switchControl = SettingsUi.Switch(sel.Enabled, on =>
                    {
                        SettingsService.Instance.UpdateCalendar(cfg =>
                        {
                            var target = cfg.Calendars.FirstOrDefault(x => x.AccountId == sel.AccountId && x.CalendarId == sel.CalendarId);
                            if (target != null) target.Enabled = on;
                        });
                    }, $"Show {sel.Name}");

                    var calRow = SettingsUi.Row(swatch, title, (string?)null, upBtn, downBtn, switchControl);
                    if (!sel.IsAvailable) calRow.IsEnabled = false;
                    rows.Add(calRow);
                }
            }
        }

        var newCard = SettingsUi.Card(rows.ToArray());
        var inner = newCard.Child;
        newCard.Child = null;
        _calendarsCard.Child = inner;
        _calendarsCard.CornerRadius = newCard.CornerRadius;
        _calendarsCard.Background = newCard.Background;
        _calendarsCard.BorderBrush = newCard.BorderBrush;
        _calendarsCard.BorderThickness = newCard.BorderThickness;
    }

    private void MoveCalendar(CalendarSelection sel, int delta)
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
        RenderCalendars();
    }

    private void BuildTimingSection()
    {
        var introNote = SettingsUi.Note("Open agPod automatically for upcoming meetings, or keep the pod focused on today.");

        var c = SettingsService.Instance.Calendar;

        var wholeRow = SettingsUi.Row(
            "Show events for their whole duration",
            "Until they finish, not just when they start",
            SettingsUi.Switch(c.ShowWholeDuration, on =>
            {
                if (_loading) return;
                SettingsService.Instance.UpdateCalendar(cfg => cfg.ShowWholeDuration = on);
            }, "Show events for their whole duration"));

        var leadChoices = CalendarSettings.AutoExpandLeadChoices
            .Select(m => (m, m == 0 ? "At start" : $"{m} min before"))
            .ToArray();

        _autoExpandLeadSelect = SettingsUi.Select(leadChoices, c.AutoExpandLeadMinutes, val =>
        {
            if (_loading) return;
            SettingsService.Instance.UpdateCalendar(cfg => cfg.AutoExpandLeadMinutes = val);
        }, "Lead time");
        _autoExpandLeadSelect.IsEnabled = c.AutoExpandEnabled;

        _autoExpandSwitch = (CheckBox)SettingsUi.Switch(c.AutoExpandEnabled, on =>
        {
            if (_loading) return;
            SettingsService.Instance.UpdateCalendar(cfg => cfg.AutoExpandEnabled = on);
            _autoExpandLeadSelect.IsEnabled = on;
        }, "Open meetings automatically");

        var autoExpandRow = SettingsUi.Row(
            "Open meetings automatically",
            "Expand upcoming meetings so they can't be missed",
            _autoExpandLeadSelect,
            _autoExpandSwitch);

        var allDayRow = SettingsUi.Row(
            "Show all-day events",
            "Banner events at the top of your day",
            SettingsUi.Switch(c.ShowAllDay, on =>
            {
                if (_loading) return;
                SettingsService.Instance.UpdateCalendar(cfg => cfg.ShowAllDay = on);
            }, "Show all-day events"));

        var birthdaysRow = SettingsUi.Row(
            "Show birthdays in the morning",
            "Contacts' birthdays from your Google account",
            SettingsUi.Switch(c.ShowBirthdays, on =>
            {
                if (_loading) return;
                SettingsService.Instance.UpdateCalendar(cfg => cfg.ShowBirthdays = on);
            }, "Show birthdays in the morning"));

        var declinedRow = SettingsUi.Row(
            "Hide events I declined",
            "Keep declined invitations out of the pod",
            SettingsUi.Switch(c.HideDeclined, on =>
            {
                if (_loading) return;
                SettingsService.Instance.UpdateCalendar(cfg => cfg.HideDeclined = on);
                if (CalendarModule is { } m) _ = m.SyncNowAsync();
            }, "Hide events I declined"));

        var card = SettingsUi.Card(wholeRow, autoExpandRow, allDayRow, birthdaysRow, declinedRow);
        var section = SettingsUi.Section("WHEN EVENTS APPEAR", introNote, card); section.Tag = "display";
        _mainStack.Children.Add(section);
    }

    private void BuildMiniSection()
    {
        var miniRow = SettingsUi.MiniRow("calendar.today");
        if (miniRow != null)
        {
            var card = SettingsUi.Card(miniRow);
            _mainStack.Children.Add(SettingsUi.Section("MINI", card));
        }
    }

    private void BuildNotificationsSection()
    {
        var s = SettingsService.Instance;
        _toastNoteTb = SettingsUi.CreateTextBlock(
            !s.EnableToasts || s.ToastDoNotDisturb
                ? "Notifications are off for agPod (General settings or Do not disturb), so reminders won't appear."
                : "A Windows notification with Join at each of the event's Google Calendar reminders",
            12,
            FontWeights.Medium,
            "Ps.TextSecondary");

        var toastSwitch = SettingsUi.Switch(s.Calendar.ToastsEnabled, on =>
        {
            if (_loading) return;
            SettingsService.Instance.UpdateCalendar(c => c.ToastsEnabled = on);
        }, "Reminder notifications");

        var toastRow = SettingsUi.Row("Reminder notifications", _toastNoteTb, toastSwitch);
        var card = SettingsUi.Card(toastRow);
        var remSec = SettingsUi.Section("NOTIFICATIONS", card); remSec.Tag = "reminders"; _mainStack.Children.Add(remSec);
    }

    private void BuildPrivacySection()
    {
        var openBtn = SettingsUi.Button("Open", () => _navigate("privacy", null));
        var row = SettingsUi.Row(
            "Privacy mode",
            "Privacy mode and its shortcut moved to Privacy & data",
            openBtn);
        var card = SettingsUi.Card(row);
        var privSec = SettingsUi.Section("PRIVACY", card); privSec.Tag = "privacy"; _mainStack.Children.Add(privSec);
    }

    private void BuildSyncSection()
    {
        _syncStatusTb = SettingsUi.CreateTextBlock("", 12, FontWeights.Medium, "Ps.TextSecondary");
        _syncNowBtn = SettingsUi.Button("Sync now", async () =>
        {
            if (CalendarModule is { } m) await m.SyncNowAsync();
            RefreshCalendarStatus();
        });

        var row = SettingsUi.Row("Sync", _syncStatusTb, _syncNowBtn);
        var card = SettingsUi.Card(row);
        _mainStack.Children.Add(SettingsUi.Section("SYNC", card));
    }

    private void BuildPreviewStatesSection()
    {
        if (!SettingsService.Instance.DeveloperMode) return;

        var items = Enum.GetValues<CalendarDemoKind>()
            .Select(k => (FormatDemoLabel(k), (Action)(() => CalendarModule?.ShowDemo(k))))
            .ToArray();

        _previewSection = SettingsUi.PreviewStates(items);
        _mainStack.Children.Add(_previewSection);
    }

    private static string FormatDemoLabel(CalendarDemoKind kind) => kind switch
    {
        CalendarDemoKind.Upcoming => "Upcoming",
        CalendarDemoKind.StartingNow => "Starting now",
        CalendarDemoKind.InPersonExpanded => "In-person (expanded)",
        CalendarDemoKind.EndingSoon => "Ending soon",
        CalendarDemoKind.MeetingExpanded => "Meeting (expanded)",
        CalendarDemoKind.LongEventMini => "Long event (mini)",
        CalendarDemoKind.Birthday => "Birthday",
        CalendarDemoKind.Privacy => "Privacy mode",
        CalendarDemoKind.Overlap => "Overlap",
        CalendarDemoKind.TodayMini => "Today (mini)",
        _ => kind.ToString()
    };

    private void RefreshCalendarStatus()
    {
        var module = CalendarModule;
        var c = SettingsService.Instance.Calendar;
        bool client = module?.HasClient ?? false;
        string? clientId = client ? module!.ClientId : null;

        _setupStatusTb.Text = !client ? "Not set up. Follow the steps to create your own Google client."
            : c.Accounts.Count == 0 ? "Client configured ✓  ·  Next: connect your Google account"
            : $"Client configured ✓  ·  {c.Accounts.Count} account{(c.Accounts.Count == 1 ? "" : "s")} connected ✓";

        if (clientId != null && string.IsNullOrEmpty(_clientIdTb.Text)) _clientIdTb.Text = clientId;
        _removeClientBtn.IsEnabled = client;
        _connectAccountBtn.IsEnabled = client && _connectCts == null;

        if (module == null)
        {
            _syncStatusTb.Text = "Unavailable";
            _syncNowBtn.IsEnabled = false;
            return;
        }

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
        _syncStatusTb.Text = status;
        _syncNowBtn.IsEnabled = c.Enabled && !module.IsSyncing && c.Accounts.Count > 0;
    }

    private async void SaveClient()
    {
        if (CalendarModule is not { } module) return;
        var client = new OAuthClient { ClientId = _clientIdTb.Text.Trim(), ClientSecret = _clientSecretPb.Password.Trim() };
        if (!ConfirmClientChange(module, client.ClientId)) return;
        string? error = await module.SaveClientAsync(client);
        _clientSecretPb.Clear();
        ShowMessage(_clientMessageTb, error ?? "Client saved. Next: connect your Google account.");
        RefreshCalendarStatus();
    }

    private async void ImportClient()
    {
        if (CalendarModule is not { } module) return;
        var dialog = new OpenFileDialog
        {
            Title = "Import Google OAuth client",
            Filter = "Google client file (*.json)|*.json",
            InitialDirectory = AgyPet.Native.KnownFolders.Downloads
        };
        var win = Window.GetWindow(this);
        if (dialog.ShowDialog(win) != true) return;
        string json;
        try
        {
            var info = new FileInfo(dialog.FileName);
            if (info.Length > 64 * 1024) { ShowMessage(_clientMessageTb, "That file is too large to be a Google client file."); return; }
            json = File.ReadAllText(dialog.FileName);
        }
        catch (Exception ex) when (ex is IOException or UnauthorizedAccessException)
        {
            ShowMessage(_clientMessageTb, "Couldn't read that file.");
            return;
        }
        if (!OAuthClientStore.TryParseJson(json, out var client, out var parseError))
        {
            ShowMessage(_clientMessageTb, parseError);
            return;
        }
        if (!ConfirmClientChange(module, client!.ClientId)) return;
        string? error = await module.SaveClientAsync(client);
        _clientIdTb.Text = client.ClientId;
        _clientSecretPb.Clear();
        ShowMessage(_clientMessageTb, error ?? $"Client imported. You can now delete {Path.GetFileName(dialog.FileName)} from your Downloads. Next: connect your Google account.");
        RefreshCalendarStatus();
    }

    private bool ConfirmClientChange(CalendarModule module, string newClientId)
    {
        var current = module.ClientId;
        if (current == null || current == newClientId || SettingsService.Instance.Calendar.Accounts.Count == 0) return true;
        var win = Window.GetWindow(this);
        return MessageBox.Show(win,
            "Changing the Google client disconnects every connected account. You'll need to connect them again.\n\nContinue?",
            "Change Google client", MessageBoxButton.YesNo, MessageBoxImage.Question, MessageBoxResult.No) == MessageBoxResult.Yes;
    }

    private async void RemoveClient()
    {
        if (CalendarModule is not { } module) return;
        var win = Window.GetWindow(this);
        if (MessageBox.Show(win,
                "Remove the Google client from agPod? This also disconnects every account and deletes saved calendar events.",
                "Remove Google client", MessageBoxButton.YesNo, MessageBoxImage.Question, MessageBoxResult.No) != MessageBoxResult.Yes) return;
        await module.RemoveClientAsync();
        _clientIdTb.Clear();
        _clientSecretPb.Clear();
        _guideExpanded = true;
        _expandedGuideBlock.Visibility = Visibility.Visible;
        _toggleGuideBtn.Content = "Hide steps";
        ShowMessage(_clientMessageTb, "Client removed.");
        RefreshCalendarStatus();
        RenderAccounts();
        RenderCalendars();
    }

    private async void ConnectAccount()
    {
        if (CalendarModule is not { } module || _connectCts != null) return;
        _connectCts = new CancellationTokenSource();
        _connectAccountBtn.IsEnabled = false;
        _cancelConnectBtn.Visibility = Visibility.Visible;
        ShowMessage(_connectMessageTb, "Opening your browser… Finish signing in there. If Google says \"Access blocked\", your organization doesn't allow this app.");
        string? error;
        try
        {
            error = await module.ConnectAccountAsync(_connectCts.Token);
        }
        finally
        {
            _connectCts.Dispose();
            _connectCts = null;
            _cancelConnectBtn.Visibility = Visibility.Collapsed;
        }
        ShowMessage(_connectMessageTb, error ?? "Connected. Your primary calendar is on; turn on others below.");
        if (error == null && !SettingsService.Instance.CalendarEnabled) SettingsService.Instance.CalendarEnabled = true;
        RefreshCalendarStatus();
        RenderAccounts();
        RenderCalendars();
    }

    private void CancelConnect() => _connectCts?.Cancel();

    private async void DisconnectAccount(string accountId, string label)
    {
        if (CalendarModule is not { } module) return;
        var win = Window.GetWindow(this);
        if (MessageBox.Show(win, $"Disconnect {label}? agPod's access is revoked and its saved events are deleted.",
                "Disconnect account", MessageBoxButton.YesNo, MessageBoxImage.Question, MessageBoxResult.No) != MessageBoxResult.Yes) return;
        await module.DisconnectAccountAsync(accountId);
        RefreshCalendarStatus();
        RenderAccounts();
        RenderCalendars();
    }

    public override void Load()
    {
        _settingsHandler = (_, e) =>
        {
            if (e.PropertyName is nameof(SettingsService.Calendar) or nameof(SettingsService.CalendarEnabled)
                or nameof(SettingsService.EnableToasts) or nameof(SettingsService.ToastDoNotDisturb)
                or nameof(SettingsService.DeveloperMode))
            {
                Dispatcher.BeginInvoke(OnSettingsReload);
            }
        };
        SettingsService.Instance.PropertyChanged += _settingsHandler;

        if (CalendarModule is { } module)
        {
            _statusHandler = (_, _) => Dispatcher.BeginInvoke(RefreshCalendarStatus);
            module.StatusChanged += _statusHandler;
        }
    }

    private void OnSettingsReload()
    {
        _loading = true;
        _enableSwitch.IsChecked = SettingsService.Instance.CalendarEnabled;

        var s = SettingsService.Instance;
        var c = s.Calendar;

        _toastNoteTb.Text = !s.EnableToasts || s.ToastDoNotDisturb
            ? "Notifications are off for agPod (General settings or Do not disturb), so reminders won't appear."
            : "A Windows notification with Join at each of the event's Google Calendar reminders";

        // Developer mode preview section rebuild
        if (s.DeveloperMode && _previewSection == null)
        {
            BuildPreviewStatesSection();
        }
        else if (!s.DeveloperMode && _previewSection != null)
        {
            _mainStack.Children.Remove(_previewSection);
            _previewSection = null;
        }

        RefreshCalendarStatus();
        RenderAccounts();
        RenderCalendars();
        _loading = false;
    }

    public override void OnSettingsChanged(string? propertyName)
    {
        if (propertyName is nameof(SettingsService.Calendar) or nameof(SettingsService.CalendarEnabled)
            or nameof(SettingsService.DeveloperMode) or null or "")
        {
            OnSettingsReload();
        }
    }

    public override void Dispose()
    {
        if (_settingsHandler != null) SettingsService.Instance.PropertyChanged -= _settingsHandler;
        if (_statusHandler != null && CalendarModule is { } module) module.StatusChanged -= _statusHandler;
        _connectCts?.Cancel();
    }

    private static void ShowMessage(TextBlock target, string text)
    {
        target.Text = text;
        target.Visibility = string.IsNullOrEmpty(text) ? Visibility.Collapsed : Visibility.Visible;
    }

    private static void OpenExternal(string url)
    {
        try { Process.Start(new ProcessStartInfo(url) { UseShellExecute = true }); }
        catch (Exception ex) when (ex is Win32Exception or InvalidOperationException) { }
    }

    private static void CopyText(string text)
    {
        try { Clipboard.SetText(text); }
        catch (System.Runtime.InteropServices.COMException) { }
    }
}
