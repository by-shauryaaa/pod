using System.ComponentModel;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Threading;
using AgyPet.Config;
using AgyPet.Controls;
using AgyPet.Modules;
using AgyPet.Modules.Minis;
using AgyPet.Native;
using AgyPet.State;
using AgyPet.Utils;

namespace AgyPet;

// Always-on display: a row of minis shown in place of the hidden pod when no card is showing (docs/aod-plan.md).
public partial class MainWindow
{
    private readonly AodView _aodView = new();
    private readonly AodController _aod = new();
    private readonly DispatcherTimer _aodFullscreenTimer = new(DispatcherPriority.Background) { Interval = TimeSpan.FromSeconds(2) };
    private TopEdgeWatcher? _edgeWatcher;
    private readonly List<IMiniProvider> _aodProviders = new();
    private bool _aodTarget, _aodFullscreen, _aodDisposed;
    private double _aodProgress; // 0 = hidden above the edge, 1 = shown.
    private MiniView? _pressedMini;

    public AodView AodView => _aodView;
    public AodController Aod => _aod;
    public bool IsAodShowing => _aodTarget;
    public bool SuppressFullscreenCheck { get; set; }

    private void InitializeAod()
    {
        PodCanvas.Children.Insert(0, _aodView);
        _aodView.MouseEnter += (_, _) => _aod.SetPointerOver(true);
        _aodView.MouseLeave += (_, _) => _aod.SetPointerOver(false);
        _aodView.ExpandedChanged += (_, _) =>
        {
            _aod.SetMiniExpanded(_aodView.IsAnyMiniExpanded);
            UpdateHostHeight(false);
            PositionAod();
            if (!_aodView.IsAnyMiniExpanded)
            {
                foreach (var card in _cards.Where(c => c.HasPendingChange)) card.Refresh();
                UpdateWindowVisibility();
            }
        };
        _aod.Changed += (_, _) => UpdateWindowVisibility();
        _edgeWatcher = new TopEdgeWatcher(AodEdgeBand);
        _edgeWatcher.Touched += (_, _) => _aod.Peek();
        _aodFullscreenTimer.Tick += (_, _) =>
        {
            if (SuppressFullscreenCheck) { _aodFullscreen = false; return; }
            bool fullscreen = FullscreenState.IsActive();
            if (fullscreen == _aodFullscreen) return;
            _aodFullscreen = fullscreen;
            if (fullscreen) _aod.EndPeek();
            UpdateWindowVisibility();
        };
        SettingsService.Instance.PropertyChanged += AodSettingsChanged;
        UserActivity.Instance.SessionChanged += AodSessionChanged;
        ModuleRegistry.Modules.CollectionChanged += AodModulesChanged;
        RebuildAodMinis();
        Closed += (_, _) => DisposeAod();
    }

    private void AodSettingsChanged(object? sender, PropertyChangedEventArgs e)
    {
        if (e.PropertyName is not (nameof(SettingsService.Aod) or nameof(SettingsService.AodEnabled)
            or nameof(SettingsService.ScreenshotsEnabled) or nameof(SettingsService.DownloadsEnabled)
            or nameof(SettingsService.EnableAntigravity) or null or "")) return;
        Dispatcher.BeginInvoke(() =>
        {
            if (_aodDisposed) return;
            var settings = SettingsService.Instance.Aod;
            if (!settings.Enabled || settings.Trigger == AodTrigger.Always) _aod.EndPeek();
            RebuildAodMinis();
        });
    }

    private void AodSessionChanged(object? sender, EventArgs e) => Dispatcher.BeginInvoke(() =>
    {
        if (_aodDisposed) return;
        if (UserActivity.Instance.IsLocked) _aod.EndPeek();
        UpdateWindowVisibility();
    });

    private void AodModulesChanged(object? sender, System.Collections.Specialized.NotifyCollectionChangedEventArgs e) => RebuildAodMinis();

    // Re-subscribes to the minis the user turned on, then refreshes what the AOD shows.
    private void RebuildAodMinis()
    {
        foreach (var provider in _aodProviders)
        {
            provider.MiniPresentationChanged -= AodMiniChanged;
            provider.SetMiniShowing(false);
        }
        _aodProviders.Clear();
        _aodProviders.AddRange(MiniRegistry.Enabled(SettingsService.Instance.Aod));
        foreach (var provider in _aodProviders)
        {
            provider.MiniPresentationChanged += AodMiniChanged;
            provider.SetMiniShowing(_aodTarget);
        }
        RefreshAodView();
        UpdateWindowVisibility();
    }

    private void AodMiniChanged(object? sender, EventArgs e)
    {
        if (Dispatcher.CheckAccess()) OnAodMiniChanged();
        else Dispatcher.BeginInvoke(OnAodMiniChanged);
    }

    private void OnAodMiniChanged()
    {
        if (_aodDisposed) return;
        RefreshAodView();
        UpdateWindowVisibility();
    }

    // Rebuilds the row only when the set of visible minis changes; otherwise updates them in place.
    private void RefreshAodView()
    {
        var visible = _aodProviders.Where(p => p.MiniPresentation.Visible).ToList();
        if (visible.SequenceEqual(_aodView.Minis.Select(m => m.Provider))) _aodView.RefreshMinis();
        else
        {
            _aodView.SetMinis(visible);
            UpdateShellLayout();
        }
    }

    // Public for tests and the settings page: re-evaluates whether the AOD should show.
    public void RefreshAod() => UpdateWindowVisibility();

    // Sets the AOD's target from settings and pod state; the render loop animates towards it.
    private void EvaluateAod()
    {
        if (_aodDisposed) return;
        var settings = SettingsService.Instance.Aod;
        bool locked = UserActivity.Instance.IsLocked;
        _edgeWatcher?.SetRunning(settings.Enabled && settings.Trigger == AodTrigger.TopCentre && !locked);
        if (settings.Enabled && !locked && !SuppressFullscreenCheck) { if (!_aodFullscreenTimer.IsEnabled) _aodFullscreenTimer.Start(); }
        else { _aodFullscreenTimer.Stop(); _aodFullscreen = false; }

        bool cardsVisible = _cards.Any(c => c.Applied.Visibility != CardVisibility.Hidden);
        bool show = AodController.ShouldShow(settings, _aod.IsPeeking, cardsVisible, _launcher.IsOpen, locked,
            _aodFullscreen, _aodView.MiniCount > 0);
        if (show == _aodTarget) return;
        _aodTarget = show;
        foreach (var provider in _aodProviders) provider.SetMiniShowing(show);
        if (show)
        {
            _aodView.RefreshMinis();
            PositionAod();
        }
        ApplyAodProgress();
        StartRendering();
    }

    private bool TickAod(double dt)
    {
        double target = _aodTarget ? 1.0 : 0.0;
        if (_aodProgress == target) return false;
        double step = dt / PodCardHost.MorphDurationMs;
        _aodProgress = target > _aodProgress ? Math.Min(1.0, _aodProgress + step) : Math.Max(0.0, _aodProgress - step);
        ApplyAodProgress();
        return _aodProgress != target;
    }

    // Floats down from above the screen edge while fading in; the reverse to hide.
    private void ApplyAodProgress()
    {
        double t = 1 - Math.Pow(1 - _aodProgress, 3); // Cubic ease-out, as the card morphs.
        _aodView.Opacity = t;
        _aodView.Slide.Y = -(1 - t) * (PodVisualSpec.AodShellHeight + PodHost.Margin.Top);
        _aodView.Visibility = _aodProgress > 0 || _aodTarget ? Visibility.Visible : Visibility.Collapsed;
        _aodView.IsHitTestVisible = _aodTarget;
    }

    private void PositionAod()
    {
        double width = _aodView.Width;
        if (double.IsNaN(width) || width <= 0) return;
        Canvas.SetLeft(_aodView, CenteredLeft(width) - _windowLeft);
        Canvas.SetTop(_aodView, 0);
    }

    // The pod's centre and the trigger strip's half-width, in physical pixels.
    private (double CenterX, double HalfWidth)? AodEdgeBand()
    {
        var target = PresentationSource.FromVisual(this)?.CompositionTarget;
        if (target == null) return null;
        double scale = target.TransformToDevice.M11;
        double half = Math.Max(PodVisualSpec.AodEdgeBandHalfWidth, double.IsNaN(_aodView.Width) ? 0 : _aodView.Width / 2);
        return (_currentPillCenterX * scale, half * scale);
    }

    public enum TrayClickResult { None, TogglePeek, OpenDrawer }
    public static TrayClickResult DecideTrayClick(AppConfigData c) =>
        c.TrayClickAction == TrayClickAction.Drawer ? TrayClickResult.OpenDrawer
        : c.Aod.Enabled && c.Aod.Trigger != AodTrigger.Always ? TrayClickResult.TogglePeek
        : TrayClickResult.None;

    public bool CanShowAodFromMenu =>
        SettingsService.Instance.Aod.Enabled &&
        !_aodTarget &&
        !_cards.Any(c => c.Applied.Visibility != CardVisibility.Hidden) &&
        SettingsService.Instance.Aod.Trigger != AodTrigger.Always;

    public void ShowAodFromMenu() => _aod.Peek();

    private void OnTrayClicked()
    {
        switch (DecideTrayClick(SettingsService.Instance.CurrentConfig))
        {
            case TrayClickResult.TogglePeek:
                _aod.TogglePeek();
                break;
            case TrayClickResult.OpenDrawer:
                if (ModuleRegistry.Modules.OfType<IPodCardModule>().Any(m => m.IsEnabled))
                {
                    OpenModuleDrawer();
                }
                break;
        }
    }

    private void DisposeAod()
    {
        if (_aodDisposed) return;
        _aodDisposed = true;
        SettingsService.Instance.PropertyChanged -= AodSettingsChanged;
        UserActivity.Instance.SessionChanged -= AodSessionChanged;
        ModuleRegistry.Modules.CollectionChanged -= AodModulesChanged;
        _edgeWatcher?.Dispose();
        _aodFullscreenTimer.Stop();
        _aod.EndPeek();
        foreach (var provider in _aodProviders)
        {
            provider.MiniPresentationChanged -= AodMiniChanged;
            provider.SetMiniShowing(false);
        }
        _aodProviders.Clear();
    }
}
