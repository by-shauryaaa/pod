using System;
using System.IO;
using System.Linq;
using System.Threading.Tasks;
using AgyPet.Utils;

namespace AgyPet.Modules.Dictation;

// Repository and Revision fix the exact file on Hugging Face, and Sha256 is what it must hash to.
public sealed record SpeechModel(string Id, string Name, string FileName, long FileSize, string Repository, string Revision, string Sha256)
{
    public string Size => $"{FileSize / 1_000_000.0:0} MB";
    public Uri Address => new($"https://huggingface.co/{Repository}/resolve/{Revision}/{FileName}");
    public string SharedFolder => "models--" + Repository.Replace("/", "--");
}

// Where the speech models live. A copy that another app already fetched to the shared Hugging Face folder does too.
public static class ModelStore
{
    public static readonly SpeechModel Cohere = new("cohere", "Cohere Nano", "cohere-transcribe-2.0-nano-Q8_0.gguf", 527_797_280,
        "handy-computer/cohere-transcribe-2.0-nano-gguf", "e964315c3683c5c767418452ccce0819f455ac11", "2afb16bce03e75f2c25aefc3dbc0eaba8734a98a6ddb3bba50147d6b6fcbcd89");
    // The backup: skips whole phrases when speech is relaxed.
    public static readonly SpeechModel Parakeet = new("parakeet", "Parakeet", "parakeet-tdt-0.6b-v2-Q8_0.gguf", 729_574_912,
        "handy-computer/parakeet-tdt-0.6b-v2-gguf", "07cee0616125a08ef619729bb47f40ef747e4bc4", "f0d0e99cebb6d3b83f1f7069b82b5d3c2e39a54545b0da039cb4bafd9c4e5caa");
    public static readonly SpeechModel[] All = [Cohere, Parakeet];

    // pod itself is installed in the folder above this one, so only ever delete this one.
    public static string Folder => Path.Combine(AppDataStore.LocalDir, "models");
    // Tests point this at a temporary folder.
    internal static string SharedRoot { get; set; } = Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.UserProfile), ".cache", "huggingface", "hub");

    public static SpeechModel Get(string? id) => All.FirstOrDefault(m => m.Id == id) ?? Cohere;

    public static string OwnPath(SpeechModel model) => Path.Combine(Folder, model.FileName);

    public static string? Find(SpeechModel model)
    {
        try
        {
            if (IsComplete(OwnPath(model), model)) return OwnPath(model);
            string shared = Path.Combine(SharedRoot, model.SharedFolder, "snapshots");
            return Directory.Exists(shared) ? Directory.EnumerateDirectories(shared).Select(d => Path.Combine(d, model.FileName)).FirstOrDefault(p => IsComplete(p, model)) : null;
        }
        catch (Exception ex) when (ex is IOException or UnauthorizedAccessException) { return null; }
    }

    // Opened rather than asked for its size: a shared copy can be a link, and a link's own size is zero.
    private static bool IsComplete(string path, SpeechModel model)
    {
        if (!File.Exists(path)) return false;
        using var file = new FileStream(path, FileMode.Open, FileAccess.Read, FileShare.ReadWrite | FileShare.Delete);
        return file.Length == model.FileSize;
    }

    // The engine lets go of its file a moment after it is told to stop, so this tries for a few seconds.
    public static async Task<bool> DeleteAsync(params string[] files)
    {
        for (int attempt = 0; ; attempt++)
        {
            try
            {
                foreach (string file in files) if (File.Exists(file)) File.Delete(file);
                return true;
            }
            catch (Exception ex) when (ex is IOException or UnauthorizedAccessException)
            {
                if (attempt == 20) return false;
                await Task.Delay(200).ConfigureAwait(false);
            }
        }
    }

    // Every model pod downloaded, finished or not. Whatever holds one open has to be closed first.
    public static async Task DeleteAllAsync()
    {
        string folder = Folder;
        if (!Directory.Exists(folder)) return;
        if (!await DeleteAsync(Directory.GetFiles(folder)).ConfigureAwait(false)) return;
        try { Directory.Delete(folder); } catch (Exception ex) when (ex is IOException or UnauthorizedAccessException) { }
    }
}
