using System;
using System.Windows;
using System.Windows.Automation;
using System.Windows.Automation.Peers;
using System.Windows.Controls;
using System.Windows.Markup;
using System.Windows.Media;
using AgyPet.Config;
using AgyPet.Modules.Dictation;

namespace AgyPet.Controls;

// The dictation card: one drawn face, and the round button in the states that have one. It asks for the current face on every
// frame, but only while it can be seen and something moves.
public sealed class DictationCardView : Grid
{
    private sealed class Drawing(DictationCardView card) : FrameworkElement
    {
        protected override void OnRender(DrawingContext c)
        {
            c.PushTransform(new TranslateTransform(ActualWidth / 2, ActualHeight / 2));
            DictationFaces.Draw(c, card._look, card._face with { Press = card.Button.IsPressed ? 1 : 0 }, !PodMotion.Decorative);
            c.Pop();
        }
    }

    // Invisible: the face draws it. A real button gets the click, the tooltip and screen readers.
    private static readonly ControlTemplate ButtonShape = (ControlTemplate)XamlReader.Parse(
        "<ControlTemplate xmlns='http://schemas.microsoft.com/winfx/2006/xaml/presentation' TargetType='Button'><Ellipse Fill='Transparent'/></ControlTemplate>");

    private readonly Func<DictationFace> _read;
    private readonly Drawing _drawing;
    private DictationFace _face;
    private DictationLook _look;
    private bool _moving;

    public Button Button { get; } = new()
    {
        Template = ButtonShape, Width = DictationFaces.ButtonSize, Height = DictationFaces.ButtonSize, Focusable = false,
        HorizontalAlignment = HorizontalAlignment.Center, VerticalAlignment = VerticalAlignment.Center,
        Margin = new Thickness(DictationFaces.ButtonX * 2, 0, 0, 0), Visibility = Visibility.Collapsed
    };
    public bool IsMoving => _moving;
    public DictationFace Face => _face;

    public DictationCardView(Func<DictationFace> read, Action pressed)
    {
        _read = read;
        _drawing = new Drawing(this);
        Children.Add(_drawing);
        Children.Add(Button);
        Button.Click += (_, _) => pressed();
        System.ComponentModel.DependencyPropertyDescriptor.FromProperty(System.Windows.Controls.Primitives.ButtonBase.IsPressedProperty, typeof(Button))
            .AddValueChanged(Button, (_, _) => _drawing.InvalidateVisual());
        AutomationProperties.SetLiveSetting(Button, AutomationLiveSetting.Assertive);
        IsVisibleChanged += (_, _) => { if (IsVisible) Refresh(); else SetMoving(false); };
    }

    // help says what the button does. Null when there's no button.
    public void Apply(DictationLook look, string? help)
    {
        _look = look;
        if (help != null && help != Button.ToolTip as string)
        {
            Button.ToolTip = help;
            AutomationProperties.SetName(Button, help);
            if (AutomationPeer.ListenerExists(AutomationEvents.LiveRegionChanged))
                UIElementAutomationPeer.CreatePeerForElement(Button)?.RaiseAutomationEvent(AutomationEvents.LiveRegionChanged);
        }
        else if (help == null) Button.ToolTip = null;
        Refresh();
    }

    private void Refresh()
    {
        bool still = !PodMotion.Decorative;
        var face = _read();
        // Leaving: the last face stays on while the card closes.
        if (face.Phase != DictationPhase.Idle) _face = face;
        _drawing.InvalidateVisual();
        bool offered = face.Phase is DictationPhase.NoSound or DictationPhase.Problem or DictationPhase.NotPasted && (still || face.Since >= DictationFaces.ButtonDelay);
        Button.Visibility = offered ? Visibility.Visible : Visibility.Collapsed;
        SetMoving(IsVisible && face.Phase != DictationPhase.Idle && !DictationFaces.IsSettled(face, still));
    }

    private void SetMoving(bool moving)
    {
        if (_moving == moving) return;
        _moving = moving;
        if (moving) CompositionTarget.Rendering += OnFrame;
        else CompositionTarget.Rendering -= OnFrame;
    }

    // The pod keeps two copies of every card to fade between. The one that can't be seen waits.
    private void OnFrame(object? sender, EventArgs e) { if (Opacity > 0) Refresh(); }
}
