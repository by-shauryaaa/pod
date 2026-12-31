using System;
using System.Diagnostics;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Input;
using System.Windows.Media;
using System.Windows.Media.Animation;
using System.Windows.Threading;
using AgyPet.Modules;

namespace AgyPet.Controls;

// One module card inside the shared pod shell: owns its card surface, the two cross-fading
// content layers, its own size/colour morph and its hover delays. The shell positions it.
public sealed class PodCardHost : Border
{
    public const double MorphDurationMs = 300.0;

    private readonly Grid _root = new();
    private readonly Grid _layers = new();
    private MeshGradientSurface? _mesh;
    private FrameworkElement _active;
    private FrameworkElement _incoming;
    private readonly Func<bool> _canHover;
    private readonly Func<bool> _canCollapseHover;
    private readonly DispatcherTimer _hoverExpandTimer = new() { Interval = TimeSpan.FromMilliseconds(PodVisualSpec.HoverExpandDelayMs) };
    private readonly DispatcherTimer _hoverCollapseTimer = new();
    private bool _isHovering;
    private bool _initialized;
    private bool _resizing; // only the width changes, so the content stays
    private bool _appearing; // from nothing: there is no old content to fade out

    private readonly Stopwatch _morphClock = new();
    private double _startW, _targetW, _startH, _targetH;
    private Color _startColor, _targetColor;

    public IPodCardModule Module { get; }
    public CardPresentation Applied { get; private set; } = CardPresentation.Hidden;
    public bool IsMorphing { get; private set; }
    public bool HasPendingChange { get; private set; }
    public double TargetWidth => _targetW;
    public double TargetHeight => _targetH;
    public FrameworkElement ActiveView => _active;
    public IEnumerable<FrameworkElement> Layers => new[] { _active, _incoming };
    public MeshGradientSurface? MeshSurface => _mesh;

    // Lets the shell hold back a change (for example while another card must stay still).
    public Func<PodCardHost, CardPresentation, bool>? Gate { get; set; }

    public event EventHandler? MorphStarted;
    public event EventHandler? AppliedChanged;

    public PodCardHost(IPodCardModule module, Func<bool> canHover, Func<bool>? canCollapseHover = null)
    {
        Module = module;
        _canHover = canHover;
        _canCollapseHover = canCollapseHover ?? canHover;

        HorizontalAlignment = HorizontalAlignment.Left;
        VerticalAlignment = VerticalAlignment.Top;
        CornerRadius = PodVisualSpec.CardCorners;
        ClipToBounds = true;
        Width = 0;
        Height = PodVisualSpec.CardHeightCollapsed;
        Background = new SolidColorBrush(Colors.Transparent);
        Visibility = Visibility.Collapsed;

        _active = module.CreateContentView();
        _incoming = module.CreateContentView();
        _active.Opacity = 1;
        _incoming.Opacity = 0;
        _incoming.IsHitTestVisible = false;
        _layers.Children.Add(_active);
        _layers.Children.Add(_incoming);
        _root.Children.Add(_layers);
        Child = _root;

        _hoverExpandTimer.Tick += (s, e) =>
        {
            _hoverExpandTimer.Stop();
            if (_canHover()) Module.SetHovered(true);
        };
        _hoverCollapseTimer.Tick += (s, e) =>
        {
            _hoverCollapseTimer.Stop();
            if (!_isHovering && _canCollapseHover()) Module.SetHovered(false);
        };

        module.PresentationChanged += (s, e) =>
        {
            if (Dispatcher.CheckAccess()) Refresh();
            else Dispatcher.Invoke(Refresh);
        };
    }

    private MeshGradientSurface EnsureMesh()
    {
        if (_mesh == null)
        {
            _mesh = new MeshGradientSurface();
            _root.Children.Insert(0, _mesh);
        }
        return _mesh;
    }

    public double NormalWidth => PodVisualSpec.GetNormalCardWidth(Module.NormalSize);

    // Settles the card on the module's current presentation without animating.
    public void Initialize()
    {
        var p = Module.Presentation;
        Module.ApplyContent(_active);
        _targetW = PodVisualSpec.GetCardWidth(p, Module.NormalSize);
        _targetH = MeasureHeight(p, _active, _targetW);
        _targetColor = p.Visibility == CardVisibility.Hidden ? Colors.Transparent : p.CardColor;
        Width = _targetW;
        Height = _targetH;
        Background = new SolidColorBrush(_targetColor);
        Visibility = p.Visibility == CardVisibility.Hidden ? Visibility.Collapsed : Visibility.Visible;

        if (p.Mesh != null)
        {
            var mesh = EnsureMesh();
            mesh.Visibility = Visibility.Visible;
            mesh.MotionEnabled = p.MeshMotion;
            mesh.SetPalette(p.Mesh, animate: false);
        }
        else if (_mesh != null)
        {
            _mesh.Visibility = Visibility.Collapsed;
        }

        Applied = p;
        _initialized = true;
    }

    // Re-reads the module presentation: morphs on a state change, refreshes in place otherwise.
    public void Refresh()
    {
        if (!_initialized) { Initialize(); return; }
        var p = Module.Presentation;
        bool stateChanged = p.Visibility != Applied.Visibility ||
                            p.ContentKey != Applied.ContentKey ||
                            (p.CardColor != Applied.CardColor && p.ColourFades) ||
                            p.Mesh != Applied.Mesh;

        if (stateChanged)
        {
            if (Gate != null && !Gate(this, p))
            {
                HasPendingChange = true;
                return;
            }
            HasPendingChange = false;
            StartMorph(p);
            return;
        }

        HasPendingChange = false;
        if (_mesh != null && p.MeshMotion != Applied.MeshMotion)
        {
            _mesh.MotionEnabled = p.MeshMotion;
        }
        if (p.CardColor != Applied.CardColor)
        {
            _startColor = _targetColor = p.CardColor;
            Background = new SolidColorBrush(p.CardColor);
        }
        Module.ApplyContent(_active);
        if (IsMorphing) Module.ApplyContent(_incoming);
        bool wasCritical = Applied.HoldsPointerCriticalUi;
        Applied = p;
        if (!IsMorphing || _resizing) Resize();
        if (wasCritical != p.HoldsPointerCriticalUi) AppliedChanged?.Invoke(this, EventArgs.Empty);

        if (p.Visibility == CardVisibility.Expanded)
        {
            var layer = IsMorphing ? _incoming : _active;
            double h = MeasureHeight(p, layer, _targetW);
            if (Math.Abs(h - _targetH) > 1.0)
            {
                if (!IsMorphing) StartMorph(p);
                else
                {
                    _targetH = h;
                    MorphStarted?.Invoke(this, EventArgs.Empty);
                }
            }
        }
    }

    private void Resize()
    {
        double width = PodVisualSpec.GetCardWidth(Applied, Module.NormalSize);
        if (Math.Abs(width - _targetW) < 0.01) return;
        (_startW, _startH, _startColor) = (Width, Height, _targetColor);
        _targetW = width;
        _resizing = IsMorphing = true;
        _morphClock.Restart();
        MorphStarted?.Invoke(this, EventArgs.Empty);
    }

    private void StartMorph(CardPresentation p)
    {
        _resizing = false;
        Module.ApplyContent(_incoming);
        _incoming.UpdateLayout();

        bool hiding = p.Visibility == CardVisibility.Hidden;
        _startW = Width;
        _startH = Height;
        _startColor = (Background as SolidColorBrush)?.Color ?? Colors.Transparent;
        bool appearing = _appearing = Visibility != Visibility.Visible;
        if (appearing)
        {
            // Appearing cards grow out of the shell from zero width in their own colour.
            _startW = 0;
            _startColor = p.CardColor;
            Visibility = Visibility.Visible;
        }

        if (p.Mesh != null)
        {
            var mesh = EnsureMesh();
            mesh.Visibility = Visibility.Visible;
            mesh.MotionEnabled = p.MeshMotion;
            if (appearing)
            {
                mesh.SetPalette(p.Mesh, animate: false);
            }
            else if (!hiding)
            {
                mesh.SetPalette(p.Mesh, animate: true);
            }
        }
        else if (_mesh != null && !hiding)
        {
            _mesh.Visibility = Visibility.Collapsed;
        }

        _targetW = PodVisualSpec.GetCardWidth(p, Module.NormalSize);
        _targetH = hiding ? _startH : MeasureHeight(p, _incoming, _targetW);
        _targetColor = hiding ? _startColor : p.CardColor;

        _active.IsHitTestVisible = false;
        _incoming.IsHitTestVisible = false;
        bool wasCritical = Applied.HoldsPointerCriticalUi;
        Applied = p;
        IsMorphing = true;
        _morphClock.Restart();
        MorphStarted?.Invoke(this, EventArgs.Empty);
        if (wasCritical != p.HoldsPointerCriticalUi) AppliedChanged?.Invoke(this, EventArgs.Empty);
    }

    private double MeasureHeight(CardPresentation p, FrameworkElement layer, double width)
    {
        if (p.Visibility != CardVisibility.Expanded) return PodVisualSpec.CardHeightCollapsed;
        layer.UpdateLayout();
        layer.Measure(new Size(width, double.PositiveInfinity));
        return Math.Max(p.MinExpandedHeight, Math.Ceiling(layer.DesiredSize.Height));
    }

    // Advances the morph by one frame; returns true while still animating.
    public bool Tick()
    {
        if (!IsMorphing) return false;
        double progress = PodMotion.Morphs ? Math.Clamp(_morphClock.Elapsed.TotalMilliseconds / MorphDurationMs, 0.0, 1.0) : 1.0;
        double ease = 1.0 - Math.Pow(1.0 - progress, 3); // Ease-out cubic.

        Width = _startW + (_targetW - _startW) * ease;
        Height = _startH + (_targetH - _startH) * ease;
        Background = new SolidColorBrush(Lerp(_startColor, _targetColor, ease));

        if (_resizing)
        {
            if (progress < 1.0) return true;
            _resizing = IsMorphing = false;
            _morphClock.Stop();
            return false;
        }

        // Outgoing layer fades out quickly (0–0.4); incoming fades in (0.25–1.0).
        _active.Opacity = _appearing ? 0.0 : 1.0 - Math.Clamp(progress / 0.4, 0.0, 1.0);
        _incoming.Opacity = Applied.Visibility == CardVisibility.Hidden ? 0.0 : Math.Clamp((progress - 0.25) / 0.75, 0.0, 1.0);

        if (progress < 1.0) return true;

        IsMorphing = false;
        _morphClock.Stop();
        Width = _targetW;
        Height = _targetH;
        Background = new SolidColorBrush(_targetColor);

        (_active, _incoming) = (_incoming, _active);
        _active.Opacity = 1.0;
        _incoming.Opacity = 0.0;
        _active.IsHitTestVisible = true;
        _incoming.IsHitTestVisible = false;
        if (Applied.Visibility == CardVisibility.Hidden) Visibility = Visibility.Collapsed;
        Resize(); // in case another width was asked for meanwhile
        return IsMorphing;
    }

    protected override void OnMouseEnter(MouseEventArgs e)
    {
        base.OnMouseEnter(e);
        _isHovering = true;
        _hoverCollapseTimer.Stop();
        if (_canHover()) _hoverExpandTimer.Start();
    }

    protected override void OnMouseLeave(MouseEventArgs e)
    {
        base.OnMouseLeave(e);
        _isHovering = false;
        _hoverExpandTimer.Stop();
        if (_canCollapseHover())
        {
            _hoverCollapseTimer.Interval = TimeSpan.FromMilliseconds(PodVisualSpec.PodLeaveDelayMs);
            _hoverCollapseTimer.Start();
        }
    }

    public bool IsHovering => _isHovering;

    // A small knock for the card around this, when something big happens on it. It stays inside the shell's edge.
    public static void Squash(DependencyObject inside, double after = 0)
    {
        if (!PodMotion.Decorative || Around(inside) is not { } card) return;
        var scale = new ScaleTransform();
        (card.RenderTransformOrigin, card.RenderTransform) = (new Point(.5, .5), scale);
        DoubleAnimationUsingKeyFrames To(double most) => new() { BeginTime = TimeSpan.FromMilliseconds(after), Duration = TimeSpan.FromMilliseconds(360), FillBehavior = FillBehavior.Stop, KeyFrames =
            { new EasingDoubleKeyFrame(most, KeyTime.FromPercent(.5), new BezierEase(Bezier.EaseOut)), new EasingDoubleKeyFrame(1, KeyTime.FromPercent(1), new BezierEase(Bezier.EaseOut)) } };
        scale.BeginAnimation(ScaleTransform.ScaleXProperty, To(1.05));
        scale.BeginAnimation(ScaleTransform.ScaleYProperty, To(.94));
    }

    private static PodCardHost? Around(DependencyObject inside)
    {
        DependencyObject? at = inside;
        while (at is not (null or PodCardHost)) at = VisualTreeHelper.GetParent(at);
        return at as PodCardHost;
    }

    // The flash of a camera over the whole card around this, whatever its content is fading to.
    public static void Flash(DependencyObject inside)
    {
        if (!PodMotion.Decorative || Around(inside) is not { } card) return;
        var light = new Border { Background = Brushes.White, IsHitTestVisible = false, CornerRadius = PodVisualSpec.CardCorners };
        card._root.Children.Add(light);
        var fade = new DoubleAnimationUsingKeyFrames { Duration = TimeSpan.FromMilliseconds(380), KeyFrames =
            { new DiscreteDoubleKeyFrame(1, KeyTime.FromPercent(0)), new DiscreteDoubleKeyFrame(1, KeyTime.FromPercent(.2)), new LinearDoubleKeyFrame(0, KeyTime.FromPercent(1)) } };
        fade.Completed += (_, _) => card._root.Children.Remove(light);
        light.BeginAnimation(OpacityProperty, fade);
    }

    private static Color Lerp(Color a, Color b, double t) => Color.FromArgb(
        (byte)(a.A + (b.A - a.A) * t),
        (byte)(a.R + (b.R - a.R) * t),
        (byte)(a.G + (b.G - a.G) * t),
        (byte)(a.B + (b.B - a.B) * t));
}
