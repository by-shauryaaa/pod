using System;
using System.Collections.Generic;
using System.ComponentModel;
using System.Diagnostics;
using System.Linq;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Media;
using System.Windows.Threading;
using Microsoft.Win32;
using AgyPet.Config;
using AgyPet.Controls;
using AgyPet.Modules.Dictation.Engine;
using AgyPet.Native;
using AgyPet.Utils;

namespace AgyPet.Modules.Dictation;

// Stage 1 of docs/dictation-module-plan.md: hold or double-tap the shortcut, talk, and see the text in a test window.
// The card is a plain stand-in for Big mouth and Lines.
public sealed class DictationModule : IPodCardModule, IModuleLifecycle
{
    public const string ModuleId = "dictation";
    private static readonly TimeSpan UnloadAfter = TimeSpan.FromMinutes(15);
    private static readonly Stopwatch Monotonic = Stopwatch.StartNew();

    private bool _started;
    private DispatcherTimer? _timer;
    private DictationSession? _session;
    private IDictationMic? _mic;
    private EngineClient? _engine;
    private KeyHook? _hook;
    private string _keys = "";
    private SpeechModel _model = ModelStore.Parakeet;

    public string Id => ModuleId;
    public string Name => "Dictation";
    public string Description => "Hold a key, talk, and your words are typed for you";
    public bool HasSettings => false;
    public NormalPodSize NormalSize => NormalPodSize.Small;
    public bool IsEnabled
    {
        get => SettingsService.Instance.DictationActive;
        set => SettingsService.Instance.DictationEnabled = value;
    }

    public event PropertyChangedEventHandler? PropertyChanged;
    public event EventHandler? PresentationChanged;

    // Where the text goes until pasting is built.
    public Action<DictationResult> Deliver { get; set; } = result => Views.DictationTestWindow.Show(result, ModelStore.Get(SettingsService.Instance.Dictation.Model).Name);

    // Replaced by tests.
    internal Func<Action<Action>, IDictationMic> CreateMic { get; set; } = post => new MicCapture(post);
    internal Func<ProcessStartInfo>? EngineCommand { get; set; }

    public DictationSession? Session => _session;

    public void Start()
    {
        if (_started) return;
        _started = true;
        SettingsService.Instance.PropertyChanged += SettingsChanged;
        Apply();
    }

    public void Stop()
    {
        if (!_started) return;
        _started = false;
        SettingsService.Instance.PropertyChanged -= SettingsChanged;
        Apply();
    }

    private void SettingsChanged(object? sender, PropertyChangedEventArgs e)
    {
        if (e.PropertyName is not (nameof(SettingsService.DictationActive) or nameof(SettingsService.Dictation))) return;
        Apply();
        PropertyChanged?.Invoke(this, new PropertyChangedEventArgs(nameof(IsEnabled)));
    }

    // Brings everything in line with the settings. The keyboard is only watched while there is a model to dictate with.
    private void Apply()
    {
        var settings = SettingsService.Instance.Dictation;
        var model = ModelStore.Get(settings.Model);
        bool on = _started && IsEnabled && ModelStore.Find(model) != null;
        // The engine holds one model, so another one means starting over.
        if (model != _model) { Deactivate(); _model = model; }
        string keys = on ? $"{settings.Shortcut}|{settings.HandsFreeShortcut}" : "";
        if (on && _session == null) Activate();
        if (_session != null) _session.DoubleTap = settings.DoubleTap;
        if (keys != _keys)
        {
            _keys = keys;
            _hook?.Dispose();
            _hook = null;
            _session?.Stop();
            if (on) WatchKeys(settings);
        }
        if (!on) Deactivate();
    }

    private void Activate()
    {
        var dispatcher = Dispatcher.CurrentDispatcher;
        var model = _model;
        _timer = new DispatcherTimer(DispatcherPriority.Send);
        _timer.Tick += (_, _) => { _session?.Tick(Monotonic.Elapsed); Schedule(); };
        _mic = CreateMic(action => dispatcher.BeginInvoke(DispatcherPriority.Send, action));
        _engine = new EngineClient(() => ModelStore.Find(model), UnloadAfter, EngineCommand);
        _session = new DictationSession(_mic, _engine, () => Monotonic.Elapsed);
        _session.Changed += OnSessionChanged;
        _session.Finished += result => Deliver(result);
        UserActivity.Instance.SessionChanged += OnLockChanged;
        SystemEvents.PowerModeChanged += OnPowerChanged;
    }

    private void Deactivate()
    {
        if (_session == null) return;
        _hook?.Dispose();
        _hook = null;
        _keys = "";
        UserActivity.Instance.SessionChanged -= OnLockChanged;
        SystemEvents.PowerModeChanged -= OnPowerChanged;
        _session.Stop();
        _session = null;
        _timer?.Stop();
        _timer = null;
        (_mic as IDisposable)?.Dispose();
        _mic = null;
        _engine?.Dispose();
        _engine = null;
        PresentationChanged?.Invoke(this, EventArgs.Empty);
    }

    private void WatchKeys(DictationSettings settings)
    {
        var shortcuts = new List<DictationShortcut>();
        if (DictationShortcut.TryParse(settings.Shortcut, out var main, out _)) shortcuts.Add(main);
        if (DictationShortcut.TryParse(settings.HandsFreeShortcut, out var handsFree, out _)) shortcuts.Add(handsFree);
        // Caps Lock stops switching capitals, so leaving them on would strand them.
        if (shortcuts.Any(s => s.IsCapsLock) && KeyHook.CapitalsOn) KeyHook.SwitchCapitals();
        var dispatcher = Dispatcher.CurrentDispatcher;
        _hook = new KeyHook(shortcuts, (source, signal, at) => dispatcher.BeginInvoke(DispatcherPriority.Send, () => OnKey(source, signal, at)),
            () => Monotonic.Elapsed, FullscreenState.IsGame);
    }

    private void OnKey(int source, KeySignal signal, TimeSpan at)
    {
        if (_session is not { } session) return;
        if (source == KeyHook.EscapeSource || signal == KeySignal.Interrupt) session.Cancel();
        else if (source == 0 && signal == KeySignal.Press) session.Press(at);
        else if (source == 0) session.Release(at);
        else if (signal == KeySignal.Press) session.ToggleHandsFree(at);
        OnSessionChanged();
    }

    private void OnSessionChanged()
    {
        if (_hook != null) _hook.TakeEscape = _session?.IsBusy == true;
        Schedule();
        PresentationChanged?.Invoke(this, EventArgs.Empty);
    }

    private void Schedule()
    {
        if (_timer == null) return;
        _timer.Stop();
        if (_session?.Deadline is not { } at) return;
        _timer.Interval = TimeSpan.FromMilliseconds(Math.Max(1, (at - Monotonic.Elapsed).TotalMilliseconds));
        _timer.Start();
    }

    // A key let go on the lock screen is never seen, so locking ends the dictation.
    private void OnLockChanged(object? sender, EventArgs e) => _timer?.Dispatcher.BeginInvoke(() =>
    {
        if (UserActivity.Instance.IsLocked) _session?.Cancel();
        else _hook?.Refresh();
    });

    private void OnPowerChanged(object sender, PowerModeChangedEventArgs e)
    {
        if (e.Mode == PowerModes.Resume) _hook?.Refresh();
    }

    public CardPresentation Presentation => _session is not { } s || !IsEnabled || s.Phase == DictationPhase.Idle
        ? CardPresentation.Hidden
        : new CardPresentation(CardVisibility.Normal, PodPalette.Pink, "dictation");

    public FrameworkElement CreateContentView() => new TextBlock
    {
        FontSize = 13, FontWeight = FontWeights.SemiBold, Foreground = Brushes.Black,
        HorizontalAlignment = HorizontalAlignment.Center, VerticalAlignment = VerticalAlignment.Center
    };

    public void ApplyContent(FrameworkElement view)
    {
        if (view is not TextBlock text || _session is not { } s) return;
        text.Text = s.Phase switch
        {
            DictationPhase.Listening => s.IsHandsFree ? "Hands-free" : "Listening",
            DictationPhase.Working => "Working",
            DictationPhase.Done => "Done",
            DictationPhase.Cancelled => "Cancelled",
            DictationPhase.NoSound => "No sound",
            DictationPhase.Problem => s.Problem switch
            {
                DictationProblem.MicrophoneBlocked => "Mic blocked",
                DictationProblem.NoMicrophone => "No mic",
                _ => "Try again"
            },
            _ => text.Text // leaving: keep the last word while the card closes
        };
        // The plain stand-in for the mouth: it brightens with your voice.
        text.Opacity = s.Phase == DictationPhase.Listening ? 0.55 + 0.45 * Math.Min(1, Math.Sqrt(s.Level) * 4) : 1;
    }

    public void SetHovered(bool hovered) { }

    public void OnCardClicked()
    {
        if (_session is not { } s) return;
        if (s.Phase is DictationPhase.NoSound or DictationPhase.Problem) s.Retry(Monotonic.Elapsed);
        else s.Click(Monotonic.Elapsed);
    }
}
