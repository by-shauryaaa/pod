using System.ComponentModel;
using System.Diagnostics;
using System.Globalization;
using System.IO;

namespace AgyPet.Boost;

// The app a boost is for: the process that makes its sound, and the output it plays on.
internal readonly record struct BoostTarget(uint ProcessId, string DeviceId);

internal interface IBoostRun
{
    float Gain { set; }
    bool Ended { get; }
    BoostEnd? End { get; } // Null while it runs, and if it crashed.
    void Stop();
}

// One helper process, from pod's side.
internal sealed class BoostRun : IBoostRun
{
    private readonly Process _process;
    private readonly ManualResetEventSlim _on = new();
    private volatile string? _last;
    private volatile string? _stats;

    public BoostRun(string program, BoostTarget target, float gain, string directory, float? ceiling = null)
    {
        var start = new ProcessStartInfo(program) { UseShellExecute = false, CreateNoWindow = true, RedirectStandardInput = true, RedirectStandardOutput = true };
        foreach (string part in new[] { "boost", target.ProcessId.ToString(CultureInfo.InvariantCulture), target.DeviceId, Text(gain), directory }) start.ArgumentList.Add(part);
        if (ceiling is { } c) start.ArgumentList.Add(Text(c));
        _process = Process.Start(start) ?? throw new InvalidOperationException("The boost helper didn't start");
        _process.OutputDataReceived += (_, e) =>
        {
            if (e.Data == null) return;
            if (e.Data == "on") _on.Set(); else if (e.Data.StartsWith("stats ")) _stats = e.Data; else _last = e.Data;
        };
        _process.BeginOutputReadLine();
    }

    private static string Text(float value) => value.ToString(CultureInfo.InvariantCulture);

    public int ProcessId => _process.Id;
    public bool WaitUntilOn(int milliseconds) => _on.Wait(milliseconds);
    public bool Ended => _process.HasExited;
    public float Gain { set => Send("gain " + Text(value)); }
    public string? Message => _last;

    public BoostEnd? End
    {
        get
        {
            if (!_process.HasExited) return null;
            _process.WaitForExit(); // Until the last line has been read too.
            string[] words = _last?.Split(' ') ?? [];
            return words.Length > 1 && words[0] == "end" && Enum.TryParse(words[1], out BoostEnd end) ? end : null;
        }
    }

    // Closing its input asks the helper to fade out and put the volume back.
    public void Stop()
    {
        try { _process.StandardInput.Close(); } catch (Exception ex) when (ex is IOException or InvalidOperationException) { }
        if (!_process.WaitForExit(4000)) Kill();
        _process.WaitForExit();
    }

    public void Kill() { try { _process.Kill(); } catch (Exception ex) when (ex is InvalidOperationException or Win32Exception) { } }

    public string? Stats()
    {
        _stats = null; Send("stats");
        for (int i = 0; i < 100 && _stats == null; i++) Thread.Sleep(10);
        return _stats;
    }

    private void Send(string line)
    {
        try { _process.StandardInput.WriteLine(line); _process.StandardInput.Flush(); }
        catch (Exception ex) when (ex is IOException or InvalidOperationException) { } // It just ended.
    }
}
