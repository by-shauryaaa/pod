using System.Windows;
using System.Windows.Media;
using AgyPet.Config;
using AgyPet.Controls;
using AgyPet.Modules.Scrobbler;

namespace AgyPet.Modules.Music;

// Scrobbling as the Music card shows it: the mark on the artwork, the Sweep on the closed card, and one line in the drawer.
// The counting and sending is ScrobblerModule's work, and goes on when this card is off.
public sealed partial class MusicModule
{
    private static readonly TimeSpan FreshFor = TimeSpan.FromSeconds(0.5);
    private ScrobblerModule? _scrobbler;
    private int _sweepToken;
    private bool _sweepPending;
    private string? _songKey;
    private TimeSpan? _songAt; // When the song on the card last changed.
    public int Sweeps => _sweepToken;

    private void StartScrobbles()
    {
        _scrobbler = Services.Scrobbler();
        if (_scrobbler == null) return;
        _scrobbler.Progressed += ScrobbleProgressed;
        _scrobbler.StatusChanged += ScrobbleProgressed;
        _scrobbler.Scrobbled += SongScrobbled;
    }

    private void StopScrobbles()
    {
        if (_scrobbler == null) return;
        _scrobbler.Progressed -= ScrobbleProgressed;
        _scrobbler.StatusChanged -= ScrobbleProgressed;
        _scrobbler.Scrobbled -= SongScrobbled;
        _scrobbler = null;
    }

    private void ScrobbleProgressed(object? sender, EventArgs e) { if (_started) Publish(); }

    // The Sweep plays only if it's this song that can be seen on the closed card. The open card has the mark.
    private void SongScrobbled(string appId, ScrobbleSong song)
    {
        var s = State;
        if (IsDemo || !SettingsService.Instance.Scrobbler.ShowFlash || Presentation.Visibility != CardVisibility.Normal || s.Form != NowPlayingForm.Playing) return;
        if (!string.Equals(s.AppId, appId, StringComparison.OrdinalIgnoreCase) || ScrobbleMetadata.Clean(s.AppId, s.Track)?.Identity != song.Identity) return;
        Sweep();
    }

    private void Sweep() { _sweepToken++; _sweepPending = true; Publish(); }

    // The mark on the artwork.
    private ScrobbleNow? Scrobble => IsDemo ? _demoScrobble : State.Form == NowPlayingForm.Hidden ? null : _scrobbler?.NowFor(State.AppId, State.Track);

    private void NoticeSong(NowPlayingState s)
    {
        if (s.Form == NowPlayingForm.Hidden) { _songKey = null; return; }
        if (_songKey != null && _songKey != s.TrackKey) _songAt = Services.Clock();
        _songKey = s.TrackKey;
    }

    private bool SongIsFresh => _songAt is { } at && Services.Clock() - at < FreshFor;

    private string ScrobbleSummary => _scrobbler?.Summary ?? "";

    private void AddScrobbleStatus(List<FrameworkElement> parts, Color surface)
    {
        if (_scrobbler is not { } scrobbler) return;
        var icon = scrobbler.State is ScrobblerState.ReconnectNeeded or ScrobblerState.CheckKey ? MaterialSymbols.Error
            : scrobbler.IsConnected && scrobbler.IsEnabled ? MaterialSymbols.Check : MaterialSymbols.MusicNote;
        parts.Add(PodHome.Status(scrobbler.Summary, icon, icon == MaterialSymbols.Check, scrobbler.SummaryPressed, surface));
    }
}
