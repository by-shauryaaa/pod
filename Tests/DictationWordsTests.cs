using System;
using System.IO;
using System.Linq;
using System.Threading.Tasks;
using AgyPet.Config;
using AgyPet.Modules.Dictation;
using AgyPet.Modules.Dictation.Engine;
using AgyPet.Native;

// Correcting the text: "uh" and "um", repeats, acronyms, My words, to/too/two and Always replace.
static partial class DictationTests
{
    // What the model hears in every wav of a folder, one line each: --dictation-hear <AgyPet.exe> <folder>
    public static async Task HearAsync(string exe, string folder)
    {
        using var engine = new EngineClient(() => ModelStore.Find(Model), TimeSpan.FromMinutes(1), () => new System.Diagnostics.ProcessStartInfo(exe, EngineProtocol.Command));
        foreach (string wav in Directory.GetFiles(folder, "*.wav").Order()) Console.WriteLine($"{Path.GetFileNameWithoutExtension(wav)}\t{(await engine.TranscribeAsync(ReadWav(wav), default)).Trim()}");
    }

    static readonly string[] TestWords = ["NuGet", "Priya", "Kavya", "Vercel", "Supabase", "Tauri", "Azure", "Redis", "Notion", "Login", "Visual Studio", "Cohere Nano", "Brian", "GPT-5", "pod"];

    static void WordsTests()
    {
        Check(Spelling.IsAvailable, "Windows has an English spelling checker here");
        Check(Spelling.IsWord("prior") && !Spelling.IsWord("cavya") && !Spelling.IsWord("brian") && Spelling.IsWord("Brian"), "it knows words from names");
        var fixes = new TextFixes(new() { Words = [.. TestWords], Replacements = [new("sherpa on x", "sherpa-onnx"), new("my mail", "me@example.com"), new("day six", "stage six")] }, Spelling.IsWord);
        var wrong = new System.Collections.Generic.List<string>();
        void Becomes(string heard, string right) { string got = fixes.Apply(heard); if (got != right) wrong.Add($"\"{heard}\" became \"{got}\", not \"{right}\""); }

        foreach (var (heard, right) in new[]
        {
            ("Uh, saving the files.", "Saving the files."), ("I was, uh, thinking about it.", "I was thinking about it."), ("So, uh, it will be good.", "So, it will be good."),
            ("It works, um.", "It works."), ("It works. Um. Now what?", "It works. Now what?"), ("I um want it", "I want it"), ("Um.", ""), ("I was uh... thinking", "I was thinking"),
            ("What, what the director asks.", "What the director asks."), ("The the file is here.", "The file is here."), ("I I think so.", "I think so."),
            ("Remember to pick pick them.", "Remember to pick them."), ("I was, I was going home.", "I was going home."), ("I want to to go home.", "I want to go home."),
            ("Open the A P I page.", "Open the API page."), ("The U R L is wrong.", "The URL is wrong."), ("Use A I for it.", "Use AI for it."),
            ("I installed the new get package.", "I installed the NuGet package."), ("Ask Cavya to push it.", "Ask Kavya to push it."), ("Vercell and Supabase sent it.", "Vercel and Supabase sent it."),
            ("That is Pria's laptop.", "That is Priya's laptop."), ("Open visual studio now.", "Open Visual Studio now."), ("Bryan called.", "Brian called."), ("Coher Nano is quick.", "Cohere Nano is quick."),
            ("It's to much.", "It's too much."), ("That is way to much work.", "That is way too much work."), ("Me to.", "Me too."), ("I want to check them, to.", "I want to check them, too."),
            ("It takes too minutes.", "It takes two minutes."), ("Bring to or three.", "Bring two or three."), ("I want too go home.", "I want to go home."), ("They are going two be late.", "They are going to be late."),
            ("Too of them left.", "Two of them left."), ("We use Sherpa on X here.", "We use sherpa-onnx here."), ("Send it to my mail.", "Send it to me@example.com."), ("Day six starts.", "Stage six starts."),
        }) Becomes(heard, right);

        foreach (string right in new[]
        {
            "Uh-huh, that works.", "Uh oh, it broke.", "He studies at UM in Michigan.", "I know that that is right.", "She had had enough.", "It is what it is.", "It is very very good.", "No no, leave it.",
            "What, what?", "Log in in the morning.", "What it is is a mess.", "Over and over and over again.", "If you know you know.", "World War I I think.", "I got an A, a B and a C.",
            "Plan A I think is better.", "I like plan A.", "A B is a fine grade.", "The A-B test is done.", "I have no notion of it.", "Please log in to the site.", "The red is better than the blue.",
            "It works as your friend said.", "In prior years it was fine.", "Maria and Priti came along.", "Pray for them.", "We use GPT-4 for that.", "The new gets are here.", "A pod of whales.",
            "You can now get back to it.", "Fill in From, To, Cc and Subject.", "When splitting the window the window toolbar stays.", "Use redir for that.", "Press Ctrl-W F to split.", "Set the prior value.",
            "It means a lot to many people.", "It leads to much better results.", "I want to go to the shop, and I need two minutes.", "Hours turned to minutes.", "Move from two to three.",
            "I need two help desks.", "I want two build servers.", "This one or to that one.", "They were too busy to answer.", "Give it to me, too.", "One, two, three.", "It costs $3.50, or 1,200 in total.",
            "He\u2019s here \u2014 finally.", "Who are you talking to?", "That's to close the deal.", "It was to many a surprise.", "He came to, and then left.", "Do you want to?",
        }) Becomes(right, right);
        Check(wrong.Count == 0, $"{wrong.Count} sentences came out wrong:\n  " + string.Join("\n  ", wrong));

        Check(new TextFixes(new() { TidyUp = false }, Spelling.IsWord).Apply("Uh, the the file.") == "Uh, the the file.", "tidying can be switched off");
        Check(new TextFixes(new() { Words = ["Kavya"] }, _ => true).Apply("Ask Cavya.") == "Ask Cavya.", "without a spelling checker nothing is guessed");
        string longText = string.Join(" ", Enumerable.Repeat("I installed the new package, and Cavya said it was fine to go ahead with it.", 100));
        var many = new TextFixes(new() { Words = [.. Enumerable.Range(0, 200).Select(n => "Term" + (char)('a' + n % 26) + (char)('a' + n / 26) + "ori")] }, Spelling.IsWord);
        many.Apply(longText); var watch = System.Diagnostics.Stopwatch.StartNew(); many.Apply(longText);
        Console.WriteLine($"Correcting 1,600 words against a list of 200: {watch.ElapsedMilliseconds} ms");

        var s = new DictationSettings { Words = [" Kavya ", "kavya", "", "...", new string('a', 61)], Replacements = [new("new get", "NuGet"), new("New  get", "x"), new("", "y"), new("z", " ")] };
        s.Normalize(); Check(s.TidyUp && s.Words.SequenceEqual(["Kavya"]) && s.Replacements.SequenceEqual([new("new get", "NuGet")]), "lists lose blanks, doubles and what is too long");
        var back = System.Text.Json.JsonSerializer.Deserialize<DictationSettings>(System.Text.Json.JsonSerializer.Serialize(s))!;
        Check(back.Words.SequenceEqual(s.Words) && back.Replacements.SequenceEqual(s.Replacements), "and survive being saved");
    }

    // Every change made to a text that was already right: --dictation-prose <text file>, one paragraph per line
    public static void Prose(string file)
    {
        var fixes = new TextFixes(new() { Words = [.. TestWords] }, Spelling.IsWord);
        int words = 0, changed = 0;
        foreach (string line in File.ReadLines(file))
        {
            string now = fixes.Apply(line);
            words += TextFixes.Split(line).Length;
            if (now == line.Trim()) continue;
            changed++;
            int a = 0, z = 0; string old = line.Trim();
            while (a < Math.Min(old.Length, now.Length) && old[a] == now[a]) a++;
            while (z < Math.Min(old.Length, now.Length) - a && old[^(z + 1)] == now[^(z + 1)]) z++;
            int from = Math.Max(0, a - 30);
            Console.WriteLine($"{old[from..Math.Min(old.Length, old.Length - z + 20)]}  =>  {now[from..Math.Min(now.Length, now.Length - z + 20)]}");
        }
        Console.WriteLine($"{words} words, {changed} lines changed");
    }
}
