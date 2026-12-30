using System;
using System.Collections.Generic;
using System.Linq;
using System.Windows;
using System.Windows.Automation;
using System.Windows.Controls;
using System.Windows.Input;
using System.Windows.Media;
using System.Windows.Shapes;
using AgyPet.Config;
using AgyPet.Controls;
using AgyPet.Modules;
using AgyPet.Modules.Minis;

namespace AgyPet.Views.PodSettings.Pages;

public sealed class AodPage : SettingsPage
{
    public override string Id => "aod";

    public static bool TestAltModifier { get; set; }

    private readonly Action<string> _navigate;
    private readonly StackPanel _mainStack;
    private readonly CheckBox _aodEnableSwitch;

    private Border _previewStrip = null!;
    private Border _previewShell = null!;
    private StackPanel _previewMinisRow = null!;

    private StackPanel _minisSection = null!;
    private TextBlock _minisNoteTb = null!;
    private Border _minisCard = null!;
    private Border _triggerSegmented = null!;
    private CheckBox _overCardsSwitch = null!;
    private CheckBox _burnInSwitch = null!;
    private Slider _opacitySlider = null!;
    private TextBlock _opacityLabel = null!;

    private readonly List<IMiniProvider> _subscribedProviders = new();
    private string? _expandedMiniOptionsId;
    private bool _loading;

    public AodPage(Action<string> navigate)
    {
        _navigate = navigate;

        _aodEnableSwitch = (CheckBox)SettingsUi.Switch(SettingsService.Instance.AodEnabled, on =>
        {
            if (_loading) return;
            SettingsService.Instance.AodEnabled = on;
            UpdateMinisCardEnabledState();
            RefreshPreviewStrip();
        }, "Enable always-on display");

        _mainStack = SettingsUi.Page(
            "Always-on display",
            "When no mod has anything to show, the pod becomes a slim row of minis.",
            _aodEnableSwitch);

        Content = _mainStack;

        BuildPreviewStrip();
        BuildMinisSection();
        BuildBehaviourSection();

        RefreshPreviewStrip();
        RebuildMinisCard();
    }

    private void BuildPreviewStrip()
    {
        _previewStrip = new Border
        {
            Height = 64,
            CornerRadius = new CornerRadius(16),
            Margin = new Thickness(0, 0, 0, 18)
        };
        _previewStrip.SetResourceReference(Border.BackgroundProperty, "Ps.Desktop");

        var stack = new StackPanel
        {
            HorizontalAlignment = HorizontalAlignment.Center,
            VerticalAlignment = VerticalAlignment.Center
        };

        _previewShell = new Border
        {
            CornerRadius = new CornerRadius(18),
            Background = Brushes.Black,
            Padding = new Thickness(5),
            Opacity = 0.85,
            HorizontalAlignment = HorizontalAlignment.Center
        };

        _previewMinisRow = new StackPanel { Orientation = Orientation.Horizontal };
        _previewShell.Child = _previewMinisRow;
        stack.Children.Add(_previewShell);

        _previewStrip.Child = stack;
        _mainStack.Children.Add(_previewStrip);
    }

    private void RefreshPreviewStrip()
    {
        _previewMinisRow.Children.Clear();
        var aod = SettingsService.Instance.Aod;
        if (!aod.Enabled)
        {
            _previewShell.Visibility = Visibility.Collapsed;
            return;
        }

        var enabledMinis = MiniRegistry.Enabled(aod);
        if (enabledMinis.Count == 0)
        {
            _previewShell.Visibility = Visibility.Collapsed;
            return;
        }

        _previewShell.Visibility = Visibility.Visible;
        for (int i = 0; i < enabledMinis.Count; i++)
        {
            var p = enabledMinis[i];
            var mv = new MiniView(p);
            mv.Apply(p.MiniPresentation);
            mv.IsHitTestVisible = false;
            if (i < enabledMinis.Count - 1)
            {
                mv.Margin = new Thickness(0, 0, 5, 0);
            }
            _previewMinisRow.Children.Add(mv);
        }
    }

    private void BuildMinisSection()
    {
        _minisSection = new StackPanel { Margin = new Thickness(0, 0, 0, 18), Tag = "minis" };

        var headerGrid = new Grid { Margin = new Thickness(0, 0, 0, 8) };
        headerGrid.ColumnDefinitions.Add(new ColumnDefinition { Width = new GridLength(1, GridUnitType.Star) });
        headerGrid.ColumnDefinitions.Add(new ColumnDefinition { Width = GridLength.Auto });

        var headerTb = SettingsUi.CreateTextBlock("MINIS", 12, FontWeights.SemiBold, "Ps.TextSecondary");
        Grid.SetColumn(headerTb, 0);
        headerGrid.Children.Add(headerTb);

        _minisNoteTb = SettingsUi.CreateTextBlock("", 12, FontWeights.Medium, "Ps.TextSecondary");
        Grid.SetColumn(_minisNoteTb, 1);
        headerGrid.Children.Add(_minisNoteTb);

        _minisSection.Children.Add(headerGrid);

        _minisCard = new Border();
        _minisSection.Children.Add(_minisCard);

        _mainStack.Children.Add(_minisSection);
    }

    private void UpdateMinisCardEnabledState()
    {
        bool aodOn = SettingsService.Instance.AodEnabled;
        _minisCard.IsEnabled = aodOn;
        _minisCard.Opacity = aodOn ? 1.0 : 0.5;
    }

    private void RebuildMinisCard(string? focusedHandleId = null)
    {
        var aod = SettingsService.Instance.Aod;
        var activeProviders = MiniRegistry.Ordered(aod, MiniRegistry.Providers).ToList();

        int enabledCount = activeProviders.Count(p => aod.IsMiniEnabled(p.MiniId, p.DefaultEnabled));
        _minisNoteTb.Text = $"{enabledCount} on · drag to reorder";

        var cardRows = new List<UIElement>();
        Border? handleToFocus = null;

        for (int i = 0; i < activeProviders.Count; i++)
        {
            var provider = activeProviders[i];
            string id = provider.MiniId;
            bool isMiniOn = aod.IsMiniEnabled(id, provider.DefaultEnabled);

            // Row container with insertion line and drag-drop support
            var rowContainer = new StackPanel();

            var topInsertionLine = new Border
            {
                Height = 2,
                Margin = new Thickness(16, 0, 16, 0),
                Visibility = Visibility.Collapsed
            };
            topInsertionLine.SetResourceReference(Border.BackgroundProperty, "Ps.Text");
            rowContainer.Children.Add(topInsertionLine);
            var bottomInsertionLine = new Border
            {
                Height = 2,
                Margin = new Thickness(16, 0, 16, 0),
                Visibility = Visibility.Collapsed
            };
            bottomInsertionLine.SetResourceReference(Border.BackgroundProperty, "Ps.Text");

            // Leading: drag handle + ModChip
            var leadingPanel = new StackPanel
            {
                Orientation = Orientation.Horizontal,
                VerticalAlignment = VerticalAlignment.Center
            };

            var handle = new Border
            {
                Width = 24,
                Height = 24,
                Cursor = Cursors.SizeNS,
                Focusable = true,
                Background = Brushes.Transparent,
                Margin = new Thickness(0, 0, 8, 0)
            };
            AutomationProperties.SetName(handle, $"Move {provider.MiniName}");

            var handleIcon = new Path
            {
                Data = SettingsIcons.DragHandle,
                Width = 20,
                Height = 20,
                Stretch = Stretch.Uniform,
                HorizontalAlignment = HorizontalAlignment.Center,
                VerticalAlignment = VerticalAlignment.Center
            };
            handleIcon.SetResourceReference(Path.FillProperty, "Ps.TextTertiary");
            handle.Child = handleIcon;

            // Alt+Up / Alt+Down move row
            handle.PreviewKeyDown += (s, e) =>
            {
                bool isAlt = ((Keyboard.Modifiers & ModifierKeys.Alt) != 0) || e.Key == Key.System || TestAltModifier;
                Key actualKey = e.Key == Key.System ? e.SystemKey : e.Key;
                if (isAlt && (actualKey == Key.Up || actualKey == Key.Down))
                {
                    MoveMiniBy(id, actualKey == Key.Up ? -1 : 1);
                    e.Handled = true;
                }
            };

            // DragDrop setup
            Point dragStart = default;
            bool isDragging = false;
            handle.PreviewMouseLeftButtonDown += (_, e) =>
            {
                dragStart = e.GetPosition(null);
                isDragging = false;
            };
            handle.PreviewMouseMove += (_, e) =>
            {
                if (e.LeftButton == MouseButtonState.Pressed && !isDragging)
                {
                    Point cur = e.GetPosition(null);
                    if (Math.Abs(cur.X - dragStart.X) > SystemParameters.MinimumHorizontalDragDistance ||
                        Math.Abs(cur.Y - dragStart.Y) > SystemParameters.MinimumVerticalDragDistance)
                    {
                        isDragging = true;
                        DragDrop.DoDragDrop(handle, id, DragDropEffects.Move);
                        isDragging = false;
                    }
                }
            };
            handle.QueryContinueDrag += (_, e) =>
            {
                if (e.EscapePressed)
                {
                    e.Action = DragAction.Cancel;
                    e.Handled = true;
                }
            };

            if (id == focusedHandleId)
            {
                handleToFocus = handle;
            }

            // Chip
            var (chipColor, chipIcon) = GetMiniChipVisuals(provider);
            var chip = SettingsUi.ModChip(chipColor, chipIcon, 30);

            leadingPanel.Children.Add(handle);
            leadingPanel.Children.Add(chip);

            // Trailing: options button (if MiniOptions available) + switch
            var trailingControls = new List<UIElement>();

            if (provider.MiniOptions.Count > 0)
            {
                var optionsBtn = SettingsUi.IconButton(SettingsIcons.PodTray, $"{provider.MiniName} options", () =>
                {
                    _expandedMiniOptionsId = _expandedMiniOptionsId == id ? null : id;
                    RebuildMinisCard();
                });
                optionsBtn.IsEnabled = aod.Enabled && isMiniOn;
                optionsBtn.Opacity = (aod.Enabled && isMiniOn) ? 1.0 : 0.5;
                trailingControls.Add(optionsBtn);
            }

            var switchCb = (CheckBox)SettingsUi.Switch(isMiniOn, on =>
            {
                if (_loading) return;
                SettingsService.Instance.UpdateAod(a => a.Minis[id] = on);
                RebuildMinisCard();
                RefreshPreviewStrip();
            }, provider.MiniName);
            trailingControls.Add(switchCb);

            var rowBorder = SettingsUi.Row(leadingPanel, provider.MiniName, provider.MiniDescription, trailingControls.ToArray());

            // Dimming when mini is off
            if (!isMiniOn)
            {
                leadingPanel.Opacity = 0.6;
                if (rowBorder.Child is Grid rowGrid)
                {
                    var textStack = rowGrid.Children.OfType<StackPanel>().FirstOrDefault(sp => sp != leadingPanel);
                    if (textStack != null) textStack.Opacity = 0.6;
                }
            }

            // Drop support on row
            rowBorder.AllowDrop = true;
            rowBorder.DragEnter += (_, e) =>
            {
                if (e.Data.GetDataPresent(DataFormats.StringFormat))
                {
                    string draggedId = (string)e.Data.GetData(DataFormats.StringFormat);
                    if (draggedId != id)
                    {
                        topInsertionLine.Visibility = Visibility.Visible;
                        e.Effects = DragDropEffects.Move;
                        e.Handled = true;
                    }
                }
            };
            rowBorder.DragOver += (_, e) =>
            {
                if (e.Data.GetDataPresent(DataFormats.StringFormat))
                {
                    string draggedId = (string)e.Data.GetData(DataFormats.StringFormat);
                    if (draggedId != id)
                    {
                        bool after = e.GetPosition(rowBorder).Y > rowBorder.ActualHeight / 2;
                        topInsertionLine.Visibility = after ? Visibility.Collapsed : Visibility.Visible;
                        bottomInsertionLine.Visibility = after ? Visibility.Visible : Visibility.Collapsed;
                        e.Effects = DragDropEffects.Move;
                        e.Handled = true;
                    }
                }
            };
            rowBorder.DragLeave += (_, _) =>
            {
                topInsertionLine.Visibility = Visibility.Collapsed;
                bottomInsertionLine.Visibility = Visibility.Collapsed;
            };
            rowBorder.Drop += (_, e) =>
            {
                topInsertionLine.Visibility = Visibility.Collapsed;
                bottomInsertionLine.Visibility = Visibility.Collapsed;
                if (e.Data.GetDataPresent(DataFormats.StringFormat))
                {
                    string draggedId = (string)e.Data.GetData(DataFormats.StringFormat);
                    if (draggedId != id)
                    {
                        if (e.GetPosition(rowBorder).Y > rowBorder.ActualHeight / 2) DropMiniAfter(draggedId, id);
                        else DropMiniBefore(draggedId, id);
                        e.Handled = true;
                    }
                }
            };

            rowContainer.Children.Add(rowBorder);
            rowContainer.Children.Add(bottomInsertionLine);

            // Expanded options panel
            if (_expandedMiniOptionsId == id && provider.MiniOptions.Count > 0)
            {
                var optionsPanel = CreateMiniOptionsPanel(provider, aod, isMiniOn);
                rowContainer.Children.Add(optionsPanel);
            }

            cardRows.Add(rowContainer);
        }

        var newCard = SettingsUi.Card(cardRows.ToArray());
        var innerChild = newCard.Child;
        newCard.Child = null;
        _minisCard.Child = innerChild;
        _minisCard.CornerRadius = newCard.CornerRadius;
        _minisCard.SetResourceReference(Border.BackgroundProperty, "Ps.Card");
        _minisCard.SetResourceReference(Border.BorderBrushProperty, "Ps.CardBorder");
        _minisCard.BorderThickness = newCard.BorderThickness;

        UpdateMinisCardEnabledState();

        if (handleToFocus != null)
        {
            handleToFocus.Focus();
        }
    }

    private void MoveMiniBy(string id, int delta)
    {
        var aod = SettingsService.Instance.Aod;
        var active = MiniRegistry.Ordered(aod, MiniRegistry.Providers).ToList();
        int curIdx = active.FindIndex(p => p.MiniId == id);
        if (curIdx < 0) return;
        int targetIdx = curIdx + delta;
        if (targetIdx < 0 || targetIdx >= active.Count) return;

        var newIds = active.Select(p => p.MiniId).ToList();
        newIds.RemoveAt(curIdx);
        newIds.Insert(targetIdx, id);

        var currentOrder = aod.Order ?? new List<string>();
        var completeOrder = newIds.Concat(currentOrder.Except(newIds)).ToList();
        SettingsService.Instance.UpdateAod(a => a.Order = completeOrder);

        RebuildMinisCard(focusedHandleId: id);
        RefreshPreviewStrip();
    }

    private void DropMiniBefore(string draggedId, string targetId)
    {
        var aod = SettingsService.Instance.Aod;
        var active = MiniRegistry.Ordered(aod, MiniRegistry.Providers).ToList();
        int curIdx = active.FindIndex(p => p.MiniId == draggedId);
        int targetIdx = active.FindIndex(p => p.MiniId == targetId);
        if (curIdx < 0 || targetIdx < 0 || curIdx == targetIdx) return;

        var newIds = active.Select(p => p.MiniId).ToList();
        newIds.RemoveAt(curIdx);
        if (targetIdx > curIdx) targetIdx--;
        newIds.Insert(targetIdx, draggedId);

        var currentOrder = aod.Order ?? new List<string>();
        var completeOrder = newIds.Concat(currentOrder.Except(newIds)).ToList();
        SettingsService.Instance.UpdateAod(a => a.Order = completeOrder);

        RebuildMinisCard();
        RefreshPreviewStrip();
    }

    private void DropMiniAfter(string draggedId, string targetId)
    {
        var aod = SettingsService.Instance.Aod;
        var ids = MiniRegistry.Ordered(aod, MiniRegistry.Providers).Select(p => p.MiniId).ToList();
        if (!ids.Remove(draggedId)) return;
        int targetIdx = ids.IndexOf(targetId);
        if (targetIdx < 0) return;
        ids.Insert(targetIdx + 1, draggedId);
        var completeOrder = ids.Concat((aod.Order ?? new List<string>()).Except(ids)).ToList();
        SettingsService.Instance.UpdateAod(a => a.Order = completeOrder);
        RebuildMinisCard();
        RefreshPreviewStrip();
    }

    private (Color Color, Geometry Icon) GetMiniChipVisuals(IMiniProvider provider)
    {
        var pres = provider.MiniPresentation;
        if (pres.Visible && pres.Surface != Colors.Transparent && pres.Icon != Geometry.Empty)
        {
            return (pres.Surface, pres.Icon);
        }

        string id = provider.MiniId;
        if (id.StartsWith("calendar")) return (ModColors.Calendar, SettingsIcons.Calendar);
        if (id.StartsWith("music")) return (ModColors.Music, SettingsIcons.Music);
        if (id.StartsWith("pomodoro")) return (ModColors.Pomodoro, SettingsIcons.Pomodoro);
        if (id.StartsWith("screenshot")) return (ModColors.Screenshots, SettingsIcons.Screenshots);
        if (id.StartsWith("download")) return (ModColors.Downloads, SettingsIcons.Downloads);
        if (id.StartsWith("dictation")) return (ModColors.Dictation, SettingsIcons.Dictation);
        if (id.StartsWith("wifi") || id.StartsWith("captive")) return (ModColors.SystemMod, SettingsIcons.Wifi);
        if (id.StartsWith("antigravity")) return (ModColors.Antigravity, SettingsIcons.Antigravity);
        if (id == "datetime") return (Colors.White, provider.MiniIcon);
        if (id == "battery") return (PodPalette.Green, provider.MiniIcon);

        return (Colors.White, provider.MiniIcon);
    }

    private UIElement CreateMiniOptionsPanel(IMiniProvider provider, AodSettings settings, bool isMiniOn)
    {
        string id = provider.MiniId;
        var panel = new StackPanel { Margin = new Thickness(48, 6, 16, 12) };

        var previewShell = new Border
        {
            Height = 32,
            Background = Brushes.Black,
            CornerRadius = new CornerRadius(16),
            Padding = new Thickness(4, 3, 4, 3),
            HorizontalAlignment = HorizontalAlignment.Left,
            Margin = new Thickness(0, 0, 0, 10)
        };
        var preview = new MiniView(provider);
        preview.Apply(provider.MiniPresentation);
        preview.IsHitTestVisible = false;
        previewShell.Child = preview;
        panel.Children.Add(previewShell);

        var validationError = SettingsUi.CreateTextBlock("", 12, FontWeights.Medium, "Ps.Danger");
        validationError.Margin = new Thickness(0, 0, 0, 6);
        validationError.Visibility = Visibility.Collapsed;
        panel.Children.Add(validationError);

        var currentValues = new Dictionary<string, string>();
        foreach (var opt in provider.MiniOptions)
        {
            if (opt is MiniToggleOption to)
                currentValues[opt.Key] = settings.GetToggle(id, to) ? "true" : "false";
            else if (opt is MiniChoiceOption co)
                currentValues[opt.Key] = settings.GetChoice(id, co);
        }

        var controlRows = new List<(MiniOption Option, FrameworkElement Element)>();

        void UpdateDependentState()
        {
            if (id == DateTimeMini.Id)
            {
                bool showDate = currentValues.TryGetValue("showDate", out string? sd) && sd != "false";
                bool showTime = currentValues.TryGetValue("showTime", out string? st) && st != "false";

                foreach (var (opt, elem) in controlRows)
                {
                    if (opt.Key == "dateFormat")
                    {
                        elem.IsEnabled = showDate;
                        elem.Opacity = showDate ? 1.0 : 0.5;
                    }
                    else if (opt.Key == "timeFormat")
                    {
                        elem.IsEnabled = showTime;
                        elem.Opacity = showTime ? 1.0 : 0.5;
                    }
                    else if (opt.Key == "order")
                    {
                        bool both = showDate && showTime;
                        elem.IsEnabled = both;
                        elem.Opacity = both ? 1.0 : 0.5;
                    }
                }
            }
        }

        foreach (var opt in provider.MiniOptions)
        {
            if (opt is MiniToggleOption toggleOpt)
            {
                CheckBox? toggle = null;
                toggle = (CheckBox)SettingsUi.Switch(currentValues[opt.Key] == "true", on =>
                {
                    string oldVal = currentValues[opt.Key];
                    string newVal = on ? "true" : "false";
                    currentValues[opt.Key] = newVal;
                    string? err = provider.ValidateMiniOptions(currentValues);
                    if (err != null)
                    {
                        currentValues[opt.Key] = oldVal;
                        if (toggle != null) toggle.IsChecked = oldVal == "true";
                        validationError.Text = err;
                        validationError.Visibility = Visibility.Visible;
                        return;
                    }
                    validationError.Visibility = Visibility.Collapsed;
                    SettingsService.Instance.UpdateAod(a =>
                    {
                        if (!a.MiniOptions.TryGetValue(id, out var map)) a.MiniOptions[id] = map = new();
                        map[opt.Key] = newVal;
                    });
                    preview.Apply(provider.MiniPresentation);
                    UpdateDependentState();
                    RefreshPreviewStrip();
                }, toggleOpt.Label);

                var row = SettingsUi.Row(toggleOpt.Label, toggleOpt.Description, toggle);
                controlRows.Add((opt, row));
                panel.Children.Add(row);
            }
            else if (opt is MiniChoiceOption choiceOpt)
            {
                ComboBox? select = null;
                var choices = choiceOpt.Choices.ToArray();
                select = SettingsUi.Select(choices, currentValues[opt.Key], newVal =>
                {
                    string oldVal = currentValues[opt.Key];
                    currentValues[opt.Key] = newVal;
                    string? err = provider.ValidateMiniOptions(currentValues);
                    if (err != null)
                    {
                        currentValues[opt.Key] = oldVal;
                        if (select != null) SettingsUi.UpdateSelect(select, oldVal);
                        validationError.Text = err;
                        validationError.Visibility = Visibility.Visible;
                        return;
                    }
                    validationError.Visibility = Visibility.Collapsed;
                    SettingsService.Instance.UpdateAod(a =>
                    {
                        if (!a.MiniOptions.TryGetValue(id, out var map)) a.MiniOptions[id] = map = new();
                        map[opt.Key] = newVal;
                    });
                    preview.Apply(provider.MiniPresentation);
                    UpdateDependentState();
                    RefreshPreviewStrip();
                }, choiceOpt.Label);

                var row = SettingsUi.Row(choiceOpt.Label, choiceOpt.Description, select);
                controlRows.Add((opt, row));
                panel.Children.Add(row);
            }
        }

        UpdateDependentState();

        panel.IsEnabled = settings.Enabled && isMiniOn;
        panel.Opacity = (settings.Enabled && isMiniOn) ? 1.0 : 0.5;

        return panel;
    }

    private void BuildBehaviourSection()
    {
        var aod = SettingsService.Instance.Aod;

        // Show the AOD Segmented
        var triggerChoices = new (AodTrigger Value, string Label)[]
        {
            (AodTrigger.Always, "Always"),
            (AodTrigger.TopCentre, "Peek from top"),
            (AodTrigger.TrayIcon, "Tray click")
        };

        _triggerSegmented = SettingsUi.Segmented(triggerChoices, aod.Trigger, trigger =>
        {
            if (_loading) return;
            SettingsService.Instance.UpdateAod(a => a.Trigger = trigger);
            // Conflict rule: choosing Tray click sets TrayClickAction = Aod
            if (trigger == AodTrigger.TrayIcon)
            {
                SettingsService.Instance.TrayClickAction = TrayClickAction.Aod;
            }
        }, "Show the AOD");

        var triggerRow = SettingsUi.Row(
            "Show the AOD",
            "Peek drops it down while your pointer is at the top centre of the screen",
            _triggerSegmented);

        _overCardsSwitch = SettingsUi.Switch(aod.OverCards, on =>
        {
            if (_loading) return;
            SettingsService.Instance.UpdateAod(a => a.OverCards = on);
        }, "Open the AOD over a mod card");
        var swapRow = SettingsUi.Row(
            "Open the AOD over a mod card",
            "Touch the top centre of the screen to swap the cards for the AOD; they come back when the pointer leaves",
            _overCardsSwitch);

        var (opacityPanel, opacitySlider, opacityLabel) = SettingsUi.PercentSlider(AodSettings.MinOpacity, 100, 5, aod.Opacity, pct =>
        {
            if (_loading) return;
            SettingsService.Instance.UpdateAod(a => a.Opacity = pct);
        }, "AOD opacity");
        _opacitySlider = opacitySlider;
        _opacityLabel = opacityLabel;
        var transRow = SettingsUi.Row(
            "Opacity",
            "How see-through the AOD is; fully opaque while the pointer is over it",
            opacityPanel);

        _burnInSwitch = SettingsUi.Switch(aod.BurnIn, on =>
        {
            if (_loading) return;
            SettingsService.Instance.UpdateAod(a => a.BurnIn = on);
        }, "Burn-in protection");
        var burnInRow = SettingsUi.Row(
            "Burn-in protection",
            "Shifts the AOD a pixel or two every few minutes when it's always shown",
            _burnInSwitch);

        var behaviourCard = SettingsUi.Card(triggerRow, swapRow, transRow, burnInRow);
        var behaviourSection = SettingsUi.Section("BEHAVIOUR", behaviourCard); behaviourSection.Tag = "behaviour";
        _mainStack.Children.Add(behaviourSection);
    }

    public override void Load()
    {
        foreach (var p in MiniRegistry.AllProviders)
        {
            p.MiniPresentationChanged += OnMiniPresentationChanged;
            _subscribedProviders.Add(p);
        }
    }

    private void OnMiniPresentationChanged(object? sender, EventArgs e)
    {
        Dispatcher.BeginInvoke(() =>
        {
            RefreshPreviewStrip();
            RebuildMinisCard();
        });
    }

    public override void OnSettingsChanged(string? propertyName)
    {
        if (propertyName is nameof(SettingsService.Aod) or nameof(SettingsService.AodEnabled)
            or nameof(SettingsService.ScreenshotsEnabled) or nameof(SettingsService.DownloadsEnabled) or nameof(SettingsService.DictationEnabled)
            or null or "")
        {
            _loading = true;
            _aodEnableSwitch.IsChecked = SettingsService.Instance.AodEnabled;
            UpdateMinisCardEnabledState();
            SettingsUi.UpdateSegmented(_triggerSegmented, SettingsService.Instance.Aod.Trigger);
            _overCardsSwitch.IsChecked = SettingsService.Instance.Aod.OverCards;
            _burnInSwitch.IsChecked = SettingsService.Instance.Aod.BurnIn;
            _opacitySlider.Value = SettingsService.Instance.Aod.Opacity;
            _opacityLabel.Text = $"{SettingsService.Instance.Aod.Opacity}%";
            RefreshPreviewStrip();
            RebuildMinisCard();
            _loading = false;
        }
    }

    public override void Dispose()
    {
        foreach (var p in _subscribedProviders)
        {
            p.MiniPresentationChanged -= OnMiniPresentationChanged;
        }
        _subscribedProviders.Clear();
    }
}
