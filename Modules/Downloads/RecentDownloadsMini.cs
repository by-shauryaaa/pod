using System;
using System.Windows;
using System.Windows.Media;
using AgyPet.Controls;
using AgyPet.Modules.Minis;

namespace AgyPet.Modules.Downloads;

// Mini: Recent downloads (§3.4).
public sealed class RecentDownloadsMini : IMiniProvider
{
    private readonly DownloadsModule _module;

    public RecentDownloadsMini(DownloadsModule module)
    {
        _module = module;
        _module.PresentationChanged += (_, _) => MiniPresentationChanged?.Invoke(this, EventArgs.Empty);
    }

    public string MiniId => "downloads.recent";
    public string MiniName => "Recent downloads";
    public string MiniDescription => "Show recent downloaded files";
    public Geometry MiniIcon => MaterialSymbols.ArrowDownward;
    public bool DefaultEnabled => false;

    public MiniPresentation MiniPresentation =>
        new(true, MaterialSymbols.ArrowDownward, "Recent Downloads", DownloadsModule.FinishedSurface);

    public event EventHandler? MiniPresentationChanged;

    public bool IsExpandable => true;

    public FrameworkElement? CreateExpandedView() => new RecentDownloadsExpandedView(_module);

    public void ApplyExpanded(FrameworkElement view)
    {
        if (view is RecentDownloadsExpandedView expanded)
            expanded.Apply();
    }

    public void OnMiniClicked() { }
}
