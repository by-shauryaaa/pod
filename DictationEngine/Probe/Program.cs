using System.Diagnostics;
using System.Runtime.CompilerServices;
using System.Runtime.InteropServices;
using System.Text;
using AgyPet.Modules.Dictation.Engine;
using DictationProbe;

// DictationProbe version
// DictationProbe mic
// DictationProbe mic-setups
// DictationProbe mic-others
// DictationProbe mic-again
// DictationProbe mic-repeat <model.gguf>
// DictationProbe read <model.gguf> <folder for the recordings>
// DictationProbe run <model.gguf> [--threads n] [--repeat n] [--words "NuGet;WPF"] <16 kHz mono wav>...
try
{
    if (args is ["version"]) { SpeechNative.CheckLayout(); Console.WriteLine($"Engine {SpeechNative.Text(SpeechNative.transcribe_version())} on {RuntimeInformation.ProcessArchitecture}, layouts match"); return 0; }
    if (args is ["mic"]) { MicTiming.Run(4); return 0; }
    if (args is ["mic-setups"]) { MicCompare.Measure(); return 0; }
    if (args is ["mic-again"]) { MicCompare.Again(); return 0; }
    if (args is ["mic-others"]) { MicCompare.Others(); return 0; }
    if (args is ["mic-repeat", _]) { MicCompare.Repeat(6, () => Probe.Load(args[1])); return 0; }
    if (args is ["read", _, _]) { Probe.Read(args[1], args[2]); return 0; }
    if (args is ["run", _, _, ..]) { Probe.Run(args[1], args[2..]); return 0; }
    Console.Error.WriteLine("Use: version | mic | mic-setups | read <model> <folder> | run <model> [--threads n] [--repeat n] [--words \"a;b\"] <wav>...");
    return 2;
}
catch (Exception ex) { Console.Error.WriteLine(ex.Message); return 1; }

internal static unsafe class Probe
{
    [UnmanagedCallersOnly(CallConvs = [typeof(CallConvCdecl)])]
    private static void Log(int level, byte* message, nint _) { if (level is 2 or 3) Console.Error.Write(Marshal.PtrToStringUTF8((nint)message)); }

    public static nint Load(string modelPath)
    {
        SpeechNative.CheckLayout();
        SpeechNative.transcribe_log_set(&Log, 0);
        SpeechNative.ModelLoadParams load;
        SpeechNative.transcribe_model_load_params_init(&load);
        load.Backend = SpeechNative.BackendCpu;
        SpeechNative.Require(SpeechNative.transcribe_model_load_file(modelPath, &load, out nint model), "Load");
        SpeechNative.SessionParams sessionParams;
        SpeechNative.transcribe_session_params_init(&sessionParams);
        SpeechNative.Require(SpeechNative.transcribe_session_init(model, &sessionParams, out nint session), "Session");
        return session;
    }

    public static void Read(string modelPath, string folder)
    {
        nint session = Load(modelPath);
        MicCompare.Read(pcm => Transcribe(session, pcm, []), folder);
    }

    public static void Run(string modelPath, string[] rest)
    {
        int threads = 0, repeat = 3;
        string[] words = [];
        var files = new List<string>();
        for (int i = 0; i < rest.Length; i++)
        {
            if (rest[i] == "--threads") threads = int.Parse(rest[++i]);
            else if (rest[i] == "--repeat") repeat = int.Parse(rest[++i]);
            else if (rest[i] == "--words") words = rest[++i].Split(';', StringSplitOptions.RemoveEmptyEntries | StringSplitOptions.TrimEntries);
            else files.Add(rest[i]);
        }

        SpeechNative.CheckLayout();
        SpeechNative.transcribe_log_set(&Log, 0);
        var clock = Stopwatch.StartNew();
        SpeechNative.ModelLoadParams load;
        SpeechNative.transcribe_model_load_params_init(&load);
        load.Backend = SpeechNative.BackendCpu;
        SpeechNative.Require(SpeechNative.transcribe_model_load_file(modelPath, &load, out nint model), "Load");
        SpeechNative.SessionParams sessionParams;
        SpeechNative.transcribe_session_params_init(&sessionParams);
        sessionParams.Threads = threads;
        SpeechNative.Require(SpeechNative.transcribe_session_init(model, &sessionParams, out nint session), "Session");
        Console.WriteLine($"load {clock.ElapsedMilliseconds} ms, {SpeechNative.Text(SpeechNative.transcribe_model_backend(model))}, word list supported: {SpeechNative.transcribe_model_supports(model, SpeechNative.FeatureVocabulary)}, {Memory()}");

        foreach (string file in files)
        {
            float[] pcm = ReadWav(file);
            var times = new List<double>();
            string text = "";
            SpeechNative.Timings t = default;
            for (int r = 0; r < repeat; r++)
            {
                clock.Restart();
                text = Transcribe(session, pcm, words);
                times.Add(clock.Elapsed.TotalMilliseconds);
                SpeechNative.transcribe_timings_init(&t);
                SpeechNative.transcribe_get_timings(session, &t);
            }
            Console.WriteLine($"{Path.GetFileName(file)}  {pcm.Length / 16000.0:F1} s  first {times[0]:F0} ms, best {times.Min():F0} ms, worst {times.Max():F0} ms  (last: encode {t.EncodeMs:F0}, decode {t.DecodeMs:F0})");
            Console.WriteLine($"  {text.Trim()}");
        }
        Console.WriteLine(Memory());
        SpeechNative.transcribe_session_free(session);
        SpeechNative.transcribe_model_free(model);
    }

    private static string Transcribe(nint session, float[] pcm, string[] words)
    {
        SpeechNative.RunParams run;
        SpeechNative.transcribe_run_params_init(&run);
        var pointers = words.Select(Marshal.StringToCoTaskMemUTF8).ToArray();
        try
        {
            fixed (float* samples = pcm)
            fixed (nint* list = pointers)
            {
                run.Vocabulary = (byte**)list;
                run.VocabularyCount = pointers.Length;
                SpeechNative.Require(SpeechNative.transcribe_run(session, samples, pcm.Length, &run), "Transcribe");
            }
        }
        finally { foreach (nint p in pointers) Marshal.FreeCoTaskMem(p); }
        return SpeechNative.Text(SpeechNative.transcribe_full_text(session));
    }

    private static string Memory()
    {
        using var p = Process.GetCurrentProcess();
        return $"memory {p.WorkingSet64 >> 20} MB in use, {p.PrivateMemorySize64 >> 20} MB private, {p.PeakWorkingSet64 >> 20} MB peak";
    }

    private static float[] ReadWav(string path)
    {
        using var reader = new BinaryReader(File.OpenRead(path));
        if (Encoding.ASCII.GetString(reader.ReadBytes(4)) != "RIFF") throw new InvalidDataException($"{path} isn't a WAV file");
        reader.ReadInt32(); reader.ReadInt32();
        ushort tag = 0, channels = 0, bits = 0; uint rate = 0;
        while (reader.BaseStream.Position < reader.BaseStream.Length)
        {
            string id = Encoding.ASCII.GetString(reader.ReadBytes(4));
            int size = reader.ReadInt32();
            if (id == "fmt ")
            {
                long end = reader.BaseStream.Position + size;
                tag = reader.ReadUInt16(); channels = reader.ReadUInt16(); rate = reader.ReadUInt32(); reader.ReadBytes(6); bits = reader.ReadUInt16();
                reader.BaseStream.Position = end;
            }
            else if (id == "data")
            {
                if (rate != 16000 || channels != 1 || !(tag == 1 && bits == 16 || tag == 3 && bits == 32))
                    throw new InvalidDataException($"{path}: need 16 kHz mono, 16-bit or float (got {rate} Hz, {channels} ch, {bits}-bit)");
                byte[] data = reader.ReadBytes(size);
                if (bits == 32) return MemoryMarshal.Cast<byte, float>(data).ToArray();
                var shorts = MemoryMarshal.Cast<byte, short>(data);
                var pcm = new float[shorts.Length];
                for (int i = 0; i < pcm.Length; i++) pcm[i] = shorts[i] / 32768f;
                return pcm;
            }
            else reader.BaseStream.Position += size + (size & 1);
        }
        throw new InvalidDataException($"{path} has no sound in it");
    }
}
