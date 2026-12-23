using System;
using System.IO;
using System.Linq;

namespace AgyPet.Modules.Dictation;

public sealed record SpeechModel(string Id, string Name, string FileName, long FileSize, string SharedFolder);

// Where the speech models live. Downloading comes with the settings page; until then a copy another app already fetched will do.
public static class ModelStore
{
    // Quick, but skips whole phrases when speech is relaxed.
    public static readonly SpeechModel Parakeet = new("parakeet", "Parakeet", "parakeet-tdt-0.6b-v2-Q8_0.gguf", 729_574_912, "models--handy-computer--parakeet-tdt-0.6b-v2-gguf");
    public static readonly SpeechModel Cohere = new("cohere", "Cohere Nano", "cohere-transcribe-2.0-nano-Q8_0.gguf", 527_797_280, "models--handy-computer--cohere-transcribe-2.0-nano-gguf");
    public static readonly SpeechModel[] All = [Parakeet, Cohere];

    public static string Folder { get; } = Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.LocalApplicationData), "agPod", "models");

    public static SpeechModel Get(string? id) => All.FirstOrDefault(m => m.Id == id) ?? Parakeet;

    public static string? Find(SpeechModel model)
    {
        try
        {
            string own = Path.Combine(Folder, model.FileName);
            if (IsComplete(own, model)) return own;
            string shared = Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.UserProfile), ".cache", "huggingface", "hub", model.SharedFolder, "snapshots");
            return Directory.Exists(shared) ? Directory.EnumerateDirectories(shared).Select(d => Path.Combine(d, model.FileName)).FirstOrDefault(p => IsComplete(p, model)) : null;
        }
        catch (Exception ex) when (ex is IOException or UnauthorizedAccessException) { return null; }
    }

    // Opened rather than asked for its size: a shared copy can be a link, and a link's own size is zero.
    private static bool IsComplete(string path, SpeechModel model)
    {
        if (!File.Exists(path)) return false;
        using var file = File.OpenRead(path);
        return file.Length == model.FileSize;
    }
}
