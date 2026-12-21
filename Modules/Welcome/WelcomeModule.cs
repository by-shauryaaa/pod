using System;
using System.ComponentModel;
using System.Windows;
using System.Windows.Automation;
using System.Windows.Controls;
using System.Windows.Media;
using System.Windows.Threading;
using AgyPet.Controls;

namespace AgyPet.Modules.Welcome;

// First launch only: the pod says "hi." and then "i'm agPod." before the setup window opens.
// It is never a mod: it isn't in Settings, the drawer or the AOD, and it's off except while greeting.
public sealed class WelcomeModule : IPodCardModule, IPodDrawerHidden
{
    public const string ModuleId = "welcome";
    public static readonly TimeSpan HiFor = TimeSpan.FromSeconds(1.4);
    public static readonly TimeSpan NameFor = TimeSpan.FromSeconds(2.2);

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
        : new CardPresentation(CardVisibility.Normal, PodVisualSpec.White, _step == Step.Hi ? "hi" : "name");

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

public sealed class WelcomeCardView : Grid
{
    private readonly TextBlock _text = new()
    {
        FontSize = 22,
        FontWeight = FontWeights.Black,
        Foreground = Brushes.Black,
        HorizontalAlignment = HorizontalAlignment.Center,
        VerticalAlignment = VerticalAlignment.Center,
        TextTrimming = TextTrimming.None,
    };

    public WelcomeCardView()
    {
        _text.SetResourceReference(TextBlock.FontFamilyProperty, "Geist");
        Children.Add(_text);
    }

    public string Text => _text.Text;

    public void Apply(string text)
    {
        _text.Text = text;
        AutomationProperties.SetName(this, text);
    }
}
