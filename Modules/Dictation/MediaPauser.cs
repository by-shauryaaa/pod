using System;
using System.Collections.Generic;
using System.Diagnostics;
using System.Linq;
using System.Threading.Tasks;

namespace AgyPet.Modules.Dictation;

public enum MediaNow { Playing, Paused, Other }

// Something that plays: an app, or a browser tab. Changed can come on any thread.
public interface IMediaPlayer : IDisposable
{
    MediaNow Now { get; }
    event Action? Changed;
    Task<bool> PauseAsync();
    Task<bool> PlayAsync();
}

public interface IMediaPlayers
{
    // Those playing now that can be paused.
    Task<IReadOnlyList<IMediaPlayer>> PlayingAsync();
}

// Pauses whatever is playing while you dictate, and afterwards plays only what it paused itself. If you press play or pause
// meanwhile, that player is yours again. Never waits for a player on the caller's thread, because apps can be slow to answer.
public sealed class MediaPauser(IMediaPlayers players)
{
    // Some apps say yes and pause a moment later, on a busy PC more than a second later. Stop waiting too soon and the music
    // stays paused for good.
    public TimeSpan SlowPause { get; init; } = TimeSpan.FromSeconds(8);

    private sealed class Held
    {
        private readonly TaskCompletionSource _paused = new(TaskCreationOptions.RunContinuationsAsynchronously);
        public IMediaPlayer Player { get; }
        public Task Paused => _paused.Task;
        public volatile bool Yours;

        public Held(IMediaPlayer player) { Player = player; player.Changed += Look; }

        public void Look()
        {
            var now = Player.Now;
            if (now == MediaNow.Paused) _paused.TrySetResult();
            else if (now == MediaNow.Playing && _paused.Task.IsCompleted) Yours = true;
        }

        public void Drop() { Player.Changed -= Look; Player.Dispose(); }
    }

    private readonly object _lock = new();
    private readonly List<Held> _held = new(); // only touched by the queued work, one at a time
    private Task _work = Task.CompletedTask;
    private volatile bool _quiet;

    // Everything asked for so far is done.
    public Task Settled { get { lock (_lock) return _work; } }

    public void SetQuiet(bool quiet)
    {
        lock (_lock)
        {
            if (_quiet == quiet) return;
            _quiet = quiet;
            _work = _work.ContinueWith(_ => quiet ? PauseAsync() : ResumeAsync(), TaskScheduler.Default).Unwrap();
        }
    }

    private async Task PauseAsync()
    {
        if (!_quiet) return; // over before it began
        foreach (var gone in _held.Where(h => h.Yours).ToList()) { gone.Drop(); _held.Remove(gone); }
        await Task.WhenAll((await Safely(players.PlayingAsync, [])).Select(async player =>
        {
            var held = new Held(player);
            if (await Safely(player.PauseAsync, false)) { held.Look(); lock (_held) _held.Add(held); }
            else held.Drop();
        }));
    }

    private async Task ResumeAsync()
    {
        if (_quiet) return; // dictating again already: stay quiet instead of playing for a moment
        await Task.WhenAll(_held.ToList().Select(async held =>
        {
            held.Look();
            for (var waited = Stopwatch.StartNew(); !held.Paused.IsCompleted && waited.Elapsed < SlowPause && !_quiet;)
                await Task.WhenAny(held.Paused, Task.Delay(50));
            if (_quiet) return; // still held, for when this next dictation ends
            if (!held.Yours && held.Player.Now == MediaNow.Paused) await Safely(held.Player.PlayAsync, false);
            held.Drop();
            lock (_held) _held.Remove(held);
        }));
    }

    // The app may have closed in the meantime.
    private static async Task<T> Safely<T>(Func<Task<T>> ask, T otherwise)
    {
        try { return await ask(); }
        catch (Exception ex) when (ex is not OutOfMemoryException) { return otherwise; }
    }
}
