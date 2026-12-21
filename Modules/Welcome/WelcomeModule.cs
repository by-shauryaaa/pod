using System;
using System.ComponentModel;
using System.Windows;
using System.Windows.Automation;
using System.Windows.Controls;
using System.Linq;
using System.Windows.Media;
using System.Windows.Media.Animation;
using System.Windows.Threading;
using AgyPet.Controls;

namespace AgyPet.Modules.Welcome;

// First launch only: the pod says "hi." and then "i'm agPod." before the setup window opens.
// It is never a mod: it isn't in Settings, the drawer or the AOD, and it's off except while greeting.
public sealed class WelcomeModule : IPodCardModule, IPodDrawerHidden
{
    public const string ModuleId = "welcome";
    public static readonly TimeSpan HiFor = TimeSpan.FromSeconds(1.6);
    public static readonly TimeSpan NameFor = TimeSpan.FromSeconds(2.6);
    // Every colour of the Antigravity gradient at once, drifting.
    public static readonly MeshPalette Mesh = new(AntigravityMeshPalettes.Blue, 1.00, 0.95, 0.90, 0.90, 0.00, true);

    private enum Step { Off, Hi, Name }
    private Step _step;
    private DispatcherTimer? _timer;

    public string Id => ModuleId;
    public string Name => "Welcome";
    public string Description => "The pod's hello on first launch";
    public bool HasSettings => false;
    public NormalPodSize NormalSize => NormalPodSize.Medium;

    public bool IsEnabled
    {
        get => _step != Step.Off;
        set { if (!value) Stop(); }
    }

    public bool IsGreeting => _step != Step.Off;
    public string? CurrentText => _step switch { Step.Hi => "hi.", Step.Name => "i'm agPod.", _ => null };

    // Raised once the greeting ends, on its own or when stopped early.
    public event EventHandler? Finished;
    public event PropertyChangedEventHandler? PropertyChanged;
    public event EventHandler? PresentationChanged;

    public CardPresentation Presentation => _step == Step.Off
        ? CardPresentation.Hidden
        : new CardPresentation(CardVisibility.Normal, AntigravityMeshPalettes.Blue, "hello", Mesh: Mesh, MeshMotion: PodMotion.Decorative);

    public void Greet()
    {
        if (_step != Step.Off) return;
        SetStep(Step.Hi);
        _timer = new DispatcherTimer { Interval = HiFor };
        _timer.Tick += (_, _) =>
        {
            if (_step == Step.Hi) { SetStep(Step.Name); _timer!.Interval = NameFor; }
            else Stop();
        };
        _timer.Start();
    }

    public void Stop()
    {
        _timer?.Stop();
        _timer = null;
        if (_step == Step.Off) return;
        SetStep(Step.Off);
        Finished?.Invoke(this, EventArgs.Empty);
    }

    private void SetStep(Step step)
    {
        _step = step;
        PropertyChanged?.Invoke(this, new PropertyChangedEventArgs(nameof(IsEnabled)));
        PresentationChanged?.Invoke(this, EventArgs.Empty);
    }

    public FrameworkElement CreateContentView() => new WelcomeCardView();

    public void ApplyContent(FrameworkElement view)
    {
        if (view is WelcomeCardView v && CurrentText is { } text) v.Apply(text);
    }

    public void SetHovered(bool hovered) { }

    // A click skips ahead to the setup window.
    public void OnCardClicked() => Stop();
}

// The hello's text, one letter at a time: old letters lift away, new ones rise into place.
public sealed class WelcomeCardView : Grid
{
    private const double FontSize = 22;
    private static readonly TimeSpan InFor = TimeSpan.FromMilliseconds(420), OutFor = TimeSpan.FromMilliseconds(200);
    private const double InStaggerMs = 45, OutStaggerMs = 22, Rise = 12;

    private readonly StackPanel _letters = new()
    {
        Orientation = Orientation.Horizontal,
        HorizontalAlignment = HorizontalAlignment.Center,
        VerticalAlignment = VerticalAlignment.Center,
    };
    private string _text = "";

    public WelcomeCardView()
    {
        ClipToBounds = true;
        Children.Add(_letters);
    }

    public string Text => _text;

    public void Apply(string text)
    {
        if (text == _text) return;
        _text = text;
        AutomationProperties.SetName(this, text);
        if (!PodMotion.Decorative || _letters.Children.Count == 0 && !IsLoaded)
        {
            Show(text, animate: PodMotion.Decorative);
            return;
        }

        // Lift the old word away, then bring the new one in.
        var old = _letters.Children.OfType<TextBlock>().ToList();
        for (int i = 0; i < old.Count; i++)
        {
            var begin = TimeSpan.FromMilliseconds(i * OutStaggerMs);
            Animate(old[i], 1, 0, 0, -Rise, OutFor, begin, new QuadraticEase { EasingMode = EasingMode.EaseIn });
        }
        var timer = new DispatcherTimer { Interval = OutFor + TimeSpan.FromMilliseconds(old.Count * OutStaggerMs) };
        timer.Tick += (_, _) => { timer.Stop(); if (_text == text) Show(text, animate: true); };
        timer.Start();
    }

    private void Show(string text, bool animate)
    {
        _letters.Children.Clear();
        int i = 0;
        foreach (char c in text)
        {
            var letter = new TextBlock
            {
                Text = c.ToString(),
                FontSize = FontSize,
                FontWeight = FontWeights.Black,
                Foreground = Brushes.Black,
                RenderTransform = new TranslateTransform(),
            };
            letter.SetResourceReference(TextBlock.FontFamilyProperty, "Geist");
            _letters.Children.Add(letter);
            if (animate)
            {
                letter.Opacity = 0;
                Animate(letter, 0, 1, Rise, 0, InFor, TimeSpan.FromMilliseconds(i * InStaggerMs),
                    new BackEase { EasingMode = EasingMode.EaseOut, Amplitude = 0.35 });
            }
            i++;
        }
    }

    private static void Animate(TextBlock letter, double fromOpacity, double toOpacity, double fromY, double toY,
        TimeSpan duration, TimeSpan begin, IEasingFunction ease)
    {
        letter.BeginAnimation(OpacityProperty, new DoubleAnimation(fromOpacity, toOpacity, duration)
        {
            BeginTime = begin,
            EasingFunction = new QuadraticEase { EasingMode = EasingMode.EaseOut },
            FillBehavior = FillBehavior.HoldEnd,
        });
        ((TranslateTransform)letter.RenderTransform).BeginAnimation(TranslateTransform.YProperty,
            new DoubleAnimation(fromY, toY, duration) { BeginTime = begin, EasingFunction = ease, FillBehavior = FillBehavior.HoldEnd });
    }
}
