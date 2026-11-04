using System;
using System.Windows;
using System.Windows.Media;
using AgyPet.Config;
using AgyPet.Controls;
using AgyPet.Modules.Minis;

namespace AgyPet.Modules.Pomodoro;

public sealed class FocusMini : IMiniProvider
{
    public const string Id = "pomodoro.focus";

    private readonly PomodoroModule _module;
    private string _lastSignature = "";

    public FocusMini(PomodoroModule module)
    {
        _module = module;
    }

    public string MiniId => Id;
    public string MiniName => "Start focus";
    public string MiniDescription => "Start a focus session with your last settings";
    public Geometry MiniIcon => MaterialSymbols.Nutrition;
    public bool DefaultEnabled => false;
    public bool IsExpandable => false;

    public event EventHandler? MiniPresentationChanged;

    public MiniPresentation MiniPresentation
    {
        get
        {
            if (!_module.IsEnabled) return MiniPresentation.Hidden;
            if (_module.IsSessionActive) return MiniPresentation.Hidden;
            if (_module.IsDemo && !_module.IsDemoMiniFocus) return MiniPresentation.Hidden;

            int minutes = SettingsService.Instance.Pomodoro.FocusMinutes;
            return new MiniPresentation(true, MaterialSymbols.Nutrition, $"Focus {minutes}min", PodVisualSpec.PodOrange);
        }
    }

    public void NotifyChanged()
    {
        var pres = MiniPresentation;
        string sig = $"{pres.Visible}|{pres.Text}|{pres.Surface}";
        if (sig != _lastSignature)
        {
            _lastSignature = sig;
            MiniPresentationChanged?.Invoke(this, EventArgs.Empty);
        }
    }

    public void OnMiniClicked()
    {
        _module.TogglePlay();
    }

    public FrameworkElement? CreateExpandedView() => null;
    public void ApplyExpanded(FrameworkElement view) { }
    public void SetMiniExpanded(bool expanded) { }
    public void SetMiniShowing(bool showing) { }
}
