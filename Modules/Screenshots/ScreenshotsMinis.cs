using System;
using System.Windows;
using System.Windows.Media;
using AgyPet.Controls;
using AgyPet.Modules.Minis;

namespace AgyPet.Modules.Screenshots;

// Mini: Take screenshot ("Capture") (§2.1).
public sealed class ScreenshotCaptureMini : IMiniProvider
{
    private readonly ScreenshotsModule? _module;
    private readonly Action? _customLaunch;

    public ScreenshotCaptureMini(ScreenshotsModule module) => _module = module;
    public ScreenshotCaptureMini(Action customLaunch) => _customLaunch = customLaunch;

    public string MiniId => "screenshots.capture";
    public string MiniName => "Take screenshot";
    public string MiniDescription => "Start a screen capture (Win+Shift+S)";
    public Geometry MiniIcon => MaterialSymbols.ScreenshotFrame2;
    public bool DefaultEnabled => false;
    public bool IsExpandable => false;

    public MiniPresentation MiniPresentation =>
        new(true, MaterialSymbols.ScreenshotFrame2, "Capture", ScreenshotsModule.Surface);

    public event EventHandler? MiniPresentationChanged
    {
        add { }
        remove { }
    }

    public void OnMiniClicked()
    {
        if (_customLaunch != null) { _customLaunch(); return; }
        _module?.Services.HideAod();
        _module?.Services.LaunchScreenClip();
    }
}

// Mini: Recent screenshots (§2.2).
public sealed class ScreenshotRecentMini : IMiniProvider
{
    private readonly ScreenshotsModule _module;

    public ScreenshotRecentMini(ScreenshotsModule module)
    {
        _module = module;
        _module.PresentationChanged += (_, _) => MiniPresentationChanged?.Invoke(this, EventArgs.Empty);
    }

    public string MiniId => "screenshots.recent";
    public string MiniName => "Recent screenshots";
    public string MiniDescription => "Show recent screenshots";
    public Geometry MiniIcon => MaterialSymbols.ScreenshotFrame2;
    public bool DefaultEnabled => false;

    public MiniPresentation MiniPresentation =>
        new(true, MaterialSymbols.ScreenshotFrame2, "Recent Screenshots", ScreenshotsModule.Surface);

    public event EventHandler? MiniPresentationChanged;

    public bool IsExpandable => true;

    public FrameworkElement? CreateExpandedView() => new RecentScreenshotsExpandedView(_module);

    public void ApplyExpanded(FrameworkElement view)
    {
        if (view is RecentScreenshotsExpandedView expanded)
            expanded.Apply();
    }

    public void OnMiniClicked() { }
}
