using System;
using System.Collections.Generic;
using System.Diagnostics;
using System.IO;
using System.Linq;
using System.Runtime.InteropServices;
using System.Text;
using System.Threading;
using System.Threading.Tasks;

namespace AgyPet.Modules.Dictation.Engine;

// Pod's side of the engine process: starts it when needed, runs one recording again if it crashes, and closes it when unused.
internal sealed class EngineClient : ISpeechEngine, IDisposable
{
    private sealed class Running
    {
        public required Process Process;
        public required Stream Input;
        public readonly Dictionary<int, TaskCompletionSource<string>> Waiting = new();
        public Task Loaded = Task.CompletedTask;
        public bool Gone;
    }

    private readonly Func<string?> _modelPath;
    private readonly Func<ProcessStartInfo> _command;
    private readonly TimeSpan _unloadAfter;
    private readonly object _lock = new();
    private readonly Timer _idle;
    private Running? _running;
    private int _nextId, _busy;
    private bool _disposed;
    private volatile bool _keepLoaded;

    public EngineClient(Func<string?> modelPath, TimeSpan unloadAfter, Func<ProcessStartInfo>? command = null)
    {
        _modelPath = modelPath;
        _unloadAfter = unloadAfter;
        _command = command ?? (() => new ProcessStartInfo(Environment.ProcessPath!, EngineProtocol.Command));
        _idle = new Timer(_ => { lock (_lock) if (_busy == 0 && !_keepLoaded) Close(); });
    }

    // Loads the model now and never lets it go, so the first dictation is as quick as the next.
    public bool KeepLoaded
    {
        get => _keepLoaded;
        set
        {
            if (_keepLoaded == value) return;
            _keepLoaded = value;
            if (value) Prepare();
            else lock (_lock) RestartIdleTimer();
        }
    }

    public int? ProcessId { get { lock (_lock) return _running is { Gone: false } r ? r.Process.Id : null; } }

    public void Prepare() => Task.Run(() =>
    {
        try { lock (_lock) { Ensure(); RestartIdleTimer(); } }
        catch (Exception) { } // The transcription that follows reports it.
    });

    public async Task<string> TranscribeAsync(float[] pcm, CancellationToken ct)
    {
        lock (_lock) _busy++;
        try
        {
            // Off the caller's thread: starting a process and sending minutes of sound both take time.
            return await Task.Run(async () =>
            {
                try { return await OnceAsync(pcm, ct).ConfigureAwait(false); }
                catch (IOException) when (!ct.IsCancellationRequested) { return await OnceAsync(pcm, ct).ConfigureAwait(false); }
            }, ct);
        }
        finally { lock (_lock) { _busy--; RestartIdleTimer(); } }
    }

    private async Task<string> OnceAsync(float[] pcm, CancellationToken ct)
    {
        Running engine;
        Task loaded;
        lock (_lock) { engine = Ensure(); loaded = engine.Loaded; }
        await loaded.WaitAsync(ct).ConfigureAwait(false);
        int id;
        Task<string> answer;
        lock (_lock) (id, answer) = Send(engine, EngineMessage.Transcribe, MemoryMarshal.AsBytes(pcm.AsSpan()));
        using var cancel = ct.Register(() =>
        {
            lock (_lock)
            {
                if (engine.Waiting.Remove(id, out var waiting)) waiting.TrySetCanceled(ct);
                try { if (!engine.Gone) EngineProtocol.Write(engine.Input, EngineMessage.Cancel, id, default); } catch (IOException) { }
            }
        });
        return await answer.ConfigureAwait(false);
    }

    private Running Ensure()
    {
        ObjectDisposedException.ThrowIf(_disposed, this);
        if (_running is { Gone: false } current) return current;
        string model = _modelPath() ?? throw new FileNotFoundException("The dictation model isn't downloaded");
        var start = _command();
        start.UseShellExecute = false;
        start.CreateNoWindow = true;
        start.RedirectStandardInput = start.RedirectStandardOutput = true;
        var process = Process.Start(start) ?? throw new IOException("The engine didn't start");
        var engine = _running = new Running { Process = process, Input = process.StandardInput.BaseStream };
        _ = ListenAsync(engine, process.StandardOutput.BaseStream);
        engine.Loaded = Send(engine, EngineMessage.Load, Encoding.UTF8.GetBytes(model)).Answer;
        _ = engine.Loaded.ContinueWith(t => t.Exception, TaskContinuationOptions.OnlyOnFaulted); // seen by whoever waits for it, if anyone does
        return engine;
    }

    private (int Id, Task<string> Answer) Send(Running engine, EngineMessage kind, ReadOnlySpan<byte> body)
    {
        if (engine.Gone) throw new IOException("The engine stopped");
        int id = ++_nextId;
        var waiting = engine.Waiting[id] = new TaskCompletionSource<string>(TaskCreationOptions.RunContinuationsAsynchronously);
        try { EngineProtocol.Write(engine.Input, kind, id, body); }
        catch (Exception) { engine.Waiting.Remove(id); throw; }
        return (id, waiting.Task);
    }

    private async Task ListenAsync(Running engine, Stream output)
    {
        try
        {
            while (await EngineProtocol.ReadAsync(output).ConfigureAwait(false) is { } message)
            {
                TaskCompletionSource<string>? waiting;
                lock (_lock) engine.Waiting.Remove(message.Id, out waiting);
                if (message.Kind == EngineMessage.Failed) waiting?.TrySetException(new InvalidOperationException(Encoding.UTF8.GetString(message.Body)));
                else waiting?.TrySetResult(Encoding.UTF8.GetString(message.Body));
            }
        }
        catch (Exception ex) when (ex is IOException or InvalidDataException or ObjectDisposedException) { }
        lock (_lock) Drop(engine);
    }

    private void RestartIdleTimer()
    {
        if (!_disposed) _idle.Change(_busy == 0 && !_keepLoaded && _running != null ? _unloadAfter : Timeout.InfiniteTimeSpan, Timeout.InfiniteTimeSpan);
    }

    private void Close() { if (_running is { } engine) Drop(engine); }

    // Only ever ends the process this client started.
    private void Drop(Running engine)
    {
        if (engine.Gone) return;
        engine.Gone = true;
        if (_running == engine) _running = null;
        try { engine.Process.Kill(); } catch (Exception ex) when (ex is InvalidOperationException or System.ComponentModel.Win32Exception) { }
        engine.Process.Dispose();
        foreach (var waiting in engine.Waiting.Values.ToList()) waiting.TrySetException(new IOException("The engine stopped"));
        engine.Waiting.Clear();
    }

    public void Dispose()
    {
        lock (_lock) { if (_disposed) return; _disposed = true; Close(); }
        _idle.Dispose();
    }
}
