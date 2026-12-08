using System;
using System.Diagnostics;
using System.Windows;
using System.Windows.Media;
using System.Windows.Threading;
using AgyPet.Models;

namespace AgyPet.Controls;

public sealed class MeshGradientSurface : FrameworkElement
{
    public const int FrameRate = 15;
    public const int BatteryFrameRate = 10;
    public const double PaletteTransitionMs = 700.0;
    public const double SpeedTau = 0.25;
    public const double DtMax = 0.1;
    // Alpha of each blob's middle gradient stop (offset 0.45), relative to its centre.
    public const double MidStopAlpha = 0.70;

    private readonly DrawingGroup _drawing = new();
    private readonly DispatcherTimer _timer;
    private readonly Stopwatch _clock = new();
    private DateTime _powerCheckedAt = DateTime.MinValue;

    private readonly SolidColorBrush _baseBrush;
    private readonly RadialGradientBrush[] _slotBrushes = new RadialGradientBrush[5];
    private readonly Brush[] _allBrushes = new Brush[6];

    private MeshPalette _currentPalette = AntigravityMeshPalettes.Ready;
    private MeshPalette _targetPalette = AntigravityMeshPalettes.Ready;
    private Color _currentBase = AntigravityMeshPalettes.ReadyGrey;
    private Color _fromBase = AntigravityMeshPalettes.ReadyGrey;
    private readonly double[] _currentOpacities = new double[5];
    private readonly double[] _fromOpacities = new double[5];

    private bool _isBlending;
    private double _blendElapsedMs;
    private double _speed;
    private double _targetSpeed;
    private double _motionTime;
    private bool _userMotionEnabled = true;

    public bool IsAnimating => _timer.IsEnabled;
    public Color CurrentBase => _currentBase;
    public double CurrentOpacity(int slot) => (slot >= 0 && slot < 5) ? _currentOpacities[slot] : 0.0;
    public double Speed => _speed;
    public double MotionTime => _motionTime;
    public long TickCount { get; private set; }
    public double BlendElapsedMs => _blendElapsedMs;
    public bool IsBlending => _isBlending;
    public double TargetSpeed => _targetSpeed;

    public bool MotionEnabled
    {
        get => _userMotionEnabled && PodMotion.Decorative;
        set
        {
            if (_userMotionEnabled != value)
            {
                _userMotionEnabled = value;
                UpdateTargetSpeed();
                UpdateTimerState();
            }
        }
    }

    public MeshGradientSurface()
    {
        IsHitTestVisible = false;

        _baseBrush = new SolidColorBrush(_currentBase);
        _allBrushes[0] = _baseBrush;

        for (int i = 0; i < 5; i++)
        {
            var brush = new RadialGradientBrush
            {
                GradientOrigin = new Point(0.5, 0.5),
                Center = new Point(0.5, 0.5),
                RadiusX = 0.5,
                RadiusY = 0.5
            };
            Color rgb = AntigravityMeshPalettes.SlotColours[i];
            brush.GradientStops.Add(new GradientStop(Color.FromArgb(0, rgb.R, rgb.G, rgb.B), 0.0));
            brush.GradientStops.Add(new GradientStop(Color.FromArgb(0, rgb.R, rgb.G, rgb.B), 0.45));
            brush.GradientStops.Add(new GradientStop(Color.FromArgb(0, rgb.R, rgb.G, rgb.B), 1.0));
            _slotBrushes[i] = brush;
            _allBrushes[i + 1] = brush;
        }

        _timer = new DispatcherTimer(DispatcherPriority.Render)
        {
            Interval = TimeSpan.FromMilliseconds(1000.0 / FrameRate)
        };
        _timer.Tick += OnTick;

        Loaded += (_, _) => UpdateTimerState();
        Unloaded += (_, _) => { _timer.Stop(); _clock.Stop(); };
        IsVisibleChanged += (_, _) => UpdateTimerState();
    }

    public void SetPalette(MeshPalette palette, bool animate)
    {
        _targetPalette = palette;
        UpdateTargetSpeed();

        if (!animate)
        {
            _isBlending = false;
            _currentPalette = palette;
            _currentBase = palette.Base;
            for (int i = 0; i < 5; i++) _currentOpacities[i] = palette.Opacity(i);
            UpdateBrushes();
            RecordFrame();
        }
        else
        {
            _fromBase = _currentBase;
            for (int i = 0; i < 5; i++) _fromOpacities[i] = _currentOpacities[i];
            _blendElapsedMs = 0.0;
            _isBlending = true;
        }

        UpdateTimerState();
    }

    private void UpdateTargetSpeed()
    {
        bool effectiveMotion = _userMotionEnabled && PodMotion.Decorative;
        _targetSpeed = (_targetPalette.Moves && effectiveMotion) ? 1.0 : 0.0;
    }

    private void UpdateBrushes()
    {
        _baseBrush.Color = _currentBase;
        for (int i = 0; i < 5; i++)
        {
            Color rgb = AntigravityMeshPalettes.SlotColours[i];
            double op = _currentOpacities[i];
            byte a0 = (byte)Math.Clamp((int)Math.Round(op * 255.0), 0, 255);
            byte a1 = (byte)Math.Clamp((int)Math.Round(MidStopAlpha * op * 255.0), 0, 255);
            _slotBrushes[i].GradientStops[0].Color = Color.FromArgb(a0, rgb.R, rgb.G, rgb.B);
            _slotBrushes[i].GradientStops[1].Color = Color.FromArgb(a1, rgb.R, rgb.G, rgb.B);
        }
    }

    private void UpdateTimerState()
    {
        bool isIdle = !_isBlending && _speed == 0.0 && _targetSpeed == 0.0;
        bool shouldRun = IsLoaded && IsVisible && !isIdle;

        if (shouldRun && !_timer.IsEnabled)
        {
            UpdatePowerFrameRate();
            _clock.Restart();
            _timer.Start();
        }
        else if (!shouldRun && _timer.IsEnabled)
        {
            _timer.Stop();
            _clock.Stop();
        }
    }

    private void UpdatePowerFrameRate()
    {
        var now = DateTime.UtcNow;
        if ((now - _powerCheckedAt).TotalSeconds < 2) return;
        _powerCheckedAt = now;
        int targetFps = AgyPet.Native.BatteryStatus.ShouldThrottlePower(AgyPet.Native.BatteryStatus.Read())
            ? BatteryFrameRate
            : FrameRate;
        var interval = TimeSpan.FromMilliseconds(1000.0 / targetFps);
        if (_timer.Interval != interval) _timer.Interval = interval;
    }

    private void OnTick(object? sender, EventArgs e)
    {
        TickCount++;
        UpdatePowerFrameRate();
        double elapsed = _clock.Elapsed.TotalSeconds;
        _clock.Restart();
        double dt = ClampDt(elapsed);

        bool changed = false;

        if (_isBlending)
        {
            _blendElapsedMs += dt * 1000.0;
            double progress = Math.Clamp(_blendElapsedMs / PaletteTransitionMs, 0.0, 1.0);
            var (baseCol, opacities) = InterpolatePalette(
                _fromBase,
                _targetPalette.Base,
                _fromOpacities,
                [_targetPalette.S1, _targetPalette.S2, _targetPalette.S3, _targetPalette.S4, _targetPalette.S5],
                _blendElapsedMs,
                PaletteTransitionMs);

            _currentBase = baseCol;
            for (int i = 0; i < 5; i++) _currentOpacities[i] = opacities[i];
            UpdateBrushes();
            changed = true;

            if (progress >= 1.0)
            {
                _isBlending = false;
                _currentPalette = _targetPalette;
                _currentBase = _targetPalette.Base;
                for (int i = 0; i < 5; i++) _currentOpacities[i] = _targetPalette.Opacity(i);
                UpdateBrushes();
            }
        }

        double prevSpeed = _speed;
        _speed = UpdateSpeed(_speed, _targetSpeed, dt);
        if (_speed > 0.0)
        {
            _motionTime = UpdateMotionTime(_motionTime, _speed, dt);
            changed = true;
        }
        else if (prevSpeed > 0.0)
        {
            changed = true;
        }

        if (changed)
        {
            RecordFrame();
        }

        UpdateTimerState();
    }

    private void RecordFrame()
    {
        if (RenderSize.Width <= 0 || RenderSize.Height <= 0) return;
        using var ctx = _drawing.Open();
        Draw(ctx, RenderSize, _currentBase, _currentOpacities, _motionTime, _allBrushes);
    }

    protected override void OnRender(DrawingContext dc)
    {
        base.OnRender(dc);
        dc.DrawDrawing(_drawing);
    }

    protected override void OnRenderSizeChanged(SizeChangedInfo sizeInfo)
    {
        base.OnRenderSizeChanged(sizeInfo);
        double r = Math.Min(PodVisualSpec.CardCornerRadius, RenderSize.Height / 2.0);
        Clip = new RectangleGeometry(new Rect(RenderSize), r, r);
        RecordFrame();
    }

    // --- Pure static functions (no WPF dependency objects) ---

    public static double ClampDt(double dtSeconds) => Math.Clamp(dtSeconds, 0.0, DtMax);

    public static double EaseInOutCubic(double t)
    {
        t = Math.Clamp(t, 0.0, 1.0);
        return t < 0.5 ? 4.0 * t * t * t : 1.0 - Math.Pow(-2.0 * t + 2.0, 3) / 2.0;
    }

    public static double UpdateSpeed(double currentSpeed, double targetSpeed, double dtSeconds)
    {
        double dt = ClampDt(dtSeconds);
        double v = currentSpeed + (targetSpeed - currentSpeed) * (1.0 - Math.Exp(-dt / SpeedTau));
        if (targetSpeed == 0.0 && v < 0.001) v = 0.0;
        else if (targetSpeed == 1.0 && (1.0 - v) < 0.001) v = 1.0;
        return Math.Clamp(v, 0.0, 1.0);
    }

    public static double UpdateMotionTime(double motionTime, double speed, double dtSeconds)
    {
        double dt = ClampDt(dtSeconds);
        return motionTime + dt * speed;
    }

    public static Color InterpolateColor(Color from, Color to, double progress)
    {
        double ease = EaseInOutCubic(progress);
        return Color.FromArgb(
            (byte)Math.Clamp((int)Math.Round(from.A + (to.A - from.A) * ease), 0, 255),
            (byte)Math.Clamp((int)Math.Round(from.R + (to.R - from.R) * ease), 0, 255),
            (byte)Math.Clamp((int)Math.Round(from.G + (to.G - from.G) * ease), 0, 255),
            (byte)Math.Clamp((int)Math.Round(from.B + (to.B - from.B) * ease), 0, 255));
    }

    public static double InterpolateOpacity(double from, double to, double progress)
    {
        double ease = EaseInOutCubic(progress);
        return from + (to - from) * ease;
    }

    public static (Color Base, double[] Opacities) InterpolatePalette(
        Color fromBase,
        Color toBase,
        ReadOnlySpan<double> fromOpacities,
        ReadOnlySpan<double> toOpacities,
        double elapsedMs,
        double durationMs = PaletteTransitionMs)
    {
        double progress = Math.Clamp(elapsedMs / durationMs, 0.0, 1.0);
        var baseCol = InterpolateColor(fromBase, toBase, progress);
        var opacities = new double[5];
        for (int i = 0; i < 5; i++)
        {
            opacities[i] = InterpolateOpacity(fromOpacities[i], toOpacities[i], progress);
        }
        return (baseCol, opacities);
    }

    internal static Brush[] CreateBrushes(Color baseColour, ReadOnlySpan<double> opacities)
    {
        var brushes = new Brush[6];
        brushes[0] = new SolidColorBrush(baseColour);
        for (int i = 0; i < 5; i++)
        {
            double op = i < opacities.Length ? opacities[i] : 0.0;
            var brush = new RadialGradientBrush
            {
                GradientOrigin = new Point(0.5, 0.5),
                Center = new Point(0.5, 0.5),
                RadiusX = 0.5,
                RadiusY = 0.5
            };
            Color rgb = AntigravityMeshPalettes.SlotColours[i];
            byte a0 = (byte)Math.Clamp((int)Math.Round(op * 255.0), 0, 255);
            byte a1 = (byte)Math.Clamp((int)Math.Round(MidStopAlpha * op * 255.0), 0, 255);
            brush.GradientStops.Add(new GradientStop(Color.FromArgb(a0, rgb.R, rgb.G, rgb.B), 0.0));
            brush.GradientStops.Add(new GradientStop(Color.FromArgb(a1, rgb.R, rgb.G, rgb.B), 0.45));
            brush.GradientStops.Add(new GradientStop(Color.FromArgb(0, rgb.R, rgb.G, rgb.B), 1.0));
            brushes[i + 1] = brush;
        }
        return brushes;
    }

    internal static Brush CreateStillBrush(MeshPalette palette, Size size)
    {
        var group = new DrawingGroup();
        using (var dc = group.Open())
        {
            double[] opacities = [palette.S1, palette.S2, palette.S3, palette.S4, palette.S5];
            var brushes = CreateBrushes(palette.Base, opacities);
            Draw(dc, size, palette.Base, opacities, 0.0, brushes);
        }
        var brush = new DrawingBrush(group)
        {
            Stretch = Stretch.None,
            AlignmentX = AlignmentX.Left,
            AlignmentY = AlignmentY.Top,
            ViewboxUnits = BrushMappingMode.Absolute,
            ViewportUnits = BrushMappingMode.Absolute,
            Viewbox = new Rect(size),
            Viewport = new Rect(size)
        };
        brush.Freeze();
        return brush;
    }

    internal static void Draw(
        DrawingContext dc,
        Size size,
        Color baseColour,
        ReadOnlySpan<double> opacities,
        double motionTime,
        Brush[]? reusableBrushes = null)
    {
        if (size.Width <= 0 || size.Height <= 0) return;

        reusableBrushes ??= CreateBrushes(baseColour, opacities);

        dc.DrawRectangle(reusableBrushes[0], null, new Rect(size));

        double w = size.Width;
        double h = size.Height;
        var blobs = AntigravityMeshPalettes.Blobs;

        // Paint order: S5 -> S1 (slot 4 down to 0)
        for (int slot = 4; slot >= 0; slot--)
        {
            double opacity = slot < opacities.Length ? opacities[slot] : 0.0;
            if (opacity <= 0.0001) continue;

            var blob = blobs[slot];
            double cx = blob.CentreX * w + blob.AmplitudeX * w * Math.Sin(2.0 * Math.PI * motionTime / blob.PeriodX + blob.PhaseX);
            double cy = blob.CentreY * h + blob.AmplitudeY * h * Math.Sin(2.0 * Math.PI * motionTime / blob.PeriodY + blob.PhaseY);
            double rx = blob.RadiusX * w;
            double ry = blob.RadiusY * h;

            dc.DrawEllipse(reusableBrushes[slot + 1], null, new Point(cx, cy), rx, ry);
        }
    }
}
