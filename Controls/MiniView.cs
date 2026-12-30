using System;
using System.Collections.Generic;
using System.Globalization;
using System.Linq;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Input;
using System.Windows.Media;
using System.Windows.Media.Animation;
using System.Windows.Threading;
using AgyPet.Modules.Minis;

namespace AgyPet.Controls;

// One mini: a dynamic-width 26-high pill with a black icon and one line of black text (docs/standard-mods-plan.md §1.3).
public sealed class MiniView : Border
{
    private readonly System.Windows.Shapes.Path _icon = new()
    {
        Width = PodVisualSpec.MiniIconSize, Height = PodVisualSpec.MiniIconSize, Stretch = Stretch.Uniform,
        Fill = Brushes.Black, VerticalAlignment = VerticalAlignment.Center
    };
    private readonly TextBlock _text = new()
    {
        FontSize = PodVisualSpec.MiniFontSize, FontWeight = FontWeights.SemiBold, Foreground = Brushes.Black,
        TextTrimming = TextTrimming.CharacterEllipsis, VerticalAlignment = VerticalAlignment.Center,
        Margin = new Thickness(PodVisualSpec.MiniIconGap, 0, 0, 0)
    };
    private readonly TextBlock _secondaryText = new()
    {
        FontSize = PodVisualSpec.MiniFontSize, FontWeight = FontWeights.Medium, Foreground = Brushes.Black,
        VerticalAlignment = VerticalAlignment.Center,
        Margin = new Thickness(PodVisualSpec.MiniIconGap, 0, 0, 0),
        Visibility = Visibility.Collapsed
    };

    private readonly MovingText? _moving; // in _text's place

    public IMiniProvider Provider { get; }
    public string Text => _moving?.Text ?? _text.Text;
    public string SecondaryText => _secondaryText.Text;

    public MiniView(IMiniProvider provider)
    {
        Provider = provider;
        Height = PodVisualSpec.MiniHeight;
        CornerRadius = new CornerRadius(PodVisualSpec.MiniHeight / 2);
        Padding = new Thickness(PodVisualSpec.MiniPaddingX, 0, PodVisualSpec.MiniPaddingX, 0);
        if (Application.Current?.TryFindResource("Geist") is FontFamily geist)
        {
            _text.FontFamily = geist;
            _secondaryText.FontFamily = geist;
        }
        else
        {
            _text.SetResourceReference(TextBlock.FontFamilyProperty, "Geist");
            _secondaryText.SetResourceReference(TextBlock.FontFamilyProperty, "Geist");
        }

        double maxTextWidth = Math.Max(0, PodVisualSpec.MiniMaxWidth - (2 * PodVisualSpec.MiniPaddingX + PodVisualSpec.MiniIconSize + PodVisualSpec.MiniIconGap));
        _text.MaxWidth = maxTextWidth;

        var row = new StackPanel { Orientation = Orientation.Horizontal, HorizontalAlignment = HorizontalAlignment.Center };
        row.Children.Add(provider.MiniIcon == WaveLips.Still ? new WaveLips(PodVisualSpec.MiniIconSize) : _icon);
        if (provider.MovingMini)
        {
            _moving = new MovingText(PodVisualSpec.MiniFontSize, 16, spare: PodVisualSpec.MiniPaddingX)
                { MaxWidth = maxTextWidth, Margin = new Thickness(PodVisualSpec.MiniIconGap, 0, 0, 0), VerticalAlignment = VerticalAlignment.Center };
            // Every time the always-on display comes up, its words are new.
            IsVisibleChanged += (_, _) => { if (IsVisible) _moving.Replay(); };
        }
        row.Children.Add((UIElement?)_moving ?? _text);
        row.Children.Add(_secondaryText);
        Child = row;
        System.Windows.Automation.AutomationProperties.SetName(this, provider.MiniName);
        Apply(provider.MiniPresentation);
    }

    public void Apply(MiniPresentation presentation)
    {
        Background = new SolidColorBrush(presentation.Surface);
        _icon.Data = presentation.Icon;
        _text.Text = presentation.Text;
        _moving?.Set(presentation.Text, move: IsVisible);
        _secondaryText.Text = presentation.SecondaryText ?? "";
        UpdateDynamicWidth(presentation.Text, presentation.SecondaryText);
    }

    private void UpdateDynamicWidth(string text, string? secondary)
    {
        double baseWidth = 2 * PodVisualSpec.MiniPaddingX + PodVisualSpec.MiniIconSize + PodVisualSpec.MiniIconGap;
        double primaryWidth = MeasureText(text, FontWeights.SemiBold);
        if (string.IsNullOrEmpty(secondary))
        {
            _secondaryText.Visibility = Visibility.Collapsed;
            _text.MaxWidth = Math.Max(0, PodVisualSpec.MiniMaxWidth - baseWidth);
            double total = baseWidth + primaryWidth;
            Width = Math.Clamp(Math.Ceiling(total), PodVisualSpec.MiniHeight, PodVisualSpec.MiniMaxWidth);
        }
        else
        {
            double secWidth = MeasureText(secondary, FontWeights.Medium);
            double spaceForPrimary = PodVisualSpec.MiniMaxWidth - (baseWidth + PodVisualSpec.MiniIconGap + secWidth);
            if (spaceForPrimary >= 10)
            {
                _secondaryText.Visibility = Visibility.Visible;
                _text.MaxWidth = spaceForPrimary;
                double total = baseWidth + Math.Min(primaryWidth, spaceForPrimary) + PodVisualSpec.MiniIconGap + secWidth;
                Width = Math.Clamp(Math.Ceiling(total), PodVisualSpec.MiniHeight, PodVisualSpec.MiniMaxWidth);
            }
            else
            {
                _secondaryText.Visibility = Visibility.Collapsed;
                _text.MaxWidth = Math.Max(0, PodVisualSpec.MiniMaxWidth - baseWidth);
                double total = baseWidth + primaryWidth;
                Width = Math.Clamp(Math.Ceiling(total), PodVisualSpec.MiniHeight, PodVisualSpec.MiniMaxWidth);
            }
        }
    }

    private double MeasureText(string text, FontWeight weight)
    {
        if (string.IsNullOrEmpty(text)) return 0.0;
        var family = (Application.Current?.TryFindResource(_moving != null ? "Allo" : "Geist") as FontFamily) ?? _text.FontFamily;
        var typeface = new Typeface(family, _text.FontStyle, weight, _text.FontStretch);
        var formatted = new FormattedText(
            text,
            CultureInfo.InvariantCulture,
            FlowDirection.LeftToRight,
            typeface,
            _text.FontSize,
            Brushes.Black,
            1.0);
        return formatted.WidthIncludingTrailingWhitespace;
    }
}

// The AOD shell: black, 32 high; expand_content, the minis (3-DIP gaps), then more_horiz. Supports expandable minis (§1.4).
public sealed class AodView : Border
{
    private readonly Grid _root = new();
    private readonly StackPanel _row = new() { Orientation = Orientation.Horizontal };
    // expand_content, the minis, then more_horiz, inside the shell's 8 × 3 padding.
    private readonly StackPanel _bar = new()
    {
        Orientation = Orientation.Horizontal,
        Margin = new Thickness(PodVisualSpec.AodPaddingX, PodVisualSpec.AodInset, PodVisualSpec.AodPaddingX, PodVisualSpec.AodInset)
    };
    private readonly Button _expandButton = CreateShellButton(MaterialSymbols.ExpandContent, "Full-screen clock", new Thickness(0, 0, PodVisualSpec.AodGap, 0));
    private readonly Button _moreButton = CreateShellButton(MaterialSymbols.MoreHoriz, "All modules", new Thickness(PodVisualSpec.AodGap, 0, 0, 0));
    private readonly Canvas _expandedCanvas = new();
    private readonly Border _expandedFrame = new()
    {
        CornerRadius = new CornerRadius(20),
        Padding = new Thickness(8),
        VerticalAlignment = VerticalAlignment.Top,
        Visibility = Visibility.Collapsed
    };
    private readonly StackPanel _expandedContent = new();
    private readonly Grid _expandedHeader = new() { Height = 16, Cursor = Cursors.Hand };
    private readonly System.Windows.Shapes.Path _expandedHeaderIcon = new()
    {
        Width = 16, Height = 16, Stretch = Stretch.Uniform, Fill = Brushes.Black, VerticalAlignment = VerticalAlignment.Center
    };
    private readonly TextBlock _expandedHeaderTitle = new()
    {
        FontSize = 12, FontWeight = FontWeights.SemiBold, Foreground = Brushes.Black,
        VerticalAlignment = VerticalAlignment.Center, Margin = new Thickness(4, 0, 0, 0)
    };
    private readonly TextBlock _expandedHeaderSecondary = new()
    {
        FontSize = 12, FontWeight = FontWeights.Medium, Foreground = Brushes.Black,
        VerticalAlignment = VerticalAlignment.Center, Margin = new Thickness(4, 0, 0, 0),
        Visibility = Visibility.Collapsed
    };
    private readonly ContentPresenter _expandedCustomView = new() { Margin = new Thickness(0, 6, 0, 0) };
    private readonly DispatcherTimer _hoverCollapseTimer = new();
    private readonly DispatcherTimer _hoverExpandTimer = new() { Interval = TimeSpan.FromMilliseconds(PodVisualSpec.HoverExpandDelayMs) };
    private MiniView? _hoverTarget;

    private IMiniProvider? _expandedMini;
    private double _collapsedMiniWidth = PodVisualSpec.MiniWidth;
    private double _expandedTargetHeight; // the frame's full height while open or animating closed
    private bool _closing;

    // Tests turn this off to read final sizes straight away. Settings → Animations (and Windows' setting) can too.
    public static bool AnimationsEnabled { get; set; } = true;
    private static bool Animate => AnimationsEnabled && PodMotion.Morphs;

    public TranslateTransform Slide { get; } = new();
    public IMiniProvider? ExpandedMini => _expandedMini;
    public bool IsAnyMiniExpanded => _expandedMini != null;
    // How far below the pod's top the expanded frame reaches; the shell itself never grows.
    public double ExpandedMiniHeight => _expandedMini != null || _closing ? _expandedTargetHeight + 2 * PodVisualSpec.AodInset : 0.0;
    public Border ExpandedFrame => _expandedFrame;
    public FrameworkElement? ExpandedCustomView => _expandedCustomView.Content as FrameworkElement;
    public bool IsDragging { get; set; }

    public event EventHandler? ExpandedChanged;
    // The more_horiz button was clicked: the host opens the All modules drawer.
    public event EventHandler? MoreRequested;
    // The expand_content button was clicked: the host opens the full-screen clock.
    public event EventHandler? ClockRequested;
    public Button MoreButton => _moreButton;
    public Button ExpandButton => _expandButton;

    // A 16 × 16 white Material glyph (its own padding kept) with a faint circle on hover.
    // It's a Button, so the pod's drag-and-click handling leaves it alone.
    private static Button CreateShellButton(Geometry symbol, string name, Thickness margin)
    {
        var hit = new FrameworkElementFactory(typeof(Border), "Hit");
        hit.SetValue(Border.BackgroundProperty, Brushes.Transparent);
        hit.SetValue(Border.CornerRadiusProperty, new CornerRadius(PodVisualSpec.AodButtonSize / 2));
        var glyph = new FrameworkElementFactory(typeof(System.Windows.Shapes.Path));
        glyph.SetValue(System.Windows.Shapes.Path.DataProperty, MaterialSymbols.Framed(symbol));
        glyph.SetValue(System.Windows.Shapes.Shape.FillProperty, new SolidColorBrush(PodVisualSpec.White));
        glyph.SetValue(System.Windows.Shapes.Shape.StretchProperty, Stretch.Uniform);
        hit.AppendChild(glyph);

        var template = new ControlTemplate(typeof(Button)) { VisualTree = hit };
        var hover = new Trigger { Property = UIElement.IsMouseOverProperty, Value = true };
        hover.Setters.Add(new Setter(Border.BackgroundProperty, new SolidColorBrush(Color.FromArgb(0x33, 0xFF, 0xFF, 0xFF)), "Hit"));
        template.Triggers.Add(hover);

        var button = new Button
        {
            Width = PodVisualSpec.AodButtonSize,
            Height = PodVisualSpec.AodButtonSize,
            Margin = margin,
            VerticalAlignment = VerticalAlignment.Center,
            Cursor = Cursors.Hand,
            Focusable = false,
            Template = template,
            ToolTip = name
        };
        System.Windows.Automation.AutomationProperties.SetName(button, name);
        return button;
    }

    public AodView()
    {
        Height = PodVisualSpec.AodShellHeight;
        CornerRadius = new CornerRadius(PodVisualSpec.AodShellHeight / 2);
        Background = Brushes.Black;
        RenderTransform = Slide;
        Visibility = Visibility.Collapsed;

        _expandedHeaderTitle.SetResourceReference(TextBlock.FontFamilyProperty, "Geist");
        _expandedHeaderSecondary.SetResourceReference(TextBlock.FontFamilyProperty, "Geist");
        var headerStack = new StackPanel { Orientation = Orientation.Horizontal };
        headerStack.Children.Add(_expandedHeaderIcon);
        headerStack.Children.Add(_expandedHeaderTitle);
        headerStack.Children.Add(_expandedHeaderSecondary);
        _expandedHeader.Children.Add(headerStack);
        _expandedHeader.MouseLeftButtonUp += (_, _) => _expandedMini?.OnMiniClicked();

        _expandedContent.Children.Add(_expandedHeader);
        _expandedContent.Children.Add(_expandedCustomView);
        _expandedFrame.Child = _expandedContent;

        _expandedCanvas.Children.Add(_expandedFrame);
        _moreButton.Click += (_, _) => MoreRequested?.Invoke(this, EventArgs.Empty);
        _expandButton.Click += (_, _) => ClockRequested?.Invoke(this, EventArgs.Empty);
        _bar.Children.Add(_expandButton);
        _bar.Children.Add(_row);
        _bar.Children.Add(_moreButton);
        _root.Children.Add(_bar);
        _root.Children.Add(_expandedCanvas);
        Child = _root;

        // Hovering an expandable mini expands it; leaving the AOD collapses it after the pod-wide leave delay.
        MouseEnter += (_, _) => _hoverCollapseTimer.Stop();
        MouseLeave += (_, _) =>
        {
            _hoverExpandTimer.Stop(); _hoverTarget = null;
            if (IsAnyMiniExpanded && !IsDragging)
            {
                _hoverCollapseTimer.Interval = TimeSpan.FromMilliseconds(PodVisualSpec.PodLeaveDelayMs);
                _hoverCollapseTimer.Start();
            }
        };
        _hoverCollapseTimer.Tick += (_, _) =>
        {
            _hoverCollapseTimer.Stop();
            if (IsAnyMiniExpanded && !IsDragging && !IsMouseOver) CollapseExpanded();
        };
        _hoverExpandTimer.Tick += (_, _) =>
        {
            _hoverExpandTimer.Stop();
            if (_hoverTarget is { IsMouseOver: true } view && view.Provider.IsExpandable && view.Provider != _expandedMini) Expand(view.Provider);
            _hoverTarget = null;
        };
    }

    public IEnumerable<MiniView> Minis => _row.Children.OfType<MiniView>();
    public int MiniCount => _row.Children.Count;

    public void SetMinis(IReadOnlyList<IMiniProvider> providers)
    {
        _row.Children.Clear();
        foreach (var provider in providers)
        {
            var view = new MiniView(provider);
            if (_row.Children.Count > 0) view.Margin = new Thickness(PodVisualSpec.AodGap, 0, 0, 0);
            view.MouseEnter += (_, _) =>
            {
                if (!view.Provider.IsExpandable || view.Provider == _expandedMini || IsDragging) return;
                _hoverTarget = view;
                _hoverExpandTimer.Stop(); _hoverExpandTimer.Start();
            };
            view.MouseLeave += (_, _) => { if (_hoverTarget == view) { _hoverExpandTimer.Stop(); _hoverTarget = null; } };
            _row.Children.Add(view);
        }
        UpdateShellWidth();
    }

    public void RefreshMinis()
    {
        foreach (var view in Minis) view.Apply(view.Provider.MiniPresentation);
        if (_expandedMini != null)
        {
            _expandedFrame.Background = new SolidColorBrush(_expandedMini.MiniPresentation.Surface);
            _expandedHeaderIcon.Data = _expandedMini.MiniPresentation.Icon;
            _expandedHeaderTitle.Text = _expandedMini.MiniPresentation.Text;
            _expandedHeaderSecondary.Text = _expandedMini.MiniPresentation.SecondaryText ?? "";
            _expandedHeaderSecondary.Visibility = string.IsNullOrEmpty(_expandedMini.MiniPresentation.SecondaryText) ? Visibility.Collapsed : Visibility.Visible;
            if (_expandedCustomView.Content is FrameworkElement custom)
                _expandedMini.ApplyExpanded(custom);
        }
        UpdateShellWidth();
    }

    private void UpdateShellWidth()
    {
        // The row and the shell stay as they are; an expanded mini's frame grows down from its own spot and overflows below.
        Width = PodVisualSpec.GetAodShellWidth(Minis.Select(m => m.Width));
        Height = PodVisualSpec.AodShellHeight;
        if (_expandedMini != null)
        {
            _expandedFrame.Width = _collapsedMiniWidth;
            Canvas.SetLeft(_expandedFrame, PodVisualSpec.AodMinisLeft + LeftOf(_expandedMini));
        }
    }

    // Offset of a mini from the row's left edge.
    private double LeftOf(IMiniProvider provider)
    {
        double x = 0;
        foreach (var view in Minis)
        {
            if (view.Provider == provider) return x;
            x += view.Width + PodVisualSpec.AodGap;
        }
        return 0;
    }

    public void ToggleExpand(IMiniProvider provider)
    {
        if (_expandedMini == provider) CollapseExpanded();
        else Expand(provider);
    }

    public void Expand(IMiniProvider provider)
    {
        if (!provider.IsExpandable) return;
        _hoverCollapseTimer.Stop();
        _expandedMini = provider;
        var miniView = Minis.FirstOrDefault(m => m.Provider == provider);
        _collapsedMiniWidth = miniView?.Width ?? PodVisualSpec.MiniWidth;

        _expandedFrame.Background = new SolidColorBrush(provider.MiniPresentation.Surface);
        _expandedHeaderIcon.Data = provider.MiniPresentation.Icon;
        _expandedHeaderTitle.Text = provider.MiniPresentation.Text;
        _expandedHeaderSecondary.Text = provider.MiniPresentation.SecondaryText ?? "";
        _expandedHeaderSecondary.Visibility = string.IsNullOrEmpty(provider.MiniPresentation.SecondaryText) ? Visibility.Collapsed : Visibility.Visible;

        var customView = provider.CreateExpandedView();
        _expandedCustomView.Content = customView;
        if (customView != null) provider.ApplyExpanded(customView);

        _closing = false;
        Canvas.SetTop(_expandedFrame, PodVisualSpec.AodInset);
        _expandedFrame.Visibility = Visibility.Visible;
        UpdateShellWidth();
        _expandedFrame.BeginAnimation(HeightProperty, null);
        _expandedContent.BeginAnimation(OpacityProperty, null);
        _expandedFrame.Height = double.NaN;
        _expandedContent.Opacity = 1;
        _expandedFrame.Measure(new Size(_collapsedMiniWidth, double.PositiveInfinity));
        _expandedTargetHeight = Math.Max(PodVisualSpec.MiniHeight, _expandedFrame.DesiredSize.Height);
        ExpandedChanged?.Invoke(this, EventArgs.Empty); // the host makes room for the full height first
        if (Animate)
        {
            // Grows out of the mini: height from the pill's 26 to the content, then the content fades in.
            var grow = new DoubleAnimation(PodVisualSpec.MiniHeight, _expandedTargetHeight, TimeSpan.FromMilliseconds(220))
            { EasingFunction = new CubicEase { EasingMode = EasingMode.EaseOut } };
            grow.Completed += (_, _) => { if (_expandedMini == provider && !_closing) { _expandedFrame.BeginAnimation(HeightProperty, null); _expandedFrame.Height = double.NaN; _expandedContent.Opacity = 1; } };
            _expandedFrame.Height = PodVisualSpec.MiniHeight; // no full-height first frame before the animation ticks
            _expandedFrame.BeginAnimation(HeightProperty, grow);
            _expandedContent.Opacity = 0;
            _expandedContent.BeginAnimation(OpacityProperty, new DoubleAnimation(0, 1, TimeSpan.FromMilliseconds(160)) { BeginTime = TimeSpan.FromMilliseconds(70) });
        }
        UpdateLayout();
    }

    public void CollapseExpanded()
    {
        if (_expandedMini == null) return;
        _hoverCollapseTimer.Stop();
        _expandedMini = null;
        if (!Animate) { FinishCollapse(); return; }
        // Shrinks back into the mini: the content fades first, then the frame closes to the pill's height.
        _closing = true;
        double from = _expandedFrame.ActualHeight > 0 ? _expandedFrame.ActualHeight : _expandedTargetHeight;
        var shrink = new DoubleAnimation(from, PodVisualSpec.MiniHeight, TimeSpan.FromMilliseconds(180))
        { EasingFunction = new CubicEase { EasingMode = EasingMode.EaseIn } };
        shrink.Completed += (_, _) => { if (_closing) FinishCollapse(); };
        _expandedContent.BeginAnimation(OpacityProperty, new DoubleAnimation(0, TimeSpan.FromMilliseconds(100)));
        _expandedFrame.BeginAnimation(HeightProperty, shrink);
        ExpandedChanged?.Invoke(this, EventArgs.Empty);
    }

    private void FinishCollapse()
    {
        _closing = false;
        _expandedFrame.BeginAnimation(HeightProperty, null);
        _expandedContent.BeginAnimation(OpacityProperty, null);
        _expandedFrame.Height = double.NaN;
        _expandedContent.Opacity = 1;
        _expandedCustomView.Content = null;
        _expandedFrame.Visibility = Visibility.Collapsed;
        _expandedTargetHeight = 0;
        UpdateShellWidth();
        UpdateLayout();
        ExpandedChanged?.Invoke(this, EventArgs.Empty);
    }
}
