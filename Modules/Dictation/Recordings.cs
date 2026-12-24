using System;
using System.IO;
using System.Linq;
using System.Text;
using AgyPet.Utils;

namespace AgyPet.Modules.Dictation;

// The last few dictations as sound and text, to find out why one was misheard. Only while "Keep recent recordings" is on
// (Developer mode, off by default); switching it off deletes them. They never leave this PC.
public static class Recordings
{
    public const int Most = 5;
    private static readonly object Turn = new();
    private static bool _on;

    public static string Folder => Path.Combine(AppDataStore.LocalDir, "recordings");

    public static void SetOn(bool on)
    {
        lock (Turn)
        {
            _on = on;
            if (!on) DeleteAll();
        }
    }

    // Writes files, so not on the UI thread.
    public static void Save(DictationResult result, string model, bool pasted, DateTime at)
    {
        if (result.Sound is not { Length: > 0 } sound) return;
        lock (Turn)
        {
            if (!_on) return; // switched off since
            try
            {
                Directory.CreateDirectory(Folder);
                string name = Path.Combine(Folder, at.ToString("yyyy-MM-dd HH.mm.ss.fff"));
                WriteWav(name + ".wav", sound);
                File.WriteAllText(name + ".txt", $"{result.Text}\n\nModel: {model}\nSpoken: {result.Spoken.TotalSeconds:F1} s, ready after {result.Waited.TotalSeconds:F2} s\n" +
                    $"Voice: {result.Clarity:F1}x louder than the background\nPasted: {(pasted ? "yes" : "no")}\n" +
                    string.Concat((result.Parts ?? []).Select((p, i) => $"Part {i + 1}: {p.Trim()}\n")));
                foreach (string old in Directory.GetFiles(Folder, "*.wav").OrderByDescending(f => f, StringComparer.Ordinal).Skip(Most))
                {
                    File.Delete(old);
                    File.Delete(Path.ChangeExtension(old, ".txt"));
                }
            }
            catch (Exception ex) when (ex is IOException or UnauthorizedAccessException) { }
        }
    }

    // Only what Save writes, in case something else was put in the folder.
    public static void DeleteAll()
    {
        lock (Turn)
        {
            if (!Directory.Exists(Folder)) return;
            foreach (string wav in Directory.GetFiles(Folder, "*.wav"))
                foreach (string file in new[] { wav, Path.ChangeExtension(wav, ".txt") })
                    try { File.Delete(file); }
                    catch (Exception ex) when (ex is IOException or UnauthorizedAccessException) { }
            try { if (!Directory.EnumerateFileSystemEntries(Folder).Any()) Directory.Delete(Folder); }
            catch (Exception ex) when (ex is IOException or UnauthorizedAccessException) { }
        }
    }

    // As the model got it: 16 kHz, one channel, 32-bit.
    private static void WriteWav(string path, float[] sound)
    {
        using var w = new BinaryWriter(File.Create(path));
        int bytes = sound.Length * 4;
        w.Write(Encoding.ASCII.GetBytes("RIFF")); w.Write(36 + bytes); w.Write(Encoding.ASCII.GetBytes("WAVEfmt ")); w.Write(16);
        w.Write((short)3); w.Write((short)1); w.Write(SpeechGate.SampleRate); w.Write(SpeechGate.SampleRate * 4); w.Write((short)4); w.Write((short)32);
        w.Write(Encoding.ASCII.GetBytes("data")); w.Write(bytes);
        var data = new byte[bytes];
        Buffer.BlockCopy(sound, 0, data, 0, bytes);
        w.Write(data);
    }
}
