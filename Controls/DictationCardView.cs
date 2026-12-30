using System;
using System.Collections.Generic;
using System.Windows;
using System.Windows.Automation;
using System.Windows.Automation.Peers;
using System.Windows.Controls;
using System.Windows.Markup;
using System.Windows.Media;
using System.Windows.Media.Animation;
using AgyPet.Config;
using AgyPet.Modules.Dictation;

namespace AgyPet.Controls;

// What the card says when the face alone can't. The icons are SystemShapes; the button is optional and Help says what it does.
public sealed record DictationMessage(string Text, int Icon, int? ButtonIcon = null, string Help = "");

// The dictation card: one drawn face, which gives way to a message with a button, or gets Cancel and Finish beside it while
// you talk hands-free. It asks for the current face on every frame, but only while it can be seen and something moves.
public sealed class DictationCardView : Grid
{
    // The face lands first, then it makes room for the words.
    public static readonly TimeSpan MessageDelay = TimeSpan.FromMilliseconds(550);
    public const double HandsFreeWidth = 148;
    private const double WordsAfter = 90, BadgeAfter = 260, SidesAfter = 120; // milliseconds
    private const double PaddingLeft = 13, PaddingRight = 15, Gap = 8, IconSize = 20, BadgeSize = 30, BadgeInset = 5, SideWidth = 32, TextSize = 14, LineHeight = 18;

    private sealed class Drawing(DictationCardView card) : FrameworkElement
    {
        protected override void OnRender(DrawingContext c)
        {
            c.PushTransform(new TranslateTransform(ActualWidth / 2, ActualHeight / 2));
            DictationFaces.Draw(c, card._look, card._face, !PodMotion.Decorative);
            c.Pop();
        }
    }

    private static ControlTemplate Shape(string back, string trigger) => (ControlTemplate)XamlReader.Parse(
        "<ControlTemplate xmlns='http://schemas.microsoft.com/winfx/2006/xaml/presentation' xmlns:x='http://schemas.microsoft.com/winfx/2006/xaml' TargetType='Button'>" +
        "<Grid x:Name='All' Background='Transparent' RenderTransformOrigin='.5,.5'>" + back + "<ContentPresenter HorizontalAlignment='Center' VerticalAlignment='Center'/></Grid>" +
        "<ControlTemplate.Triggers>" + trigger + "<Trigger Property='IsPressed' Value='True'><Setter TargetName='All' Property='RenderTransform'><Setter.Value><ScaleTransform ScaleX='.92' ScaleY='.92'/></Setter.Value></Setter></Trigger>" +
        "</ControlTemplate.Triggers></ControlTemplate>");
    private static readonly ControlTemplate Badge = Shape("<Ellipse Fill='Black'/>", "");
    // Only an icon, so the mouth stays the loudest thing in the pill. The whole height can be clicked.
    private static readonly ControlTemplate Side = Shape("<Ellipse x:Name='Back' Fill='#29000000' Width='26' Height='26' Opacity='0'/>",
        "<Trigger Property='IsMouseOver' Value='True'><Setter TargetName='Back' Property='Opacity' Value='1'/></Trigger>");
    private static readonly Dictionary<string, double> TextWidths = new();

    private readonly Func<DictationFace> _read;
    private readonly Drawing _drawing;
    private readonly StackPanel _words = new() { Orientation = Orientation.Horizontal, HorizontalAlignment = HorizontalAlignment.Center,
        Margin = new Thickness(-200, 0, -200, 0), Visibility = Visibility.Collapsed }; // wider than the card while it grows
    private DictationFace _face;
    private DictationLook _look;
    private DictationMessage? _message;
    private bool _moving, _handsFree;

    public Button Button { get; } = new() { Template = Badge, Width = BadgeSize, Height = BadgeSize, Focusable = false, Margin = new Thickness(Gap, 0, 0, 0),
        VerticalAlignment = VerticalAlignment.Center, Visibility = Visibility.Collapsed };
    public Button Cancel { get; } = SideButton("Cancel", SystemShapes.Close, HorizontalAlignment.Left);
    public Button Finish { get; } = SideButton("Finish", SystemShapes.Check, HorizontalAlignment.Right);
    public bool IsMoving => _moving;
    public DictationFace Face => _face;
    public DictationMessage? Message => _message;

    public DictationCardView(Func<DictationFace> read, Action pressed, Action? cancel = null, Action? finish = null)
    {
        _read = read;
        _drawing = new Drawing(this) { RenderTransformOrigin = new Point(.5, .5), RenderTransform = new ScaleTransform() };
        _words.RenderTransform = new TranslateTransform();
        Button.RenderTransformOrigin = new Point(.5, .5);
        Button.RenderTransform = new ScaleTransform();
        foreach (UIElement child in new UIElement[] { _drawing, _words, Cancel, Finish }) Children.Add(child);
        Button.Click += (_, _) => pressed();
        // It outlives its icons, which come and go with the messages.
        Button.MouseEnter += (_, _) => (Button.Content as MovingIcon)?.Point(true);
        Button.MouseLeave += (_, _) => (Button.Content as MovingIcon)?.Point(false);
        Cancel.Click += (_, _) => cancel?.Invoke();
        Finish.Click += (_, _) => finish?.Invoke();
        AutomationProperties.SetLiveSetting(Button, AutomationLiveSetting.Assertive);
        IsVisibleChanged += (_, _) => { if (IsVisible) Refresh(); else SetMoving(false); };
    }

    private static Button SideButton(string name, int icon, HorizontalAlignment side)
    {
        var button = new Button { Template = Side, Width = SideWidth, Focusable = false, HorizontalAlignment = side, ToolTip = name, Visibility = Visibility.Collapsed };
        button.Content = new MovingIcon(icon, IconSize).Follow(button);
        AutomationProperties.SetName(button, name);
        return button;
    }

    // How wide the card has to be to say it.
    public static double WidthOf(DictationMessage message)
    {
        if (!TextWidths.TryGetValue(message.Text, out double text))
            TextWidths[message.Text] = text = Math.Ceiling(AlloText.Line(message.Text, 600, TextSize, Brushes.Black, 1).WidthIncludingTrailingWhitespace);
        return PaddingLeft + IconSize + Gap + text + (message.ButtonIcon == null ? PaddingRight : Gap + BadgeSize + BadgeInset);
    }

    // message: null shows the face.
    public void Apply(DictationLook look, DictationMessage? message, bool handsFree)
    {
        _look = look;
        // Leaving: whatever is there stays on while the card closes.
        if (_read().Phase != DictationPhase.Idle)
        {
            Say(message);
            ShowSides(handsFree && message == null);
        }
        Refresh();
    }

    private bool Animates => PodMotion.Decorative && IsVisible && Opacity > 0;

    private void Say(DictationMessage? message)
    {
        if (message == _message) return;
        bool replaces = message != null && _message != null;
        _message = message;
        if (message != null)
        {
            _words.Children.Clear();
            _words.Width = WidthOf(message);
            // The icon goes first, as if it were the line's first letter.
            double after = replaces ? 0 : WordsAfter;
            var icon = new MovingIcon(message.Icon, IconSize) { Margin = new Thickness(PaddingLeft, 0, 0, 0) };
            var text = new MovingText(TextSize, LineHeight, spare: Gap) { Margin = new Thickness(Gap, 0, 0, 1) };
            text.Set(message.Text, move: Animates, after: after + 50);
            if (Animates) icon.Arrive(after);
            _words.Children.Add(icon);
            _words.Children.Add(text);
            if (message.ButtonIcon is { } does)
            {
                var badge = new MovingIcon(does, 19, new SolidColorBrush(PodPalette.Pink));
                if (Animates) badge.Arrive(BadgeAfter + 40);
                Button.Content = badge;
                _words.Children.Add(Button);
            }
            Announce(message);
        }
        Button.Visibility = message?.ButtonIcon != null ? Visibility.Visible : Visibility.Collapsed;
        _words.IsHitTestVisible = message != null;
        _words.Visibility = Visibility.Visible;

        var (shrink, slide, pop) = ((ScaleTransform)_drawing.RenderTransform, (TranslateTransform)_words.RenderTransform, (ScaleTransform)Button.RenderTransform);
        double said = message != null ? 1 : 0;
        if (!replaces)
        {
            Move(_drawing, OpacityProperty, 1 - said, 0, 160);
            Move(shrink, ScaleTransform.ScaleXProperty, 1 - .7 * said, 0, 180);
            Move(shrink, ScaleTransform.ScaleYProperty, 1 - .7 * said, 0, 180);
        }
        if (message == null) { Move(_words, OpacityProperty, 0, 0, 120); return; }
        Move(_words, OpacityProperty, 1, replaces ? 0 : WordsAfter, 200, from: replaces ? .35 : 0);
        Move(slide, TranslateTransform.YProperty, 0, WordsAfter, 260, from: replaces ? 0 : 9);
        Move(pop, ScaleTransform.ScaleXProperty, 1, BadgeAfter, 260, from: 0, spring: true);
        Move(pop, ScaleTransform.ScaleYProperty, 1, BadgeAfter, 260, from: 0, spring: true);
    }

    private void ShowSides(bool on)
    {
        if (_handsFree == on) return;
        _handsFree = on;
        foreach (var button in new[] { Cancel, Finish })
        {
            button.Visibility = on ? Visibility.Visible : Visibility.Collapsed;
            if (!on) continue;
            Move(button, OpacityProperty, 1, SidesAfter, 200, from: 0);
            if (Animates) ((MovingIcon)button.Content).Arrive(SidesAfter);
        }
    }

    private void Move(IAnimatable target, DependencyProperty property, double to, double after, double ms, double? from = null, bool spring = false)
    {
        // An animation that is over still decides the value, so without one it has to be taken off.
        if (!Animates) { target.BeginAnimation(property, null); ((DependencyObject)target).SetValue(property, to); return; }
        double start = from ?? (double)((DependencyObject)target).GetValue(property);
        IEasingFunction ease = spring ? new BackEase { EasingMode = EasingMode.EaseOut, Amplitude = .5 } : new CubicEase { EasingMode = EasingMode.EaseOut };
        target.BeginAnimation(property, new DoubleAnimationUsingKeyFrames { KeyFrames =
        {
            new DiscreteDoubleKeyFrame(start, KeyTime.FromTimeSpan(TimeSpan.Zero)),
            new DiscreteDoubleKeyFrame(start, KeyTime.FromTimeSpan(TimeSpan.FromMilliseconds(after))),
            new EasingDoubleKeyFrame(to, KeyTime.FromTimeSpan(TimeSpan.FromMilliseconds(after + ms)), ease)
        } });
    }

    private void Announce(DictationMessage message)
    {
        Button.ToolTip = message.Help;
        AutomationProperties.SetName(Button, $"{message.Text}. {message.Help}");
        if (AutomationPeer.ListenerExists(AutomationEvents.LiveRegionChanged))
            UIElementAutomationPeer.CreatePeerForElement(Button)?.RaiseAutomationEvent(AutomationEvents.LiveRegionChanged);
    }

    private void Refresh()
    {
        var face = _read();
        if (face.Phase != DictationPhase.Idle) _face = face;
        _drawing.InvalidateVisual();
        SetMoving(IsVisible && face.Phase != DictationPhase.Idle && !DictationFaces.IsSettled(face, !PodMotion.Decorative));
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
