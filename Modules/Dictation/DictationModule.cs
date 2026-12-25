using System;
using System.Collections.Generic;
using System.ComponentModel;
using System.Diagnostics;
using System.Linq;
using System.Threading.Tasks;
using System.Windows;
using System.Windows.Threading;
using Microsoft.Win32;
using AgyPet.Config;
using AgyPet.Controls;
using AgyPet.Modules.Dictation.Engine;
using AgyPet.Native;
using AgyPet.Utils;

namespace AgyPet.Modules.Dictation;

// Hold or double-tap the shortcut, talk, and the text is pasted where you were typing (docs/dictation-module-plan.md).
public sealed partial class DictationModule : IPodCardModule, IModuleLifecycle, IPodModuleAccess, Minis.IMiniSource
{
    public const string ModuleId = "dictation";
    private static readonly TimeSpan UnloadAfter = TimeSpan.FromMinutes(15);
    private static readonly Stopwatch Monotonic = Stopwatch.StartNew();

    private bool _started, _wasEnabled, _deleting;
    private DispatcherTimer? _timer;
    private DictationSession? _session;
    private IDictationMic? _mic;
    private EngineClient? _engine;
    private KeyHook? _hook;
    private TextPaster? _paster;
    private MediaPauser? _media;
    private Task<PasteTarget>? _target;
    private TextFixes? _fixes; // made again when the settings change
    private double _faint, _faintAt;
    private string _keys = "";
    private readonly VoiceMeter _meter = new();
    private SpeechModel _model = ModelStore.Cohere;

    public string Id => ModuleId;
    public string Name => "Dictation";
    public string Description => "Hold a key, talk, and your words are typed for you";
    public bool HasSettings => true;
    public NormalPodSize NormalSize => NormalPodSize.Small;
    public bool IsEnabled
    {
        get => SettingsService.Instance.DictationActive;
        set => SettingsService.Instance.DictationEnabled = value;
    }

    public event PropertyChangedEventHandler? PropertyChanged;
    public event EventHandler? PresentationChanged;

    // The last text, kept only in memory. Never one that went into a password box, as far as the app says it is one.
    public string? LastText { get; internal set; }
    public event Action<DictationResult>? TextReady;

    // Replaced by tests.
    internal Func<Action<Action>, IDictationMic> CreateMic { get; set; } = post => new MicCapture(post);
    internal Func<IMediaPlayers> CreatePlayers { get; set; } = () => new WindowsMediaPlayers();
    internal Func<ProcessStartInfo>? EngineCommand { get; set; }
    internal Func<string, PasteResult>? PasteInstead { get; set; }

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
        _download?.Stop();
        Apply();
    }

    private void SettingsChanged(object? sender, PropertyChangedEventArgs e)
    {
        if (e.PropertyName is nameof(SettingsService.PrivacyMode) or nameof(SettingsService.PrivacyHides)) PresentationChanged?.Invoke(this, EventArgs.Empty);
        if (e.PropertyName is not (nameof(SettingsService.DictationActive) or nameof(SettingsService.Dictation))) return;
        Apply();
        PropertyChanged?.Invoke(this, new PropertyChangedEventArgs(nameof(IsEnabled)));
    }

    // Brings everything in line with the settings. The keyboard is only watched while there is a model to dictate with.
    private void Apply()
    {
        _fixes = null;
        var settings = SettingsService.Instance.Dictation;
        var model = ModelStore.Get(settings.Model);
        // Switching the mod off also stops its download.
        if (_wasEnabled && !IsEnabled) _download?.Stop();
        _wasEnabled = IsEnabled;
        if (_download != null && model.Id != _download.Model.Id) { _download.Stop(); _download.Changed -= DownloadChanged; _download = null; }
        Download.Refresh();
        bool on = _started && IsEnabled && !_deleting && Download.State == ModelState.Ready;
        bool keep = settings.KeepRecordings && SettingsService.Instance.DeveloperMode;
        Recordings.SetOn(keep);
        // The engine holds one model, so another one means starting over.
        if (model != _model) { Deactivate(); _model = model; }
        string keys = on ? $"{settings.Shortcut}|{settings.HandsFreeShortcut}" : "";
        if (on && _session == null) Activate();
        if (_engine != null) _engine.KeepLoaded = settings.KeepReady;
        (_mic as MicCapture)?.Use(settings.Microphone);
        if (_session != null) (_session.DoubleTap, _session.KeepSound) = (settings.DoubleTap, keep);
        if (keys != _keys)
        {
            _keys = keys;
            _hook?.Dispose();
            _hook = null;
            _session?.Stop();
            if (on) WatchKeys(settings);
        }
        if (!on) Deactivate();
        KeepQuiet();
        AnnounceStatus();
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
        _session.Working += () => _target = TextPaster.LookAsync();
        _session.Deliver = DeliverAsync;
        _session.Fix = text => (_fixes ??= new TextFixes(SettingsService.Instance.Dictation, Spelling.IsWord)).Apply(text);
        // Starting Windows' spelling checker takes a moment, so not when the first text is waiting.
        Task.Run(() => Spelling.IsWord("ready"));
        _paster = new TextPaster();
        _media = new MediaPauser(CreatePlayers());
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
        KeepQuiet();
        // pod may be closing: don't leave the music paused.
        _media?.Settled.Wait(500);
        _media = null;
        _timer?.Stop();
        _timer = null;
        (_mic as IDisposable)?.Dispose();
        _mic = null;
        _engine?.Dispose();
        _engine = null;
        _paster?.Dispose();
        _paster = null;
        LastText = null;
        PresentationChanged?.Invoke(this, EventArgs.Empty);
    }

    private async Task<bool> DeliverAsync(DictationResult result)
    {
        LastText = result.Text;
        // If it stopped by itself, you may be somewhere else by now. If the voice was too faint, the words are probably wrong.
        var (outcome, isPassword) = result.StoppedItself || result.TooFaint || _paster == null ? (PasteResult.Nowhere, _target is { } looked && (await looked).IsPassword)
            : PasteInstead != null ? (PasteInstead(result.Text), false)
            : await _paster.PasteAsync(result.Text, _target ?? TextPaster.LookAsync());
        if (isPassword && outcome == PasteResult.Pasted) LastText = null;
        if (!isPassword)
        {
            TextReady?.Invoke(result);
            if (result.Sound != null) _ = Task.Run(() => Recordings.Save(result, _model.Name, outcome == PasteResult.Pasted, DateTime.Now));
        }
        return outcome == PasteResult.Pasted;
    }

    private async Task CopyLastAsync()
    {
        if (LastText is { } text && _paster is { } paster && await paster.CopyAsync(text)) _session?.Copied();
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
            () => Monotonic.Elapsed, () => SettingsService.Instance.Dictation.OffInFullScreen ? FullscreenState.IsActive() : FullscreenState.IsGame());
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
        KeepQuiet();
        PresentationChanged?.Invoke(this, EventArgs.Empty);
        // The model may have been deleted by the app that keeps it. Then the drawer offers the download again.
        if (_session is { Phase: DictationPhase.Problem, Problem: DictationProblem.EngineFailed } && ModelStore.Find(_model) == null)
            Dispatcher.CurrentDispatcher.BeginInvoke(Apply);
    }

    // Music stays paused until the text is pasted, not just until you stop talking.
    private void KeepQuiet() => _media?.SetQuiet(SettingsService.Instance.Dictation.PauseMusic && _session?.Phase is DictationPhase.Listening or DictationPhase.Working);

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
        // One content key for every state, so the face moves from one to the next instead of fading.
        : new CardPresentation(CardVisibility.Normal, PodPalette.Pink, "dictation", TakesOver: true,
            HoldsPointerCriticalUi: s.Phase is DictationPhase.NoSound or DictationPhase.Problem or DictationPhase.NotPasted);

    public FrameworkElement CreateContentView() => new DictationCardView(ReadFace, OnButton);

    public void ApplyContent(FrameworkElement view) =>
        (view as DictationCardView)?.Apply(SettingsService.Instance.Dictation.Look, _session?.Phase switch
        {
            DictationPhase.NoSound => "Can\u2019t hear you. Try again",
            DictationPhase.Problem => _session.Problem switch
            {
                DictationProblem.MicrophoneBlocked => "Windows is blocking the microphone. Open settings",
                DictationProblem.NoMicrophone => "No microphone found. Try again",
                _ => "Something went wrong. Try again"
            },
            DictationPhase.NotPasted => _session.IsFaint ? "Could barely hear you. Copy the text anyway" : _session.StoppedItself ? "Stopped by itself. Copy the text" : "Couldn\u2019t paste. Copy the text",
            _ => null
        });

    private DictationFace ReadFace()
    {
        double now = Monotonic.Elapsed.TotalSeconds;
        if (_session is not { } s) return new(DictationPhase.Idle, 0, now, _meter.Ago);
        if (s.Phase == DictationPhase.Listening) _meter.Update(s.Level, now);
        // The ear takes a moment to lean in or out.
        double step = (now - _faintAt) / 0.45;
        _faintAt = now;
        _faint = s.Phase != DictationPhase.Listening ? (s.IsFaint ? 1 : 0) : Math.Clamp(_faint + (s.IsFaint ? step : -step), 0, 1);
        return new(s.Phase, s.InPhase.TotalSeconds, now, _meter.Ago, Faint: _faint);
    }

    public void SetHovered(bool hovered) => _session?.SetHovered(hovered);

    // The rest of the card ends a hands-free dictation. The states with a button only listen to the button.
    public void OnCardClicked() { if (Monotonic.Elapsed >= _clicksCountFrom) _session?.Click(Monotonic.Elapsed); }

    private void OnButton()
    {
        if (_session is not { } s) return;
        if (s.Phase == DictationPhase.NotPasted) _ = CopyLastAsync();
        else if (s.Phase == DictationPhase.Problem && s.Problem == DictationProblem.MicrophoneBlocked)
            Process.Start(new ProcessStartInfo("ms-settings:privacy-microphone") { UseShellExecute = true })?.Dispose();
        else if (s.Phase is DictationPhase.NoSound or DictationPhase.Problem) s.Retry(Monotonic.Elapsed);
        OnSessionChanged();
    }
}
