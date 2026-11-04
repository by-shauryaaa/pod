using System;
using System.Linq;
using System.Windows;
using System.Windows.Automation;
using System.Windows.Controls;
using System.Windows.Media;
using System.Windows.Shapes;
using AgyPet.Config;
using AgyPet.Controls;
using AgyPet.Native;
using AgyPet.Utils;

namespace AgyPet.Views.PodSettings.Pages;

public sealed class PodTrayPage : SettingsPage
{
    public override string Id => "pod";

    private readonly Action<string> _navigate;
    private readonly StackPanel _mainStack;

    // Position controls
    private TextBlock _positionDescTb = null!;
    private Border _screenPicture = null!;
    private Button _spotLeft = null!;
    private Button _spotCentre = null!;
    private Button _spotRight = null!;
    private Border _spotLeftBorder = null!;
    private Border _spotCentreBorder = null!;
    private Border _spotRightBorder = null!;
    private CheckBox _allowDraggingSwitch = null!;
    private ComboBox _displaySelect = null!;
    private CheckBox _fullscreenSwitch = null!;
    private Border _animationSegmented = null!;

    // Behaviour controls
    private Border _leaveDelaySegmented = null!;
    private Slider _opacitySlider = null!;
    private TextBlock _opacityLabel = null!;

    // Appearance controls
    private Border _themeSegmented = null!;

    // Tray icon controls
    private CheckBox _showTraySwitch = null!;
    private Border _trayActionSegmented = null!;
    private TextBlock _conflictNote = null!;
    private CheckBox _launchStartupSwitch = null!;

    private bool _loading;

    public PodTrayPage(Action<string> navigate)
    {
        _navigate = navigate;

        _mainStack = SettingsUi.Page(
            "Pod & tray",
            "Where the pod sits, how it behaves, and what the tray icon does.");

        Content = _mainStack;

        BuildPositionSection();
        BuildBehaviourSection();
        BuildAppearanceSection();
        BuildTraySection();

        UpdatePositionVisuals();
    }

    private void BuildPositionSection()
    {
        // Screen picture: 220 × 124, radius 12, Ps.Desktop, 3 px black border, 14 px taskbar strip
        _screenPicture = new Border
        {
            Width = 220,
            Height = 124,
            CornerRadius = new CornerRadius(12),
            BorderBrush = Brushes.Black,
            BorderThickness = new Thickness(3),
            ClipToBounds = true
        };
        _screenPicture.SetResourceReference(Border.BackgroundProperty, "Ps.Desktop");

        var canvas = new Canvas
        {
            Width = 214,
            Height = 118
        };

        var taskbar = new Border
        {
            Width = 214,
            Height = 14,
            Background = Brushes.Black
        };
        Canvas.SetLeft(taskbar, 0);
        Canvas.SetTop(taskbar, 104);
        canvas.Children.Add(taskbar);

        _spotLeftBorder = new Border { Width = 44, Height = 12, CornerRadius = new CornerRadius(6) };
        _spotLeft = new Button
        {
            Width = 44,
            Height = 12,
            Cursor = System.Windows.Input.Cursors.Hand,
            Content = _spotLeftBorder
        };
        _spotLeft.SetResourceReference(FrameworkElement.StyleProperty, "PsBareButton");
        AutomationProperties.SetName(_spotLeft, "Top left");
        _spotLeft.Click += (_, _) => SelectPositionPreset("Top left");
        Canvas.SetLeft(_spotLeft, 12);
        Canvas.SetTop(_spotLeft, 8);
        canvas.Children.Add(_spotLeft);

        _spotCentreBorder = new Border { Width = 44, Height = 12, CornerRadius = new CornerRadius(6) };
        _spotCentre = new Button
        {
            Width = 44,
            Height = 12,
            Cursor = System.Windows.Input.Cursors.Hand,
            Content = _spotCentreBorder
        };
        _spotCentre.SetResourceReference(FrameworkElement.StyleProperty, "PsBareButton");
        AutomationProperties.SetName(_spotCentre, "Top centre");
        _spotCentre.Click += (_, _) => SelectPositionPreset("Top centre");
        Canvas.SetLeft(_spotCentre, 85);
        Canvas.SetTop(_spotCentre, 8);
        canvas.Children.Add(_spotCentre);

        _spotRightBorder = new Border { Width = 44, Height = 12, CornerRadius = new CornerRadius(6) };
        _spotRight = new Button
        {
            Width = 44,
            Height = 12,
            Cursor = System.Windows.Input.Cursors.Hand,
            Content = _spotRightBorder
        };
        _spotRight.SetResourceReference(FrameworkElement.StyleProperty, "PsBareButton");
        AutomationProperties.SetName(_spotRight, "Top right");
        _spotRight.Click += (_, _) => SelectPositionPreset("Top right");
        Canvas.SetLeft(_spotRight, 158);
        Canvas.SetTop(_spotRight, 8);
        canvas.Children.Add(_spotRight);

        _screenPicture.Child = canvas;

        _positionDescTb = SettingsUi.CreateTextBlock(
            "Pick a spot, or drag the pod along the top edge",
            12,
            FontWeights.Medium,
            "Ps.TextSecondary");

        var posRow = SettingsUi.RowWithDesc(
            "Where the pod sits",
            _positionDescTb,
            _screenPicture);

        // Display: the main one, or another connected display by its Windows device name.
        var displays = Displays.All();
        var displayChoices = displays.Select((d, i) => (d.Primary ? "" : d.Device, Displays.Label(d, i))).ToList();
        string chosen = SettingsService.Instance.Display;
        if (chosen.Length > 0 && displayChoices.All(c => c.Item1 != chosen)) displayChoices.Add((chosen, "A display that isn't connected"));
        if (displayChoices.All(c => c.Item1 != "")) displayChoices.Insert(0, ("", "Main display"));
        _displaySelect = SettingsUi.Select(displayChoices.ToArray(), chosen, device =>
        {
            if (_loading) return;
            SettingsService.Instance.Display = device;
            MainWindow.Instance?.MoveToDisplay(device);
            UpdatePositionVisuals();
        }, "Display");
        var displayRow = SettingsUi.Row(
            "Display",
            "The pod goes back to this screen when you plug in or unplug monitors",
            _displaySelect);

        // Allow dragging + Reset button
        var resetBtn = SettingsUi.IconButton(SettingsIcons.RestartAlt, "Reset position", () =>
        {
            MainWindow.Instance?.SnapToPreset("Top centre");
            SettingsService.Instance.PositionPreset = "Top centre";
            UpdatePositionVisuals();
        });

        _allowDraggingSwitch = (CheckBox)SettingsUi.Switch(
            SettingsService.Instance.AllowDragging,
            on =>
            {
                if (_loading) return;
                SettingsService.Instance.AllowDragging = on;
            },
            "Allow dragging");

        var dragRow = SettingsUi.Row(
            "Allow dragging",
            "Off locks the pod in place",
            resetBtn,
            _allowDraggingSwitch);

        var card = SettingsUi.Card(posRow, displayRow, dragRow);
        var posSec = SettingsUi.Section("POSITION", card); posSec.Tag = "position"; _mainStack.Children.Add(posSec);
    }

    private void SelectPositionPreset(string preset)
    {
        if (_loading) return;
        SettingsService.Instance.PositionPreset = preset;
        MainWindow.Instance?.SnapToPreset(preset);
        UpdatePositionVisuals();
    }

    private void UpdatePositionVisuals()
    {
        string preset = SettingsService.Instance.PositionPreset;
        bool isLeft = string.Equals(preset, "Top left", StringComparison.OrdinalIgnoreCase);
        bool isCentre = string.Equals(preset, "Top centre", StringComparison.OrdinalIgnoreCase);
        bool isRight = string.Equals(preset, "Top right", StringComparison.OrdinalIgnoreCase);

        var activeBrush = new SolidColorBrush(Colors.White);
        var inactiveBrush = new SolidColorBrush(Color.FromRgb(0x5A, 0x64, 0x78));

        _spotLeftBorder.Background = isLeft ? activeBrush : inactiveBrush;
        _spotCentreBorder.Background = isCentre ? activeBrush : inactiveBrush;
        _spotRightBorder.Background = isRight ? activeBrush : inactiveBrush;

        if (isLeft || isCentre || isRight)
        {
            _positionDescTb.Text = "Pick a spot, or drag the pod along the top edge";
        }
        else
        {
            _positionDescTb.Text = "Custom position. Pick a spot to snap back.";
        }
    }

    private void BuildBehaviourSection()
    {
        // Close after pointer leaves
        var leaveDelayChoices = new (int Value, string Label)[]
        {
            (500, "0.5 s"),
            (1000, "1 s"),
            (2000, "2 s"),
            (3000, "3 s")
        };

        _leaveDelaySegmented = SettingsUi.Segmented(
            leaveDelayChoices,
            SettingsService.Instance.PodLeaveDelayMs,
            ms =>
            {
                if (_loading) return;
                SettingsService.Instance.PodLeaveDelayMs = ms;
            },
            "Close after the pointer leaves");

        var leaveRow = SettingsUi.Row(
            "Close after the pointer leaves",
            "For expanded cards, expanded minis and the app drawer",
            _leaveDelaySegmented);

        // Pod opacity: working PsSlider 50 to 100, step 5, label {n}%
        var opacityStack = new StackPanel { Orientation = Orientation.Horizontal, VerticalAlignment = VerticalAlignment.Center };
        int initialPct = (int)Math.Round(SettingsService.Instance.Opacity * 100);

        _opacitySlider = new Slider
        {
            Minimum = 50,
            Maximum = 100,
            SmallChange = 5,
            LargeChange = 5,
            TickFrequency = 5,
            IsSnapToTickEnabled = true,
            Value = initialPct,
            VerticalAlignment = VerticalAlignment.Center
        };
        _opacitySlider.SetResourceReference(FrameworkElement.StyleProperty, "PsSlider");
        AutomationProperties.SetName(_opacitySlider, "Pod opacity");

        _opacityLabel = SettingsUi.CreateTextBlock($"{initialPct}%", 13, FontWeights.SemiBold, "Ps.Text");
        _opacityLabel.Width = 36;
        _opacityLabel.TextAlignment = TextAlignment.Right;
        _opacityLabel.Margin = new Thickness(10, 0, 0, 0);
        _opacityLabel.VerticalAlignment = VerticalAlignment.Center;

        _opacitySlider.ValueChanged += (_, e) =>
        {
            int pct = (int)Math.Round(e.NewValue);
            _opacityLabel.Text = $"{pct}%";
            if (!_loading)
            {
                SettingsService.Instance.Opacity = pct / 100.0;
            }
        };

        opacityStack.Children.Add(_opacitySlider);
        opacityStack.Children.Add(_opacityLabel);

        var opacityRow = SettingsUi.Row(
            "Pod opacity",
            "How see-through the pod is",
            opacityStack);

        _fullscreenSwitch = SettingsUi.Switch(SettingsService.Instance.HideInFullscreen, on =>
        {
            if (_loading) return;
            SettingsService.Instance.HideInFullscreen = on;
        }, "Hide during full-screen apps");
        var fullScreenRow = SettingsUi.Row(
            "Hide during full-screen apps",
            "Games, videos and presentations. An approval waiting for you still shows.",
            _fullscreenSwitch);

        _animationSegmented = SettingsUi.Segmented(
            new[] { (AnimationMode.FollowWindows, "Follow Windows"), (AnimationMode.Reduced, "Reduced"), (AnimationMode.Off, "Off") },
            SettingsService.Instance.AnimationMode,
            mode =>
            {
                if (_loading) return;
                SettingsService.Instance.AnimationMode = mode;
            },
            "Animations");
        var animRow = SettingsUi.Row(
            "Animations",
            "Reduced keeps the pod changing shape but drops decorative motion; Off makes everything instant",
            _animationSegmented);

        var card = SettingsUi.Card(leaveRow, opacityRow, fullScreenRow, animRow);
        var behSec = SettingsUi.Section("BEHAVIOUR", card); behSec.Tag = "behaviour"; _mainStack.Children.Add(behSec);
    }

    private void BuildAppearanceSection()
    {
        var themeChoices = new (string Value, string Label)[]
        {
            ("System", "System"),
            ("Light", "Light"),
            ("Dark", "Dark")
        };

        _themeSegmented = SettingsUi.Segmented(
            themeChoices,
            SettingsService.Instance.Theme,
            t =>
            {
                if (_loading) return;
                SettingsService.Instance.Theme = t;
            },
            "Theme");

        var themeRow = SettingsUi.Row(
            "Theme",
            "For Settings and the menus. The pod itself is always black.",
            _themeSegmented);

        var card = SettingsUi.Card(themeRow);
        var appSec = SettingsUi.Section("APPEARANCE", card); appSec.Tag = "appearance"; _mainStack.Children.Add(appSec);
    }

    private void BuildTraySection()
    {
        // Show the tray icon
        _showTraySwitch = (CheckBox)SettingsUi.Switch(
            SettingsService.Instance.ShowTrayIcon,
            on =>
            {
                if (_loading) return;
                SettingsService.Instance.ShowTrayIcon = on;
            },
            "Show the tray icon");

        var showTrayRow = SettingsUi.Row(
            "Show the tray icon",
            "If it's hidden, open agPod again from Start to reach Settings",
            _showTraySwitch);

        // Clicking the tray icon
        var trayChoices = new (TrayClickAction Value, string Label)[]
        {
            (TrayClickAction.Aod, "Show the AOD"),
            (TrayClickAction.Drawer, "Open the app drawer")
        };

        _trayActionSegmented = SettingsUi.Segmented(
            trayChoices,
            SettingsService.Instance.TrayClickAction,
            action =>
            {
                if (_loading) return;
                if (action == TrayClickAction.Drawer && SettingsService.Instance.Aod.Trigger == AodTrigger.TrayIcon)
                {
                    SettingsService.Instance.UpdateAod(a => a.Trigger = AodTrigger.TopCentre);
                    _conflictNote.Visibility = Visibility.Visible;
                }
                SettingsService.Instance.TrayClickAction = action;
            },
            "Clicking the tray icon");

        var trayActionRow = SettingsUi.Row(
            "Clicking the tray icon",
            "Double-click always opens Settings",
            _trayActionSegmented);

        _conflictNote = new TextBlock
        {
            Text = "The AOD now peeks from the top of the screen.",
            FontSize = 12,
            FontWeight = FontWeights.Medium,
            Margin = new Thickness(16, 0, 16, 10),
            TextWrapping = TextWrapping.Wrap,
            Visibility = Visibility.Collapsed
        };
        _conflictNote.SetResourceReference(TextBlock.ForegroundProperty, "Ps.TextSecondary");
        _conflictNote.SetResourceReference(TextBlock.FontFamilyProperty, "Geist");

        var trayActionContainer = new StackPanel();
        trayActionContainer.Children.Add(trayActionRow);
        trayActionContainer.Children.Add(_conflictNote);

        // Launch at startup
        _launchStartupSwitch = (CheckBox)SettingsUi.Switch(
            StartupRegistration.IsEnabled(),
            on =>
            {
                if (_loading) return;
                StartupRegistration.SetEnabled(on);
            },
            "Launch at startup");

        var launchRow = SettingsUi.Row(
            "Launch at startup",
            "Start agPod when you sign in to Windows",
            _launchStartupSwitch);

        var card = SettingsUi.Card(showTrayRow, trayActionContainer, launchRow);
        var traySec = SettingsUi.Section("TRAY ICON", card); traySec.Tag = "tray"; _mainStack.Children.Add(traySec);
    }

    public override void OnSettingsChanged(string? propertyName)
    {
        if (propertyName is nameof(SettingsService.PositionPreset) or nameof(SettingsService.AllowDragging)
            or nameof(SettingsService.PodLeaveDelayMs) or nameof(SettingsService.Opacity)
            or nameof(SettingsService.Theme) or nameof(SettingsService.ShowTrayIcon)
            or nameof(SettingsService.TrayClickAction) or nameof(SettingsService.HideInFullscreen)
            or nameof(SettingsService.AnimationMode) or nameof(SettingsService.Display) or null or "")
        {
            _loading = true;
            UpdatePositionVisuals();
            _allowDraggingSwitch.IsChecked = SettingsService.Instance.AllowDragging;

            SettingsUi.UpdateSegmented(_leaveDelaySegmented, SettingsService.Instance.PodLeaveDelayMs);

            int pct = (int)Math.Round(SettingsService.Instance.Opacity * 100);
            _opacitySlider.Value = pct;
            _opacityLabel.Text = $"{pct}%";

            SettingsUi.UpdateSegmented(_themeSegmented, SettingsService.Instance.Theme);

            _showTraySwitch.IsChecked = SettingsService.Instance.ShowTrayIcon;
            SettingsUi.UpdateSegmented(_trayActionSegmented, SettingsService.Instance.TrayClickAction);
            _launchStartupSwitch.IsChecked = StartupRegistration.IsEnabled();
            _fullscreenSwitch.IsChecked = SettingsService.Instance.HideInFullscreen;
            SettingsUi.UpdateSegmented(_animationSegmented, SettingsService.Instance.AnimationMode);
            SettingsUi.UpdateSelect(_displaySelect, SettingsService.Instance.Display);
            _loading = false;
        }
    }
}
