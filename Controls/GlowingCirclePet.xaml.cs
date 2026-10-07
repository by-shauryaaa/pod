using System;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Media;
using System.Windows.Media.Animation;
using System.Windows.Media.Effects;
using AgyPet.Models;

namespace AgyPet.Controls;

public partial class GlowingCirclePet : UserControl
{
    private PetState _state = PetState.Idle;
    private Storyboard? _pulseStoryboard;
    private Storyboard? _orbitStoryboard;

    public GlowingCirclePet()
    {
        InitializeComponent();
        Loaded += (s, e) => ApplyState(PetState.Idle, force: true);
    }

    public void SetState(PetState newState)
    {
        if (_state == newState) return;
        _state = newState;
        ApplyState(newState);
    }

    private void ApplyState(PetState state, bool force = false)
    {
        Color primary;
        Color edge;
        Color shadowColor;
        double pulseDurationSec;
        double pulseMinScale;
        double pulseMaxScale;
        bool showOrbit = false;

        switch (state)
        {
            case PetState.Working:
                primary = Color.FromRgb(0x40, 0xC4, 0xFF);    // Electric cyan
                edge = Color.FromRgb(0x00, 0x7A, 0xFF);       // Vivid blue
                shadowColor = Color.FromRgb(0x00, 0xE5, 0xFF);
                pulseDurationSec = 0.9;
                pulseMinScale = 0.96;
                pulseMaxScale = 1.06;
                showOrbit = true;
                break;

            case PetState.NeedsApproval:
                primary = Color.FromRgb(0xFF, 0xB3, 0x40);    // Warm amber
                edge = Color.FromRgb(0xFF, 0x7A, 0x00);       // Deep orange
                shadowColor = Color.FromRgb(0xFF, 0x9F, 0x0A);
                pulseDurationSec = 0.65;
                pulseMinScale = 0.92;
                pulseMaxScale = 1.12;
                showOrbit = false;
                break;

            case PetState.Done:
                primary = Color.FromRgb(0x30, 0xD1, 0x58);    // Emerald green
                edge = Color.FromRgb(0x24, 0x8A, 0x3D);       // Forest green
                shadowColor = Color.FromRgb(0x34, 0xC7, 0x59);
                pulseDurationSec = 1.6;
                pulseMinScale = 0.97;
                pulseMaxScale = 1.05;
                showOrbit = false;
                break;

            case PetState.Error:
                primary = Color.FromRgb(0xFF, 0x45, 0x3A);    // Crimson red
                edge = Color.FromRgb(0xB0, 0x00, 0x20);       // Dark red
                shadowColor = Color.FromRgb(0xFF, 0x3B, 0x30);
                pulseDurationSec = 0.5;
                pulseMinScale = 0.93;
                pulseMaxScale = 1.08;
                showOrbit = false;
                break;

            case PetState.Idle:
            default:
                primary = Color.FromRgb(0x70, 0xD6, 0xFF);    // Soft sky blue
                edge = Color.FromRgb(0x5E, 0x5C, 0xEA);       // Lavender blue
                shadowColor = Color.FromRgb(0x64, 0xD2, 0xFF);
                pulseDurationSec = 2.4;
                pulseMinScale = 0.96;
                pulseMaxScale = 1.04;
                showOrbit = false;
                break;
        }

        // Color transitions
        AnimateColor(PulseRingBrush, SolidColorBrush.ColorProperty, shadowColor, 0.4);
        AnimateColor(AuraInnerColor, GradientStop.ColorProperty, Color.FromArgb(0x99, primary.R, primary.G, primary.B), 0.4);
        AnimateColor(AuraOuterColor, GradientStop.ColorProperty, Color.FromArgb(0x00, edge.R, edge.G, edge.B), 0.4);
        AnimateColor(CoreMidColor, GradientStop.ColorProperty, primary, 0.4);
        AnimateColor(CoreEdgeColor, GradientStop.ColorProperty, edge, 0.4);
        AnimateColor(CoreShadow, DropShadowEffect.ColorProperty, shadowColor, 0.4);

        // Orbital spinner
        OrbitalContainer.Visibility = showOrbit ? Visibility.Visible : Visibility.Collapsed;
        if (showOrbit)
        {
            StartOrbitAnimation();
        }
        else
        {
            StopOrbitAnimation();
        }

        // Pulse animation
        StartPulseAnimation(pulseMinScale, pulseMaxScale, pulseDurationSec);
    }

    private void StartPulseAnimation(double minScale, double maxScale, double durationSec)
    {
        _pulseStoryboard?.Stop();
        _pulseStoryboard = new Storyboard
        {
            RepeatBehavior = RepeatBehavior.Forever,
            AutoReverse = true
        };

        var coreAnimX = new DoubleAnimation(minScale, maxScale, TimeSpan.FromSeconds(durationSec))
        {
            EasingFunction = new SineEase { EasingMode = EasingMode.EaseInOut }
        };
        var coreAnimY = new DoubleAnimation(minScale, maxScale, TimeSpan.FromSeconds(durationSec))
        {
            EasingFunction = new SineEase { EasingMode = EasingMode.EaseInOut }
        };

        Storyboard.SetTarget(coreAnimX, CoreScale);
        Storyboard.SetTargetProperty(coreAnimX, new PropertyPath(ScaleTransform.ScaleXProperty));
        Storyboard.SetTarget(coreAnimY, CoreScale);
        Storyboard.SetTargetProperty(coreAnimY, new PropertyPath(ScaleTransform.ScaleYProperty));

        var ringAnimX = new DoubleAnimation(0.9, 1.25, TimeSpan.FromSeconds(durationSec))
        {
            EasingFunction = new QuadraticEase { EasingMode = EasingMode.EaseOut }
        };
        var ringAnimY = new DoubleAnimation(0.9, 1.25, TimeSpan.FromSeconds(durationSec))
        {
            EasingFunction = new QuadraticEase { EasingMode = EasingMode.EaseOut }
        };
        var ringFade = new DoubleAnimation(0.6, 0.15, TimeSpan.FromSeconds(durationSec))
        {
            EasingFunction = new SineEase { EasingMode = EasingMode.EaseInOut }
        };

        Storyboard.SetTarget(ringAnimX, PulseScale);
        Storyboard.SetTargetProperty(ringAnimX, new PropertyPath(ScaleTransform.ScaleXProperty));
        Storyboard.SetTarget(ringAnimY, PulseScale);
        Storyboard.SetTargetProperty(ringAnimY, new PropertyPath(ScaleTransform.ScaleYProperty));
        Storyboard.SetTarget(ringFade, OuterPulseRing);
        Storyboard.SetTargetProperty(ringFade, new PropertyPath(OpacityProperty));

        _pulseStoryboard.Children.Add(coreAnimX);
        _pulseStoryboard.Children.Add(coreAnimY);
        _pulseStoryboard.Children.Add(ringAnimX);
        _pulseStoryboard.Children.Add(ringAnimY);
        _pulseStoryboard.Children.Add(ringFade);

        _pulseStoryboard.Begin();
    }

    private void StartOrbitAnimation()
    {
        if (_orbitStoryboard != null) return;

        _orbitStoryboard = new Storyboard
        {
            RepeatBehavior = RepeatBehavior.Forever
        };
        var rotateAnim = new DoubleAnimation(0, 360, TimeSpan.FromSeconds(1.2));
        Storyboard.SetTarget(rotateAnim, OrbitalRotation);
        Storyboard.SetTargetProperty(rotateAnim, new PropertyPath(RotateTransform.AngleProperty));

        _orbitStoryboard.Children.Add(rotateAnim);
        _orbitStoryboard.Begin();
    }

    private void StopOrbitAnimation()
    {
        _orbitStoryboard?.Stop();
        _orbitStoryboard = null;
    }

    private static void AnimateColor(Animatable target, DependencyProperty prop, Color toColor, double durationSec)
    {
        var anim = new ColorAnimation(toColor, TimeSpan.FromSeconds(durationSec))
        {
            EasingFunction = new CubicEase { EasingMode = EasingMode.EaseOut }
        };
        target.BeginAnimation(prop, anim);
    }
}
