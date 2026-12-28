using System.Windows;
using System.Windows.Automation;
using System.Windows.Automation.Peers;
using System.Windows.Controls;
using System.Windows.Media;
using AgyPet.Modules.SystemMod;

namespace AgyPet.Controls;

// What a System card shows now. Host: where the sign-in page is, or "" to leave it out.
internal readonly record struct PopLook(SystemPop Pop, string Title, string Detail, double Width, bool Full, bool Open, string Host = "", bool IsWlan = true);

// One System pop-up: a single drawing, plus buttons only while the sign-in card is open. The time comes from the module,
// so the host's two copies always show the same moment.
internal sealed class SystemCardView : Grid
{
    private sealed class Picture : FrameworkElement
    {
        public readonly DrawingVisual Visual = new();
        public Picture() => AddVisualChild(Visual);
        protected override int VisualChildrenCount => 1;
        protected override Visual GetVisualChild(int index) => Visual;
    }

    private sealed class Peer(SystemCardView card) : FrameworkElementAutomationPeer(card)
    {
        protected override AutomationControlType GetAutomationControlTypeCore() => AutomationControlType.StatusBar;
        protected override string GetClassNameCore() => nameof(SystemCardView);
        protected override bool IsControlElementCore() => true;
    }

    // Past the end of every animation.
    public const double Over = 1e6;
    private const double OpenAfter = 60, OpenFor = 200;

    private readonly Func<SystemPop?> _current;
    private readonly Func<double> _elapsed;
    private readonly Picture _picture = new() { IsHitTestVisible = false };
    private readonly PopFace _face = new();
    private PopLook? _look;
    private SystemSignInView? _signIn;
    private double _openedAt = -Over; // on the pop-up's clock
    private bool _moving;

    public event Action? PointerMoved;
    public event Action<SignInChoice>? Chosen;

    public bool IsMoving => _moving;
    public PopLook? Look => _look;
    public SystemSignInView? SignIn => _signIn;

    // current: the pop-up that's up. elapsed: how long its animation has been going, in ms.
    public SystemCardView(Func<SystemPop?> current, Func<double> elapsed)
    {
        (_current, _elapsed) = (current, elapsed);
        Background = Brushes.Transparent; // so it notices the pointer
        Children.Add(_picture);
        AutomationProperties.SetLiveSetting(this, AutomationLiveSetting.Polite);
        IsVisibleChanged += (_, _) => { if (IsVisible) Refresh(); else LetGo(); };
    }

    // null: it's on its way out, so what's there stays until the card has closed.
    public void Apply(PopLook? look)
    {
        if (look is { } next)
        {
            bool opens = next.Full && !next.Open && _look is { Full: false } before && before.Pop.Kind == next.Pop.Kind;
            if (opens) _openedAt = _elapsed();
            else if (!next.Full || next.Open || _look?.Pop.Kind != next.Pop.Kind) _openedAt = -Over;
            _look = next;
            ShowButtons(next);
        }
        Refresh();
    }

    private void ShowButtons(PopLook look)
    {
        if (!look.Open)
        {
            if (_signIn != null) Children.Remove(_signIn);
            _signIn = null;
            return;
        }
        if (_signIn == null)
        {
            _signIn = new SystemSignInView();
            _signIn.Chosen += choice => Chosen?.Invoke(choice);
            Children.Add(_signIn);
        }
        _signIn.Apply(look.Host, look.IsWlan);
    }

    // Nothing is kept for a card that can't be seen.
    private void LetGo()
    {
        SetMoving(false);
        if (!IsCurrent) _look = null;
        _face.Drop();
        using (_picture.Visual.RenderOpen()) { }
        if (_signIn != null) Children.Remove(_signIn);
        _signIn = null;
    }

    private bool IsCurrent => _look is { } look && ReferenceEquals(_current(), look.Pop);

    private void Refresh()
    {
        // Back after pod itself was hidden, with the same pop-up still up.
        if (IsVisible && _look is { Open: true } open && _signIn == null) ShowButtons(open);
        Draw();
        SetMoving(IsVisible && PodMotion.Decorative && IsCurrent && _look is { } look
            && (_elapsed() < PopFace.Duration(look.Pop.Kind) || _elapsed() < _openedAt + OpenAfter + OpenFor));
    }

    private void Draw()
    {
        if (_look is not { } look || !IsVisible || ActualWidth <= 0) return;
        // A pop-up that was replaced or closed halfway stays as it was last drawn.
        if (!IsCurrent) return;
        bool plays = PodMotion.Decorative;
        double ms = plays ? _elapsed() : Over;
        double shown = plays && look.Full ? Math.Clamp((ms - _openedAt - OpenAfter) / OpenFor, 0, 1) : 1;
        using var draw = _picture.Visual.RenderOpen();
        _face.Draw(draw, new Size(ActualWidth, ActualHeight), look.Width, look.Pop, look.Title, look.Detail, look.Full, ms, shown, VisualTreeHelper.GetDpi(this).PixelsPerDip);
    }

    private void SetMoving(bool moving)
    {
        if (_moving == moving) return;
        _moving = moving;
        if (moving) CompositionTarget.Rendering += OnFrame;
        else CompositionTarget.Rendering -= OnFrame;
    }

    // The copy that can't be seen waits. The last frame draws the resting look.
    private void OnFrame(object? sender, EventArgs e) { if (Opacity > 0 || !IsCurrent) Refresh(); }

    protected override void OnRenderSizeChanged(SizeChangedInfo sizeInfo)
    {
        base.OnRenderSizeChanged(sizeInfo);
        Draw();
    }

    protected override void OnMouseMove(System.Windows.Input.MouseEventArgs e)
    {
        base.OnMouseMove(e);
        PointerMoved?.Invoke();
    }

    protected override AutomationPeer OnCreateAutomationPeer() => new Peer(this);

    // Reads the pop-up out, when a screen reader is listening.
    public void Announce(string text)
    {
        AutomationProperties.SetName(this, text);
        if (AutomationPeer.ListenerExists(AutomationEvents.LiveRegionChanged))
            UIElementAutomationPeer.CreatePeerForElement(this)?.RaiseAutomationEvent(AutomationEvents.LiveRegionChanged);
    }
}
