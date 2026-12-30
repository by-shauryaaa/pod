using AgyPet.Boost;
using AgyPet.Config;
using AgyPet.Controls;

namespace AgyPet.Modules.Music;

// Volume boost: makes the playing app louder than Windows' 100 %. Every output has its own level, and Settings → Music can switch it off for good.
public sealed partial class MusicModule
{
    private VolumeBoost? _boost;
    public static bool BoostSupported => VolumeBoost.Supported;

    private void StartBoost()
    {
        _boost = Services.CreateBoost();
        _boost.Changed += BoostChanged; _boost.TurnedDown += BoostTurnedDown;
        _boost.Start();
    }

    private void StopBoost()
    {
        if (_boost == null) return;
        _boost.Changed -= BoostChanged; _boost.TurnedDown -= BoostTurnedDown; _boost.Dispose(); _boost = null;
    }

    private void BoostChanged() => _dispatcher?.BeginInvoke(() => { if (_started) Publish(); });
    // It stays off, even when the volume is back at 100 %.
    private void BoostTurnedDown(string deviceId) => _dispatcher?.BeginInvoke(() => { if (_started) SetBoostLevel(deviceId, 0); });

    // What the boost should do now. Called whenever something on the card may have changed.
    private void WantBoost()
    {
        if (_boost == null) return;
        var s = _tracker.State; // Never the demo.
        var outputs = Settings.Boost.Where(b => b.Value.On).ToDictionary(b => b.Key, b => MusicSettings.BoostGain(b.Value.Level));
        if (!_active || _switching || !BoostSupported || !Settings.AllowBoost || outputs.Count == 0 || s.Form == NowPlayingForm.Hidden || s.AppId.Length == 0) { _boost.Want(BoostWish.Nothing); return; }
        try { FindAudioApp(s.AppId + "\u001f" + s.Track.Title, s); }
        catch (Exception ex) when (ex is not OutOfMemoryException) { _audioApp = null; }
        _boost.Want(new(s.AppId, _audioApp, s.Form is NowPlayingForm.Playing or NowPlayingForm.Next, outputs));
    }

    private int BoostLevelFor(string deviceId) => Settings.Boost.TryGetValue(deviceId, out var boost) && boost.On ? (int)boost.Level : 0;

    // For the volume pill. Null: the volume ends at 100 %.
    private MusicBoost? CurrentBoost => IsDemo ? (_demoExpanded ? _demoBoost : null)
        : !BoostSupported || !Settings.AllowBoost || string.IsNullOrEmpty(_deviceId) ? null
        : new(BoostLevelFor(_deviceId), BoostLevelFor(_deviceId) > 0 ? _boost?.Status.Reason : null);

    // The bolt: off, or on at the level this output had last. It never touches the volume.
    public void ToggleBoost()
    {
        int last = IsDemo ? 2 : _deviceId != null && Settings.Boost.TryGetValue(_deviceId, out var boost) ? (int)boost.Level : (int)BoostLevel.Medium;
        if (CurrentBoost is { } now) ChangeBoost(now.Level > 0 ? 0 : last);
    }

    public void ChangeBoost(int level)
    {
        if (IsDemo) { if (_demoBoost != null) _demoBoost = new(Math.Clamp(level, 0, 3)); Publish(); return; }
        if (CurrentBoost != null && _volume is { Percent: >= 100 }) SetBoostLevel(_deviceId!, level);
    }

    private static void SetBoostLevel(string deviceId, int level)
    {
        level = Math.Clamp(level, 0, 3);
        var now = Settings.Boost.GetValueOrDefault(deviceId);
        if (level == 0 ? now is not { On: true } : now is { On: true } && (int)now.Level == level) return;
        SettingsService.Instance.UpdateMusic(m =>
        {
            if (!m.Boost.TryGetValue(deviceId, out var boost)) m.Boost[deviceId] = boost = new();
            boost.On = level > 0;
            if (level > 0) boost.Level = (BoostLevel)level;
        });
    }
}
