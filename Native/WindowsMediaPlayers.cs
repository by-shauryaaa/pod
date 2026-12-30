using System;
using System.Collections.Generic;
using System.Linq;
using System.Threading.Tasks;
using AgyPet.Modules.Dictation;
using Windows.Media.Control;
using Session = Windows.Media.Control.GlobalSystemMediaTransportControlsSession;
using Status = Windows.Media.Control.GlobalSystemMediaTransportControlsSessionPlaybackStatus;

namespace AgyPet.Native;

// What the media keys control: every app and browser tab that tells Windows it plays something. Separate from the Music mod's
// source, which also reads titles and pictures and belongs to a mod that may be off.
public sealed class WindowsMediaPlayers : IMediaPlayers
{
    private static readonly TimeSpan Patience = TimeSpan.FromSeconds(2);
    private readonly Task<GlobalSystemMediaTransportControlsSessionManager> _manager = Task.Run(async () => await GlobalSystemMediaTransportControlsSessionManager.RequestAsync());

    // Tests only touch the players they started.
    internal Func<string, bool> Mine { get; init; } = _ => true;

    public async Task<IReadOnlyList<IMediaPlayer>> PlayingAsync() => (await _manager.WaitAsync(Patience)).GetSessions()
        .Where(s => Mine(s.SourceAppUserModelId) && s.GetPlaybackInfo() is { PlaybackStatus: Status.Playing, Controls.IsPauseEnabled: true })
        .Select(s => new Player(s)).ToList();

    private sealed class Player : IMediaPlayer
    {
        private readonly Session _session;
        public event Action? Changed;

        public Player(Session session) { _session = session; _session.PlaybackInfoChanged += OnChanged; }

        public MediaNow Now
        {
            get
            {
                try { return _session.GetPlaybackInfo()?.PlaybackStatus switch { Status.Playing => MediaNow.Playing, Status.Paused => MediaNow.Paused, _ => MediaNow.Other }; }
                catch (Exception ex) when (ex is not OutOfMemoryException) { return MediaNow.Other; } // closed
            }
        }

        public Task<bool> PauseAsync() => _session.TryPauseAsync().AsTask().WaitAsync(Patience);
        public Task<bool> PlayAsync() => _session.TryPlayAsync().AsTask().WaitAsync(Patience);
        private void OnChanged(Session sender, PlaybackInfoChangedEventArgs e) => Changed?.Invoke();

        public void Dispose()
        {
            try { _session.PlaybackInfoChanged -= OnChanged; }
            catch (Exception ex) when (ex is not OutOfMemoryException) { }
        }
    }
}
