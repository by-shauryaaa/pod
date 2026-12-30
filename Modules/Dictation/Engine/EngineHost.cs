using System;
using System.Collections.Concurrent;
using System.IO;
using System.Runtime.CompilerServices;
using System.Runtime.InteropServices;
using System.Text;
using System.Threading;
using System.Threading.Tasks;

namespace AgyPet.Modules.Dictation.Engine;

// The hidden second copy of pod that holds the model. It ends when pod closes the pipe, crashes or is killed.
internal static class EngineHost
{
    private static volatile int _cancelled = -1, _running = -1;
    private static nint _model, _session;

    public static async Task<int> RunAsync()
    {
        using var input = Console.OpenStandardInput();
        using var output = Console.OpenStandardOutput();
        // Anything the runtime prints would corrupt the messages.
        Console.SetOut(TextWriter.Null);
        var work = new BlockingCollection<(EngineMessage Kind, int Id, byte[] Body)>();
        var worker = new Thread(() =>
        {
            foreach (var (kind, id, body) in work.GetConsumingEnumerable())
            {
                try
                {
                    if (kind == EngineMessage.Load) { Load(Encoding.UTF8.GetString(body)); EngineProtocol.Write(output, EngineMessage.Loaded, id, default); }
                    else EngineProtocol.Write(output, EngineMessage.Text, id, Encoding.UTF8.GetBytes(Transcribe(id, body)));
                }
                catch (Exception ex) { EngineProtocol.Write(output, EngineMessage.Failed, id, Encoding.UTF8.GetBytes(ex.Message)); }
            }
        }) { IsBackground = true, Name = "Dictation engine" };
        worker.Start();

        while (await EngineProtocol.ReadAsync(input).ConfigureAwait(false) is { } message)
        {
            if (message.Kind == EngineMessage.Cancel) _cancelled = message.Id; // Ids only go up: everything up to this one is unwanted.
            else work.Add(message);
        }
        return 0; // Pod has gone. Exiting frees the model, even in the middle of a sentence.
    }

    private static unsafe void Load(string path)
    {
        if (_session != 0) return;
        SpeechNative.CheckLayout();
        SpeechNative.transcribe_log_set(&Ignore, 0); // It could repeat what was said.
        SpeechNative.ModelLoadParams load;
        SpeechNative.transcribe_model_load_params_init(&load);
        load.Backend = SpeechNative.BackendCpu;
        SpeechNative.Require(SpeechNative.transcribe_model_load_file(path, &load, out _model), "Load model");
        SpeechNative.SessionParams session;
        SpeechNative.transcribe_session_params_init(&session);
        SpeechNative.Require(SpeechNative.transcribe_session_init(_model, &session, out _session), "Start session");
        SpeechNative.transcribe_set_abort_callback(_session, &ShouldStop, 0);
    }

    private static unsafe string Transcribe(int id, byte[] body)
    {
        if (_session == 0) throw new InvalidOperationException("No model loaded");
        if (id <= _cancelled) return "";
        _running = id;
        var pcm = MemoryMarshal.Cast<byte, float>(body.AsSpan());
        if (pcm.IsEmpty) return "";
        SpeechNative.RunParams run;
        SpeechNative.transcribe_run_params_init(&run);
        int status;
        // English only: a model that knows more languages would otherwise guess, and an accent can throw that off.
        fixed (byte* english = "en\0"u8)
        fixed (float* samples = pcm)
        {
            run.Language = english;
            status = SpeechNative.transcribe_run(_session, samples, pcm.Length, &run);
        }
        if (status == SpeechNative.Aborted) return "";
        SpeechNative.Require(status, "Transcribe");
        return SpeechNative.Text(SpeechNative.transcribe_full_text(_session));
    }

    [UnmanagedCallersOnly(CallConvs = [typeof(CallConvCdecl)])]
    private static byte ShouldStop(nint _) => (byte)(_running <= _cancelled ? 1 : 0);

    [UnmanagedCallersOnly(CallConvs = [typeof(CallConvCdecl)])]
    private static unsafe void Ignore(int level, byte* message, nint _) { }
}
