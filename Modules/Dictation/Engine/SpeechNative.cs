using System;
using System.Runtime.InteropServices;

namespace AgyPet.Modules.Dictation.Engine;

// The few transcribe.cpp 0.6.0 functions pod needs. Struct layouts are checked against the DLL before use.
internal static unsafe partial class SpeechNative
{
    private const string Dll = "pod-speech";
    public const int Ok = 0, Aborted = 13, BackendCpu = 1, FeatureVocabulary = 7;

    // What the engine is built for (.github/workflows/dictation-engine.yml). On anything older it would crash at once.
    public static bool CanRun => RuntimeInformation.ProcessArchitecture switch
    {
        Architecture.X64 => System.Runtime.Intrinsics.X86.Avx2.IsSupported && System.Runtime.Intrinsics.X86.Fma.IsSupported && System.Runtime.Intrinsics.X86.Bmi2.IsSupported,
        Architecture.Arm64 => System.Runtime.Intrinsics.Arm.Dp.IsSupported,
        _ => false
    };

    [StructLayout(LayoutKind.Sequential)]
    public struct ModelLoadParams { public ulong Size; public int Backend; public nint Device; public byte NoMmap, MetadataOnly; }

    [StructLayout(LayoutKind.Sequential)]
    public struct SessionParams { public ulong Size; public int Threads, KvType, ContextSize; }

    [StructLayout(LayoutKind.Sequential)]
    public struct RunParams
    {
        public ulong Size;
        public int Task, Timestamps, Punctuation, NumberFormatting, Diarize;
        public byte* Language, TargetLanguage;
        public byte KeepSpecialTags;
        public nint Family;
        public int SpecDrafts;
        public byte** Vocabulary;
        public int VocabularyCount;
        public byte* Prompt, Prefix;
        public int TranscriptStyle;
    }

    [StructLayout(LayoutKind.Sequential)]
    public struct Timings { public ulong Size; public float LoadMs, MelMs, EncodeMs, DecodeMs; }

    [LibraryImport(Dll)] public static partial nint transcribe_version();
    [LibraryImport(Dll)] public static partial nint transcribe_status_string(int status);
    [LibraryImport(Dll)] public static partial nuint transcribe_abi_struct_size(int which);
    [LibraryImport(Dll)] public static partial void transcribe_log_set(delegate* unmanaged[Cdecl]<int, byte*, nint, void> callback, nint userData);
    [LibraryImport(Dll)] public static partial void transcribe_model_load_params_init(ModelLoadParams* p);
    [LibraryImport(Dll, StringMarshalling = StringMarshalling.Utf8)] public static partial int transcribe_model_load_file(string path, ModelLoadParams* p, out nint model);
    [LibraryImport(Dll)] public static partial void transcribe_model_free(nint model);
    [LibraryImport(Dll)] [return: MarshalAs(UnmanagedType.U1)] public static partial bool transcribe_model_supports(nint model, int feature);
    [LibraryImport(Dll)] public static partial nint transcribe_model_backend(nint model);
    [LibraryImport(Dll)] public static partial void transcribe_session_params_init(SessionParams* p);
    [LibraryImport(Dll)] public static partial int transcribe_session_init(nint model, SessionParams* p, out nint session);
    [LibraryImport(Dll)] public static partial void transcribe_session_free(nint session);
    [LibraryImport(Dll)] public static partial void transcribe_run_params_init(RunParams* p);
    [LibraryImport(Dll)] public static partial int transcribe_run(nint session, float* pcm, int samples, RunParams* p);
    [LibraryImport(Dll)] public static partial void transcribe_set_abort_callback(nint session, delegate* unmanaged[Cdecl]<nint, byte> callback, nint userData);
    [LibraryImport(Dll)] public static partial nint transcribe_full_text(nint session);
    [LibraryImport(Dll)] public static partial void transcribe_timings_init(Timings* t);
    [LibraryImport(Dll)] public static partial int transcribe_get_timings(nint session, Timings* t);

    public static string Text(nint utf8) => Marshal.PtrToStringUTF8(utf8) ?? "";

    public static void CheckLayout()
    {
        string version = Text(transcribe_version());
        if (version != "0.6.0") throw new InvalidOperationException($"Engine is {version}, expected 0.6.0");
        Check(0, sizeof(ModelLoadParams)); Check(1, sizeof(SessionParams)); Check(2, sizeof(RunParams)); Check(5, sizeof(Timings));
        static void Check(int which, int ours)
        {
            int theirs = (int)transcribe_abi_struct_size(which);
            if (theirs != ours) throw new InvalidOperationException($"Struct {which} is {theirs} bytes in the engine and {ours} here");
        }
    }

    public static void Require(int status, string what)
    {
        if (status != Ok) throw new InvalidOperationException($"{what}: {Text(transcribe_status_string(status))}");
    }
}
