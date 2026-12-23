using System;
using System.IO;
using System.Linq;

namespace AgyPet.Modules.Dictation;

// Where the speech model lives. Downloading comes with the settings page; until then a copy another app already fetched will do.
public static class ModelStore
{
    public const string FileName = "parakeet-tdt-0.6b-v2-Q8_0.gguf";
    public const long FileSize = 729_574_912;

    public static string Folder { get; } = Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.LocalApplicationData), "agPod", "models");

    public static string? Find()
    {
        try
        {
            string own = Path.Combine(Folder, FileName);
            if (IsComplete(own)) return own;
            string shared = Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.UserProfile), ".cache", "huggingface", "hub",
                "models--handy-computer--parakeet-tdt-0.6b-v2-gguf", "snapshots");
            return Directory.Exists(shared) ? Directory.EnumerateDirectories(shared).Select(d => Path.Combine(d, FileName)).FirstOrDefault(IsComplete) : null;
        }
        catch (Exception ex) when (ex is IOException or UnauthorizedAccessException) { return null; }
    }

    // Opened rather than asked for its size: a shared copy can be a link, and a link's own size is zero.
    private static bool IsComplete(string path)
    {
        if (!File.Exists(path)) return false;
        using var file = File.OpenRead(path);
        return file.Length == FileSize;
    }
}
