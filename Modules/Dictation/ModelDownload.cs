using System;
using System.IO;
using System.Net;
using System.Net.Http;
using System.Net.Http.Headers;
using System.Security.Cryptography;
using System.Threading;
using System.Threading.Tasks;

namespace AgyPet.Modules.Dictation;

public enum ModelState { Missing, Downloading, Checking, Ready }
public enum DownloadProblem { None, NoInternet, NotEnoughSpace, Damaged, Unavailable, CannotSave, OldProcessor }

// Fetches one speech model: only when asked, carrying on where it stopped, and never putting a file in place that doesn't
// match its checksum. The only internet use of dictation. Everything is called and raised on the thread that created it.
public sealed class ModelDownload
{
    // Left free on the drive once the model is on it.
    private const long Spare = 200_000_000;
    public static long SpaceNeeded(long missing) => missing + Spare;
    private static readonly HttpClient Shared = new(new SocketsHttpHandler { ConnectTimeout = TimeSpan.FromSeconds(15) }) { Timeout = Timeout.InfiniteTimeSpan };

    private readonly Action<Action> _post;
    private readonly HttpClient _http;
    private readonly Uri _from;
    private CancellationTokenSource? _stop;
    private Task _running = Task.CompletedTask;
    private long _reported;

    // post runs an action on the thread that wants the events.
    public ModelDownload(SpeechModel model, Action<Action> post, HttpClient? http = null, Uri? from = null)
    {
        (Model, _post, _http, _from) = (model, post, http ?? Shared, from ?? model.Address);
        Refresh();
    }

    // Replaced by tests.
    internal static Func<bool> CanRun { get; set; } = () => Engine.SpeechNative.CanRun;
    internal Func<string, long> FreeSpace { get; init; } = folder => new DriveInfo(Path.GetPathRoot(Path.GetFullPath(folder))!).AvailableFreeSpace;
    internal TimeSpan Silence { get; init; } = TimeSpan.FromSeconds(30); // nothing arrived for this long: the connection is gone
    internal TimeSpan RetryAfter { get; init; } = TimeSpan.FromSeconds(2);

    public SpeechModel Model { get; }
    public ModelState State { get; private set; }
    public DownloadProblem Problem { get; private set; }
    // Saved so far. Also after it stopped, because that part is kept.
    public long Saved { get; private set; }
    public int Percent => (int)(Saved * 100 / Model.FileSize);
    // The model on this PC is pod's own, not one another app keeps.
    public bool IsOwn { get; private set; }
    public long FreeBytes { get; private set; }
    // Bytes per second lately, 0 until it's known.
    public double Speed { get; private set; }

    public event Action? Changed;

    private string Target => ModelStore.OwnPath(Model);
    private string Partial => Target + ".part";

    // Looks at the disk again: the other app may have deleted its copy.
    public void Refresh()
    {
        if (_stop != null) return;
        string? found = ModelStore.Find(Model);
        IsOwn = found == Target;
        State = found != null ? ModelState.Ready : ModelState.Missing;
        try { Saved = found != null ? Model.FileSize : File.Exists(Partial) ? Math.Min(new FileInfo(Partial).Length, Model.FileSize) : 0; }
        catch (Exception ex) when (ex is IOException or UnauthorizedAccessException) { Saved = 0; }
        if (found != null) Problem = DownloadProblem.None;
        // Nothing to dictate with here, so don't fetch half a gigabyte for it either.
        if (!CanRun()) (State, Problem, Saved) = (ModelState.Missing, DownloadProblem.OldProcessor, found == null || IsOwn ? Saved : 0);
    }

    public void Start()
    {
        if (_stop != null || State == ModelState.Ready || !CanRun()) return;
        var stop = _stop = new CancellationTokenSource();
        (Problem, State, Speed) = (DownloadProblem.None, ModelState.Downloading, 0);
        var before = _running;
        _running = Task.Run(async () =>
        {
            await before.ConfigureAwait(false);
            var problem = await FetchAsync(stop.Token).ConfigureAwait(false);
            _post(() =>
            {
                if (_stop != stop) return; // stopped meanwhile
                _stop = null;
                Problem = problem;
                Refresh();
                Changed?.Invoke();
            });
        });
        Changed?.Invoke();
    }

    // Keeps what arrived, so starting again carries on.
    public void Stop()
    {
        if (_stop == null) return;
        _stop.Cancel();
        _stop = null;
        State = ModelState.Missing;
        Changed?.Invoke();
    }

    // Finished or not. The engine has to let go of the model first. Another app's copy stays.
    public async Task<bool> DeleteAsync()
    {
        Stop();
        await _running;
        bool deleted = await ModelStore.DeleteAsync(Target, Partial);
        Problem = DownloadProblem.None;
        Refresh();
        Changed?.Invoke();
        return deleted;
    }

    private void Report(CancellationToken ct, long saved, double speed, ModelState state) => _post(() =>
    {
        if (ct.IsCancellationRequested) return;
        (Saved, Speed, State) = (saved, speed, state);
        Changed?.Invoke();
    });

    private async Task<DownloadProblem> FetchAsync(CancellationToken ct)
    {
        try
        {
            Directory.CreateDirectory(ModelStore.Folder);
            // A connection that keeps dropping is fine as long as each try brings something.
            for (int empty = 0; ;)
            {
                long before = PartialSize();
                if (before > Model.FileSize) { File.Delete(Partial); before = 0; }
                if (before == Model.FileSize) break;
                long free = FreeSpace(ModelStore.Folder);
                if (free < SpaceNeeded(Model.FileSize - before)) { _post(() => FreeBytes = free); return DownloadProblem.NotEnoughSpace; }
                try { await ReceiveAsync(before, ct).ConfigureAwait(false); }
                catch (HttpRequestException ex) when (ex.StatusCode is { } code && (int)code < 500 && code is not (HttpStatusCode.RequestTimeout or HttpStatusCode.TooManyRequests)) { return DownloadProblem.Unavailable; }
                catch (Exception ex) when (!ct.IsCancellationRequested && (ex is HttpRequestException or OperationCanceledException || ex is IOException && !IsDiskFull(ex) && ex is not SaveException))
                {
                    empty = PartialSize() > before ? 0 : empty + 1;
                    if (empty == 2) return ex is HttpRequestException { StatusCode: not null } ? DownloadProblem.Unavailable : DownloadProblem.NoInternet;
                    await Task.Delay(RetryAfter, ct).ConfigureAwait(false);
                }
            }
            Report(ct, Model.FileSize, 0, ModelState.Checking);
            string hash;
            await using (var file = new FileStream(Partial, FileMode.Open, FileAccess.Read, FileShare.Read, 1 << 20, FileOptions.Asynchronous | FileOptions.SequentialScan))
                hash = Convert.ToHexStringLower(await SHA256.HashDataAsync(file, ct).ConfigureAwait(false));
            if (hash != Model.Sha256) { File.Delete(Partial); return DownloadProblem.Damaged; }
            File.Move(Partial, Target, overwrite: true);
            return DownloadProblem.None;
        }
        catch (OperationCanceledException) { return DownloadProblem.None; }
        catch (Exception ex) when (IsDiskFull(ex) || ex.InnerException is { } inner && IsDiskFull(inner))
        {
            long free = 0;
            try { free = FreeSpace(ModelStore.Folder); } catch (Exception e) when (e is IOException or UnauthorizedAccessException) { }
            _post(() => FreeBytes = free);
            return DownloadProblem.NotEnoughSpace;
        }
        catch (Exception ex) when (ex is IOException or UnauthorizedAccessException) { return DownloadProblem.CannotSave; }
    }

    // The disk said no, as opposed to the network, which also reports trouble as an IOException.
    private sealed class SaveException(Exception inner) : IOException(inner.Message, inner);

    private long PartialSize() => File.Exists(Partial) ? new FileInfo(Partial).Length : 0;

    private async Task ReceiveAsync(long from, CancellationToken ct)
    {
        using var silence = CancellationTokenSource.CreateLinkedTokenSource(ct);
        silence.CancelAfter(Silence);
        using var request = new HttpRequestMessage(HttpMethod.Get, _from);
        if (from > 0) request.Headers.Range = new RangeHeaderValue(from, null);
        using var response = await _http.SendAsync(request, HttpCompletionOption.ResponseHeadersRead, silence.Token).ConfigureAwait(false);
        response.EnsureSuccessStatusCode();
        // A server that can't carry on sends everything again.
        bool carriesOn = response.StatusCode == HttpStatusCode.PartialContent && response.Content.Headers.ContentRange?.From == from;
        if (!carriesOn) from = 0;
        // A sign-in page or an error page instead of the model.
        long? total = carriesOn ? response.Content.Headers.ContentRange!.Length : response.Content.Headers.ContentLength;
        if (total != Model.FileSize) throw new HttpRequestException("Not the model", null, HttpStatusCode.NotFound);
        await using var body = await response.Content.ReadAsStreamAsync(silence.Token).ConfigureAwait(false);
        FileStream file;
        try { file = new FileStream(Partial, from > 0 ? FileMode.Append : FileMode.Create, FileAccess.Write, FileShare.Read, 1 << 20, FileOptions.Asynchronous); }
        catch (Exception ex) when (ex is IOException or UnauthorizedAccessException) { throw new SaveException(ex); }
        try
        {
            var buffer = new byte[1 << 17];
            long saved = from, speedFrom = from;
            var clock = System.Diagnostics.Stopwatch.StartNew();
            double speed = 0;
            while (saved < Model.FileSize)
            {
                silence.CancelAfter(Silence);
                int read = await body.ReadAsync(buffer, silence.Token).ConfigureAwait(false);
                if (read == 0) break;
                try { await file.WriteAsync(buffer.AsMemory(0, read), ct).ConfigureAwait(false); }
                catch (IOException ex) { throw new SaveException(ex); }
                saved += read;
                if (clock.Elapsed.TotalSeconds >= 1)
                {
                    double now = (saved - speedFrom) / clock.Elapsed.TotalSeconds;
                    speed = speed == 0 ? now : speed * 0.8 + now * 0.2;
                    speedFrom = saved;
                    clock.Restart();
                }
                if (Environment.TickCount64 - Interlocked.Read(ref _reported) < 200) continue;
                Interlocked.Exchange(ref _reported, Environment.TickCount64);
                Report(ct, Math.Min(saved, Model.FileSize), speed, ModelState.Downloading);
            }
            if (saved < Model.FileSize && !ct.IsCancellationRequested) throw new IOException("The connection closed early");
        }
        finally
        {
            try { await file.DisposeAsync().ConfigureAwait(false); }
            catch (IOException ex) { throw new SaveException(ex); }
        }
    }

    private static bool IsDiskFull(Exception ex) => ex is SaveException { InnerException: { } inner } ? IsDiskFull(inner) : (ex.HResult & 0xFFFF) is 0x70 or 0x27;
}
