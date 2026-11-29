using System;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Media;
using System.Windows.Media.Animation;
using AgyPet.Config;
using AgyPet.Controls.EdgeLight;

namespace AgyPet.Views;

// A click-through window over the pod's display that shows the edge light (docs/edge-light-plan.md). It fades
// in and out, and fades a patch of the light around the pointer when the pointer comes near it.
public sealed class EdgeLightOverlayWindow : ClickThroughOverlayWindow
{
    private readonly Grid _root = new() { Opacity = 0 };
    private RadialGradientBrush? _mask;
    private double _dodge;
    private bool _showing;

    public EdgeLightLayer Layer { get; } = new();
    public bool IsShowingLight => _showing;
    // The opacity the light fades to while showing (Settings → Brightness).
    public double TargetOpacity { get; private set; } = 1;
    public double LightOpacity => _root.Opacity;
    // 0 = the light is whole, 1 = it has fully stepped aside for the pointer.
    public double Dodge => _dodge;

    public EdgeLightOverlayWindow()
    {
        Title = "agPod edge light";
        _root.Children.Add(Layer);
        Content = _root;
    }

    public void Apply(Rect area, EdgeLightSettings settings, bool animate)
    {
        Place(area);
        Layer.Band = settings.BandFor(area.Width, area.Height);
        Layer.LightColor = settings.Color;
        if (Math.Abs(TargetOpacity - settings.Opacity) < .001) return;
        TargetOpacity = settings.Opacity;
        if (_showing) FadeTo(TargetOpacity, animate ? .25 : 0, null);
    }

    public void ShowLight(bool animate)
    {
        if (!IsVisible) Show();
        if (_showing) return;
        _showing = true;
        FadeTo(TargetOpacity, animate ? .35 : 0, null);
    }

    public void HideLight(bool animate)
    {
        if (!_showing) return;
        _showing = false;
        FadeTo(0, animate ? .45 : 0, () =>
        {
            if (_showing) return;
            SetDodge(0, null);
            Hide();
        });
    }

    private void FadeTo(double to, double seconds, Action? done)
    {
        if (seconds <= 0)
        {
            _root.BeginAnimation(OpacityProperty, null);
            _root.Opacity = to;
            done?.Invoke();
            return;
        }
        var fade = new DoubleAnimation(to, TimeSpan.FromSeconds(seconds)) { EasingFunction = new CubicEase { EasingMode = EasingMode.EaseOut } };
        if (done != null) fade.Completed += (_, _) => done();
        _root.BeginAnimation(OpacityProperty, fade, HandoffBehavior.SnapshotAndReplace);
    }

    // Steps the pointer dodge towards where it should be. screenPoint is in screen pixels (GetCursorPos).
    // Returns true while it is still moving, so the caller can keep polling quickly.
    public bool UpdatePointer(Point screenPoint, bool dodge, double dt, bool animate)
    {
        if (!IsVisible) return false;
        Point p;
        try { p = PointFromScreen(screenPoint); }
        catch (InvalidOperationException) { return false; }
        double target = dodge && _showing && EdgeLightRules.PointerNear(p, ActualWidth, ActualHeight, Layer.Band) ? 1 : 0;
        double next = animate ? MoveTowards(_dodge, target, dt / .2) : target;
        SetDodge(next, p);
        return Math.Abs(next - target) > .001;
    }

    private static double MoveTowards(double value, double target, double step) =>
        value < target ? Math.Min(target, value + step) : Math.Max(target, value - step);

    private void SetDodge(double dodge, Point? pointer)
    {
        _dodge = dodge;
        if (dodge <= .001)
        {
            _dodge = 0;
            if (Layer.OpacityMask != null) Layer.OpacityMask = null;
            return;
        }
        if (_mask == null)
        {
            _mask = new RadialGradientBrush { MappingMode = BrushMappingMode.Absolute };
            _mask.GradientStops.Add(new GradientStop(Colors.Black, 0));
            _mask.GradientStops.Add(new GradientStop(Colors.Black, .35));
            _mask.GradientStops.Add(new GradientStop(Colors.Black, 1));
        }
        double radius = Math.Max(180, Layer.Band * 2.4);
        if (_mask.RadiusX != radius) { _mask.RadiusX = radius; _mask.RadiusY = radius; }
        if (pointer is { } p && (p - _mask.Center).LengthSquared > .25) { _mask.Center = p; _mask.GradientOrigin = p; }
        var hole = Color.FromArgb((byte)Math.Round((1 - .92 * dodge) * 255), 0, 0, 0);
        if (_mask.GradientStops[0].Color != hole) { _mask.GradientStops[0].Color = hole; _mask.GradientStops[1].Color = hole; }
        if (Layer.OpacityMask != _mask) Layer.OpacityMask = _mask;
    }
}
