using System;
using System.Collections.Generic;
using System.Linq;
using System.Windows;
using System.Windows.Automation;
using System.Windows.Controls;
using System.Windows.Documents;
using System.Windows.Input;
using System.Windows.Media;
using AgyPet.Modules;

namespace AgyPet.Controls;

// One mod in the drawer. A 40-wide circle that stretches into a pill and, when clicked, grows down at the same width,
// like a mini on the always-on display. It holds the mod's own card, or its home state when nothing is going on.
// The window ticks it; content keeps its final width throughout, so nothing reflows while the shape changes.
public sealed class DrawerCircle : Border
{
    public const double Size = PodVisualSpec.CardWidthCollapsedIdle;
    // One duration and one curve for every sideways change: when one circle hands over to another, what one gives up
    // the other takes in the same frame, so the row's ends don't move.
    public const double StretchMs = 220;
    private const double GrowMs = 220, ShrinkMs = 180;

    private readonly IPodModuleAccess _access;
    private readonly Grid _layers = new();
    private readonly Border _surface = new() { CornerRadius = PodVisualSpec.CardCorners, Opacity = 0 };
    // Centred in the circle whatever its proportions, and still there once it stretches.
    private readonly System.Windows.Shapes.Path _icon = new() { MaxWidth = 24, MaxHeight = 24, Stretch = System.Windows.Media.Stretch.Uniform, Fill = Brushes.Black,
        HorizontalAlignment = HorizontalAlignment.Center, VerticalAlignment = VerticalAlignment.Center };
    private readonly WaveLips? _lips; // in _icon's place
    private readonly Grid _iconBox;
    private readonly ScrollViewer _scroll = new() { HorizontalScrollBarVisibility = ScrollBarVisibility.Disabled, Focusable = false,
        HorizontalAlignment = HorizontalAlignment.Left, VerticalAlignment = VerticalAlignment.Top, Visibility = Visibility.Collapsed };
    private readonly Button _button;
    private readonly Run _title = new(), _detail = new() { FontWeight = FontWeights.Medium };
    private readonly MovingText? _moving; // in _title's place
    // When the running changes began, in the row's frame time; null until the first frame after they were asked for.
    private TimeSpan? _widthStart, _heightStart;
    private bool _widthMoving, _heightMoving;
    private MeshGradientSurface? _mesh;
    private FrameworkElement? _pill;   // what the stretched pill shows: the card's normal form, or the home title
    private FrameworkElement? _body;   // what growing down reveals: the card's expanded form, or the home body
    private string? _homeKey;
    private double _fullWidth = PodHome.Width, _fromWidth = Size, _fromHeight = Size, _fromOpacity;
    private bool _pressed;
    private const int DoubleClickGuardMs = 400;
    private long _openedAt = long.MinValue / 2;

    public IPodCardModule Module { get; }
    public bool IsStretched { get; private set; }
    public bool IsOpen { get; private set; }
    // Whether the content is the mod's own card rather than its home state.
    public bool ShowsCard { get; private set; }
    public double TargetWidth { get; private set; } = Size;
    public double TargetHeight { get; private set; } = Size;
    public double MaxOpenHeight { get; set; } = double.PositiveInfinity;
    public bool IsAnimating => _widthMoving || _heightMoving;
    public FrameworkElement? OpenView => IsOpen ? _body : null;

    public event Action<DrawerCircle>? OpenRequested;

    public DrawerCircle(IPodCardModule module)
    {
        Module = module;
        _access = (IPodModuleAccess)module;
        Width = Height = Size;
        CornerRadius = PodVisualSpec.CardCorners;
        ClipToBounds = true;

        if (_access.LauncherIcon == WaveLips.Still) _lips = new WaveLips(24);
        if (_access.MovingTitle) _moving = new MovingText(15.5, 20, spare: 8) { MaxWidth = PodHome.Width - 46, Margin = new Thickness(38, 0, 0, 1) };
        _iconBox = new Grid { Width = Size, Height = Size, HorizontalAlignment = HorizontalAlignment.Left, VerticalAlignment = VerticalAlignment.Top,
            IsHitTestVisible = false, Children = { (UIElement?)_lips ?? _icon } };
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

        // The second half of a double click mustn't press whatever the card just put under the pointer.
        PreviewMouseLeftButtonDown += (_, e) => e.Handled |= IsOpen && Environment.TickCount64 - _openedAt < DoubleClickGuardMs;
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
        if (on) _openedAt = Environment.TickCount64;
        if (on && _moving != null) _homeKey = null; // so its icons arrive every time
        _access.SetDrawerOpen(on);
        RefreshContent();
        AimHeight();
    }

    // Skips to the settled width, for a row that is only just appearing.
    public void SettleWidth()
    {
        Width = TargetWidth;
        _widthMoving = false;
        ApplyProgress();
    }

    // Lets go of the mod before the drawer drops this circle.
    public void Release()
    {
        if (IsOpen) { IsOpen = false; _access.SetDrawerOpen(false); }
        _scroll.Visibility = Visibility.Collapsed;
        _widthMoving = _heightMoving = false;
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
            : _access.LauncherBrush ?? new SolidColorBrush(_access.LauncherColor);
    }

    private void RefreshContent()
    {
        var card = _access.DrawerCard;
        var home = card == null ? _access.Home : null;
        if (_pill == null || ShowsCard != (card != null)) Build(card != null);
        if (card != null)
        {
            _fullWidth = PodVisualSpec.GetCardWidth(card, Module.NormalSize);
            ApplySurface(card);
            _access.ApplyDrawerCard(_pill!, expanded: false);
            if (IsOpen) _access.ApplyDrawerCard(_body!, expanded: true);
        }
        else if (home != null)
        {
            _fullWidth = PodHome.Width;
            string title = IsOpen ? home.OpenTitle : home.Title;
            if (_moving != null) _moving.Set(title, move: _moving.Text.Length > 0);
            else _title.Text = title;
            _detail.Text = IsOpen || string.IsNullOrEmpty(home.Detail) ? "" : "  " + home.Detail;
            if (IsOpen && _homeKey != home.Key)
            {
                var body = (StackPanel)_body!;
                var before = _homeKey == null ? null : Arriving(body).ToList();
                _homeKey = home.Key;
                body.Children.Clear();
                foreach (var part in home.Build()) body.Children.Add(part);
                MakeEntrance(before, Arriving(body));
            }
        }
        _pill!.Width = _scroll.Width = _fullWidth;
        if (ShowsCard) _body!.Width = _fullWidth;
        // The card's own controls take over once it is open; a home state keeps its title clickable.
        _button.IsHitTestVisible = !(IsOpen && ShowsCard);
        ApplyProgress();
    }

    private static IEnumerable<IArrives> Arriving(DependencyObject root)
    {
        foreach (var child in LogicalTreeHelper.GetChildren(root).OfType<DependencyObject>())
        {
            if (child is IArrives one) yield return one;
            foreach (var deeper in Arriving(child)) yield return deeper;
        }
    }

    // Only what changed moves. When the card has just opened (before is null) that's the icons: its words aren't news.
    private static void MakeEntrance(List<IArrives>? before, IEnumerable<IArrives> now)
    {
        foreach (var kind in now.GroupBy(one => one.GetType()))
        {
            if (before == null && kind.Key != typeof(MovingIcon)) continue;
            var old = before?.Where(one => one.GetType() == kind.Key).Select(one => one.What).ToList() ?? [];
            double after = before == null ? 120 : 0;
            foreach (var one in kind.Where((one, i) => i >= old.Count || !one.What.Equals(old[i]))) { one.Arrive(after); after += 60; }
        }
    }

    private void Build(bool card)
    {
        if (_pill != null) _layers.Children.Remove(_pill);
        (_moving?.Parent as Panel)?.Children.Remove(_moving);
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
            var text = PodHome.Text("", 15.5, FontWeights.SemiBold, _moving != null ? "Allo" : "Geist");
            text.Inlines.Clear();
            if (_moving == null) text.Inlines.Add(_title);
            text.Inlines.Add(_detail);
            text.Margin = new Thickness(_moving == null ? 38 : 0, 0, 8, 1);
            _pill = _moving == null ? new Grid { Height = Size, Children = { text } }
                : new StackPanel { Height = Size, Orientation = Orientation.Horizontal, Children = { _moving, text } };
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
        _widthMoving = true;
        _widthStart = null;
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
        _heightMoving = true;
        _heightStart = null;
    }

    // Draws one frame; returns true while still changing shape. The row passes every circle the same time, so what
    // one gives up another takes at once, however busy the PC is.
    public bool Tick(TimeSpan frame)
    {
        if (_widthMoving)
        {
            _widthStart ??= frame;
            double p = PodMotion.Morphs ? Math.Min(1, (frame - _widthStart.Value).TotalMilliseconds / StretchMs) : 1;
            Width = _fromWidth + (TargetWidth - _fromWidth) * EaseOut(p);
            if (p >= 1) { Width = TargetWidth; _widthMoving = false; }
        }
        if (_heightMoving)
        {
            _heightStart ??= frame;
            double ms = (frame - _heightStart.Value).TotalMilliseconds;
            bool growing = TargetHeight > _fromHeight;
            double p = PodMotion.Morphs ? Math.Min(1, ms / (growing ? GrowMs : ShrinkMs)) : 1;
            Height = _fromHeight + (TargetHeight - _fromHeight) * (growing ? EaseOut(p) : p * p * p);
            _scroll.Opacity = p >= 1 ? (IsOpen ? 1 : 0)
                : IsOpen ? Math.Max(_fromOpacity, Math.Clamp((ms - 60) / 160, 0, 1))
                : _fromOpacity * (1 - Math.Clamp(ms / 100, 0, 1));
            if (p >= 1)
            {
                Height = TargetHeight;
                _heightMoving = false;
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
        ((UIElement?)_lips ?? _icon).Opacity = !ShowsCard ? 1 : _access.KeepsIcon ? 1 - open : 1 - Math.Clamp(stretched / 0.5, 0, 1);
        _surface.Opacity = ShowsCard ? Math.Clamp(stretched / 0.6, 0, 1) : 0;
    }

    public static double EaseOut(double p) => 1 - Math.Pow(1 - p, 3);
}
