using System;
using System.Windows;
using System.Windows.Media;
using AgyPet.Config;
using AgyPet.Controls;
using AgyPet.Modules.Minis;

namespace AgyPet.Modules.Music;

public sealed class MusicMini : IMiniProvider
{
    public const string Id = "music.resume";

    private readonly MusicModule _module;
    private string _lastSignature = "";

    public MusicMini(MusicModule module)
    {
        _module = module;
    }

    public string MiniId => Id;
    public string MiniName => "Music";
    public string MiniDescription => "Resume the last song, or open your music app";
    public Geometry MiniIcon => MaterialSymbols.PlayCircle;
    public bool DefaultEnabled => false;
    public bool IsExpandable => false;

    public event EventHandler? MiniPresentationChanged;

    public MiniPresentation MiniPresentation
    {
        get
        {
            if (_module.IsDemo)
            {
                if (_module.DemoKind == MusicDemoKind.MiniResume)
                    return new MiniPresentation(true, MaterialSymbols.PlayCircle, "Motorcycle Boy", _module.SurfaceFor("demo-heart"));
                if (_module.DemoKind == MusicDemoKind.MiniOpenApp)
                    return new MiniPresentation(true, MaterialSymbols.MusicNote, "Spotify", MusicModule.DefaultSurface);
                return MiniPresentation.Hidden;
            }

            if (!_module.IsEnabled) return MiniPresentation.Hidden;

            // Hidden while something is playing or in transition
            if (_module.State.Form is NowPlayingForm.Playing or NowPlayingForm.Next)
                return MiniPresentation.Hidden;

            // Resume state: a media session has a track and is paused
            var paused = _module.Tracker.LastPaused;
            if (paused != null)
            {
                Color surface = SettingsService.Instance.Music.UseArtColours
                    ? _module.SurfaceFor(paused.TrackKey)
                    : MusicModule.DefaultSurface;
                return new MiniPresentation(true, MaterialSymbols.PlayCircle, _module.IsPrivate ? "Resume music" : paused.Track.Title, surface);
            }

            // Open app state: no session playing/paused and an app was seen before
            string? lastApp = SettingsService.Instance.Music.LastAppId;
            if (!string.IsNullOrEmpty(lastApp) && !SettingsService.Instance.Music.IgnoredApps.Contains(lastApp, StringComparer.OrdinalIgnoreCase))
            {
                string appName = _module.Services.ResolveAppName(lastApp);
                return new MiniPresentation(true, MaterialSymbols.MusicNote, appName, MusicModule.DefaultSurface);
            }

            return MiniPresentation.Hidden;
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
        if (_module.IsDemo) return;

        var paused = _module.Tracker.LastPaused;
        if (paused != null)
        {
            _module.Resume(paused.SessionId);
            return;
        }

        string? lastApp = SettingsService.Instance.Music.LastAppId;
        if (!string.IsNullOrEmpty(lastApp))
        {
            _module.OpenApp(lastApp);
        }
    }

    public FrameworkElement? CreateExpandedView() => null;
    public void ApplyExpanded(FrameworkElement view) { }
    public void SetMiniExpanded(bool expanded) { }
    public void SetMiniShowing(bool showing) { }
}
