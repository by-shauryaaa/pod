using System;
using System.Diagnostics;
using System.Windows;
using System.Windows.Automation;
using System.Windows.Controls;
using System.Windows.Documents;
using System.Windows.Input;
using System.Windows.Media;
using AgyPet.Modules;

namespace AgyPet.Controls;

// One mod in the drawer. A 40-wide circle that stretches into a pill and then grows down at the same width,
// like a mini on the always-on display. It holds the mod's own card, or its home state when nothing is going on.
// The window ticks it; content keeps its final width throughout, so nothing reflows while the shape changes.
public sealed class DrawerCircle : Border
{
    public const double Size = PodVisualSpec.CardWidthCollapsedIdle;
    private const double StretchMs = 300, GrowMs = 220, ShrinkMs = 180;

    private readonly IPodModuleAccess _access;
    private readonly Grid _layers = new();
    private readonly Border _surface = new() { CornerRadius = PodVisualSpec.CardCorners, Opacity = 0 };
    // Centred in the circle whatever its proportions, and still there once it stretches.
    private readonly System.Windows.Shapes.Path _icon = new() { MaxWidth = 24, MaxHeight = 24, Stretch = System.Windows.Media.Stretch.Uniform, Fill = Brushes.Black,
        HorizontalAlignment = HorizontalAlignment.Center, VerticalAlignment = VerticalAlignment.Center };
    private readonly Grid _iconBox;
    private readonly ScrollViewer _scroll = new() { HorizontalScrollBarVisibility = ScrollBarVisibility.Disabled, Focusable = false,
        HorizontalAlignment = HorizontalAlignment.Left, VerticalAlignment = VerticalAlignment.Top, Visibility = Visibility.Collapsed };
    private readonly Button _button;
    private readonly Run _title = new(), _detail = new() { FontWeight = FontWeights.Medium };
    private readonly Stopwatch _widthClock = new(), _heightClock = new();
    private MeshGradientSurface? _mesh;
    private FrameworkElement? _pill;   // what the stretched pill shows: the card's normal form, or the home title
    private FrameworkElement? _body;   // what growing down reveals: the card's expanded form, or the home body
    private string? _homeKey;
    private double _fullWidth = PodHome.Width, _fromWidth = Size, _fromHeight = Size, _fromOpacity;
    private bool _pressed;

    public IPodCardModule Module { get; }
    public bool IsStretched { get; private set; }
    public bool IsOpen { get; private set; }
    // Whether the content is the mod's own card rather than its home state.
    public bool ShowsCard { get; private set; }
    public double TargetWidth { get; private set; } = Size;
    public double TargetHeight { get; private set; } = Size;
    public double MaxOpenHeight { get; set; } = double.PositiveInfinity;
    public bool IsAnimating => _widthClock.IsRunning || _heightClock.IsRunning;
    public FrameworkElement? OpenView => IsOpen ? _body : null;

    public event Action<DrawerCircle>? OpenRequested;

    public DrawerCircle(IPodCardModule module)
    {
        Module = module;
        _access = (IPodModuleAccess)module;
        Width = Height = Size;
        CornerRadius = PodVisualSpec.CardCorners;
        ClipToBounds = true;

        _iconBox = new Grid { Width = Size, Height = Size, HorizontalAlignment = HorizontalAlignment.Left, VerticalAlignment = VerticalAlignment.Top,
            IsHitTestVisible = false, Children = { _icon } };
        var hit = new FrameworkElementFactory(typeof(Border));
        hit.SetValue(BackgroundProperty, Brushes.Transparent);
        _button = new Button { Height = Size, VerticalAlignment = VerticalAlignment.Top, Cursor = Cursors.Hand, Focusable = false,
            Template = new ControlTemplate(typeof(Button)) { VisualTree = hit } };
        AutomationProperties.SetName(_button, $"Open {module.Name}");
        _button.Click += (_, _) => { if (IsOpen) _access.HomeClicked(); else OpenRequested?.Invoke(this); };

        _layers.Children.Add(_surface);
        _layers.Children.Add(_scroll);
        _layers.Children.Add(_iconBox);
        _layers.Children.Add(_button);
        Child = _layers;

        // A click on the card's own background does what it does on the automatic card; its buttons handle theirs.
        MouseLeftButtonDown += (_, _) => _pressed = IsOpen && ShowsCard;
        MouseLeftButtonUp += (_, _) => { if (_pressed && IsOpen && ShowsCard) Module.OnCardClicked(); _pressed = false; };
        RefreshCircle();
    }

    public void Stretch(bool on)
    {
        if (IsStretched == on) return;
        IsStretched = on;
        if (on) RefreshContent();
        else if (IsOpen) Open(false);
        AimWidth();
    }

    public void Open(bool on)
    {
        if (IsOpen == on) return;
        if (on) Stretch(true);
        IsOpen = on;
        _access.SetDrawerOpen(on);
        RefreshContent();
        AimHeight();
    }

    // Lets go of the mod before the drawer drops this circle.
    public void Release()
    {
        if (IsOpen) { IsOpen = false; _access.SetDrawerOpen(false); }
        _scroll.Visibility = Visibility.Collapsed;
        _widthClock.Reset();
        _heightClock.Reset();
    }

    public void Refresh()
    {
        RefreshCircle();
        if (!IsStretched) return;
        RefreshContent();
        AimWidth();
        AimHeight();
    }

    private void RefreshCircle()
    {
        _icon.Data = _access.LauncherIcon;
        Background = _access.LauncherMesh is { } mesh
            ? MeshGradientSurface.CreateStillBrush(mesh, new Size(Size, Size))
            : new SolidColorBrush(_access.LauncherColor);
    }

    private void RefreshContent()
    {
        var card = _access.DrawerCard;
        var home = card == null ? _access.Home : null;
        if (_pill == null || ShowsCard != (card != null)) Build(card != null);
        if (card != null)
        {
            _fullWidth = PodVisualSpec.GetNormalCardWidth(Module.NormalSize);
            ApplySurface(card);
            _access.ApplyDrawerCard(_pill!, expanded: false);
            if (IsOpen) _access.ApplyDrawerCard(_body!, expanded: true);
        }
        else if (home != null)
        {
            _fullWidth = PodHome.Width;
            _title.Text = IsOpen ? home.OpenTitle : home.Title;
            _detail.Text = IsOpen || string.IsNullOrEmpty(home.Detail) ? "" : "  " + home.Detail;
            if (IsOpen && _homeKey != home.Key)
            {
                _homeKey = home.Key;
                var body = (StackPanel)_body!;
                body.Children.Clear();
                foreach (var part in home.Build()) body.Children.Add(part);
            }
        }
        _pill!.Width = _scroll.Width = _fullWidth;
        if (ShowsCard) _body!.Width = _fullWidth;
        // The card's own controls take over once it is open; a home state keeps its title clickable.
        _button.IsHitTestVisible = !(IsOpen && ShowsCard);
        ApplyProgress();
    }

    private void Build(bool card)
    {
        if (_pill != null) _layers.Children.Remove(_pill);
        ShowsCard = card;
        _homeKey = null;
        if (card)
        {
            _pill = _access.CreateDrawerCard();
            _pill.Height = Size;
            _body = _access.CreateDrawerCard();
        }
        else
        {
            var text = PodHome.Text("", 15.5, FontWeights.SemiBold);
            text.Inlines.Clear();
            text.Inlines.Add(_title);
            text.Inlines.Add(_detail);
            text.Margin = new Thickness(38, 0, 8, 1);
            _pill = new Grid { Height = Size, Children = { text } };
            _body = new StackPanel();
            _surface.Background = null;
            _surface.Child = null;
        }
        _pill.IsHitTestVisible = false;
        _pill.HorizontalAlignment = HorizontalAlignment.Left;
        _pill.VerticalAlignment = VerticalAlignment.Top;
        // Home content starts below the title and is inset; a card brings its own padding.
        _scroll.Margin = new Thickness(0, card ? 0 : Size, 0, 0);
        _scroll.Content = card ? _body : new Border { Padding = new Thickness(PodHome.Padding, 2, PodHome.Padding, PodHome.Padding), Child = _body };
        _layers.Children.Insert(1, _pill);
    }

    private void ApplySurface(CardPresentation card)
    {
        _surface.Background = new SolidColorBrush(card.CardColor);
        if (card.Mesh == null) { _surface.Child = null; return; }
        bool fresh = _mesh == null || _surface.Child != _mesh;
        _mesh ??= new MeshGradientSurface();
        _surface.Child = _mesh;
        _mesh.MotionEnabled = card.MeshMotion;
        _mesh.SetPalette(card.Mesh, animate: !fresh);
    }

    private double MeasureOpenHeight()
    {
        var content = (FrameworkElement)_scroll.Content;
        content.UpdateLayout();
        content.Measure(new Size(_fullWidth, double.PositiveInfinity));
        double height = Math.Ceiling(content.DesiredSize.Height);
        return ShowsCard ? Math.Max(_access.DrawerCard?.MinExpandedHeight ?? 0, height) : Size + height;
    }

    private void AimWidth()
    {
        double target = IsStretched ? _fullWidth : Size;
        if (Math.Abs(target - TargetWidth) < 0.01) return;
        TargetWidth = target;
        _fromWidth = Width;
        _widthClock.Restart();
    }

    private void AimHeight()
    {
        double target = Size;
        if (IsOpen)
        {
            double natural = MeasureOpenHeight();
            target = Math.Min(natural, Math.Max(Size, MaxOpenHeight));
            _scroll.Height = target - _scroll.Margin.Top;
            _scroll.VerticalScrollBarVisibility = natural > target ? ScrollBarVisibility.Auto : ScrollBarVisibility.Disabled;
            _scroll.Visibility = Visibility.Visible;
        }
        if (Math.Abs(target - TargetHeight) < 0.5) return;
        TargetHeight = target;
        _fromHeight = Height;
        _fromOpacity = _scroll.Opacity;
        if (Height <= Size) _scroll.Opacity = _fromOpacity = 0;
        _heightClock.Restart();
    }

    // Advances one frame; returns true while still changing shape.
    public bool Tick()
    {
        if (_widthClock.IsRunning)
        {
            double p = PodMotion.Morphs ? Math.Min(1, _widthClock.Elapsed.TotalMilliseconds / StretchMs) : 1;
            // A stretch lands with a slight give; letting go doesn't, or the circle would pinch.
            double t = TargetWidth > _fromWidth ? 1 + 1.7 * Math.Pow(p - 1, 3) + 0.7 * Math.Pow(p - 1, 2) : EaseOut(p);
            Width = Math.Max(Size, _fromWidth + (TargetWidth - _fromWidth) * t);
            if (p >= 1) { Width = TargetWidth; _widthClock.Reset(); }
        }
        if (_heightClock.IsRunning)
        {
            double ms = _heightClock.Elapsed.TotalMilliseconds;
            bool growing = TargetHeight > _fromHeight;
            double p = PodMotion.Morphs ? Math.Min(1, ms / (growing ? GrowMs : ShrinkMs)) : 1;
            Height = _fromHeight + (TargetHeight - _fromHeight) * (growing ? EaseOut(p) : p * p * p);
            _scroll.Opacity = p >= 1 ? (IsOpen ? 1 : 0)
                : IsOpen ? Math.Max(_fromOpacity, Math.Clamp((ms - 60) / 160, 0, 1))
                : _fromOpacity * (1 - Math.Clamp(ms / 100, 0, 1));
            if (p >= 1)
            {
                Height = TargetHeight;
                _heightClock.Reset();
                if (!IsOpen) _scroll.Visibility = Visibility.Collapsed;
            }
        }
        ApplyProgress();
        return IsAnimating;
    }

    private void ApplyProgress()
    {
        double stretched = Math.Clamp((Width - Size) / Math.Max(1, _fullWidth - Size), 0, 1);
        double shown = Math.Clamp((stretched - 0.2) / 0.6, 0, 1);
        double open = _scroll.Visibility == Visibility.Visible ? _scroll.Opacity : 0;
        // A card's normal form gives way to its expanded one; a home title stays put.
        if (_pill != null) _pill.Opacity = ShowsCard ? shown * (1 - open) : shown;
        _icon.Opacity = ShowsCard ? 1 - Math.Clamp(stretched / 0.5, 0, 1) : 1;
        _surface.Opacity = ShowsCard ? Math.Clamp(stretched / 0.6, 0, 1) : 0;
    }

    private static double EaseOut(double p) => 1 - Math.Pow(1 - p, 3);
}
