using System;
using System.Collections.Generic;
using System.Linq;
using System.Text;
using System.Text.RegularExpressions;
using AgyPet.Config;

namespace AgyPet.Modules.Dictation;

// Repairs what the speech model gets wrong, with plain rules and your own lists. A rule only acts when it is nearly certain:
// leaving a mistake in is better than breaking a sentence that was right.
public sealed partial class TextFixes
{
    private sealed class Word(string before, string text)
    {
        public string Before = before, Text = text;
        public bool Settled; // came from one of your lists, so nothing else touches it
        public string Lower => Text.ToLowerInvariant().Replace('\u2019', '\'');
        public bool Is(HashSet<string> any) => any.Contains(Lower);
        public bool AfterSpace => Before == " ";
    }

    private readonly bool _tidy;
    private readonly Func<string, bool> _isWord;
    private readonly Term[] _terms;
    private readonly (string[] From, string To)[] _rules;
    private List<Word> _words = new();
    private string _tail = "";

    public TextFixes(DictationSettings settings, Func<string, bool> isWord)
    {
        (_tidy, _isWord) = (settings.TidyUp, isWord);
        _terms = settings.Words.Select(w => new Term(w)).Where(t => t.Letters.Length > 0).ToArray();
        _rules = settings.Replacements.Select(r => (Split(r.From), r.To)).Where(r => r.Item1.Length > 0).OrderByDescending(r => r.Item1.Length).ToArray();
    }

    // Always replace comes last, so it works on the text as you would otherwise have seen it.
    public string Apply(string text)
    {
        Read(text);
        if (_tidy) { DropFillers(); DropRepeats(); }
        JoinLetters();
        UseMyWords();
        FixTo();
        AlwaysReplace();
        var all = new StringBuilder();
        foreach (var w in _words) all.Append(w.Before).Append(w.Text);
        return all.Append(_tail).ToString().Trim();
    }

    [GeneratedRegex(@"[\p{L}\p{M}\p{N}]+(?:['\u2019]\p{L}+)*")] private static partial Regex Words();
    public static string[] Split(string text) => Words().Matches(text).Select(m => m.Value.ToLowerInvariant().Replace('\u2019', '\'')).ToArray();

    private void Read(string text)
    {
        _words = new();
        int at = 0;
        foreach (Match m in Words().Matches(text)) { _words.Add(new(text[at..m.Index], m.Value)); at = m.Index + m.Length; }
        _tail = text[at..];
    }

    private string After(int i) => i + 1 < _words.Count ? _words[i + 1].Before : _tail;
    private void SetAfter(int i, string text) { if (i + 1 < _words.Count) _words[i + 1].Before = text; else _tail = text; }
    private static bool Ends(string between) => between.AsSpan().IndexOfAny(".?!\u2026\n") >= 0;
    private bool StartsSentence(int i) => i == 0 || Ends(_words[i].Before);
    private static string Capital(string s) => s.Length == 0 ? s : char.ToUpperInvariant(s[0]) + s[1..];
    private static bool HasCapital(string s) => s.Any(char.IsUpper);
    private static HashSet<string> Set(string words) => words.Split(' ').ToHashSet();

    // ---- "Uh" and "um"

    [GeneratedRegex("^([Uu]+h+m*|[Uu]+m+|[Ee]rm+)$")] private static partial Regex Filler();
    private static readonly HashSet<string> Openers = Set("yes yeah yep no nope okay ok well so hey hi hello sure also thanks sorry please now anyway actually");

    private void DropFillers()
    {
        for (int i = _words.Count - 1; i >= 0; i--)
        {
            var w = _words[i];
            string before = w.Before, after = After(i);
            if (!Filler().IsMatch(w.Text) || !Plain(before) || !Plain(after)) continue;
            if (i + 1 < _words.Count && _words[i + 1].Lower is "huh" or "oh") continue;
            bool starts = StartsSentence(i), dots = after.Contains("..") || after.Contains('\u2026');
            string next =
                starts ? i + 1 < _words.Count ? before : before.TrimEnd()
                : Ends(after) && !dots ? after
                : before.Contains(',') && (!after.Contains(',') || StartsSentence(i - 1) && _words[i - 1].Is(Openers)) ? ", "
                : before.IndexOfAny(['-', '\u2013', '\u2014']) >= 0 ? before
                : after.IndexOfAny(['-', '\u2013', '\u2014']) >= 0 ? after : " ";
            if (i + 1 >= _words.Count && !starts && !Ends(after)) next = after.Trim(',', ' ');
            SetAfter(i, next);
            _words.RemoveAt(i);
            if (starts && i < _words.Count && char.IsUpper(w.Text[0])) _words[i].Text = Capital(_words[i].Text);
        }
        static bool Plain(string between) => between.All(c => c is ' ' or ',' or '.' or '?' or '!' or '\u2026' or '-' or '\u2013' or '\u2014') && between is not "-";
    }

    // ---- Words said twice

    // Nobody means to say these twice in a row. "That that", "is is" and "in in" can be right, so they stay.
    private static readonly HashSet<string> NeverTwice = Set("the a an i we he she they my your our their his and but or of if because what when how where who");
    private static readonly HashSet<string> BeforeVerb = Set("to i we they you can will would could should");
    private static readonly HashSet<string> OnPurpose = Set("very really so too much many more most long never ever always no yes do did had that please far well just quite pretty super all now bye blah half knock");
    private static readonly HashSet<string> PairStarts = Set("i we you they he she to in on of for if because");
    private static readonly HashSet<string> PairSecondNot = Set("and by or to know");
    private static readonly HashSet<string> RestartVerbs = Set("was am have had would could can will think mean just want");
    private static readonly HashSet<string> Numbered = Set("war part type phase chapter section stage volume level class act grade version mark step");

    private void DropRepeats()
    {
        for (int i = 0; i + 2 < _words.Count; i++)
        {
            var (first, second) = (_words[i], _words[i + 1]);
            // Something has to follow, or it may be meant: "What, what?"
            while (i + 2 < _words.Count && second.Lower == first.Lower && _words[i + 2].AfterSpace
                && (second.Text == "I" ? i == 0 || !_words[i - 1].Is(Numbered) : !HasCapital(second.Text) && (!HasCapital(first.Text) || StartsSentence(i)))
                && (first.Is(NeverTwice) ? second.Before is " " or ", "
                    : second.AfterSpace && i > 0 && first.AfterSpace && !first.Is(OnPurpose) && (first.Lower == "to" ? _words[i - 1].Is(WantsTo) : _words[i - 1].Is(BeforeVerb) && first.Text.All(char.IsLetter) && first.Text.Length > 2)))
            {
                _words.RemoveAt(i + 1);
                second = _words[i + 1];
            }
            if (i + 4 < _words.Count && first.Is(PairStarts) && _words[i + 2].Lower == first.Lower && _words[i + 3].Lower == second.Lower
                && second.AfterSpace && _words[i + 3].AfterSpace && _words[i + 4].AfterSpace && !second.Is(PairSecondNot) && !HasCapital(second.Text)
                && (_words[i + 2].AfterSpace || _words[i + 2].Before == ", " && second.Is(RestartVerbs)))
                _words.RemoveRange(i + 2, 2);
        }
    }

    // ---- "A P I"

    private static readonly HashSet<string> AfterI = Set("i'm am was have had think want need will would can could should do did don't didn't know like see saw get got go went say said use used mean guess hope feel must may might just really also");

    private void JoinLetters()
    {
        for (int i = 0; i < _words.Count; i++)
        {
            int end = i + 1;
            if (!Letter(i) || _words[i].Before.EndsWith('-')) continue; // "Ctrl-W F"
            while (end < _words.Count && Letter(end) && _words[end].Before == _words[i + 1].Before && _words[end].Before is " " or "-") end++;
            // The last I may be you: "Plan A I think".
            if (end < _words.Count && _words[end - 1].Text == "I" && _words[end].AfterSpace && _words[end].Is(AfterI)) end--;
            int count = end - i;
            if (count < 2) continue;
            // Two letters can be something else at the start of a sentence, like "A B is fine", and "A-B" is written that way.
            if (count == 2 && (_words[i + 1].Before == "-" || _words[i].Text == "I" || StartsSentence(i) && _words[i].Text == "A" && _words[i + 1].Text != "I")) { i = end - 1; continue; }
            _words[i].Text = string.Concat(_words.Skip(i).Take(count).Select(w => w.Text));
            _words.RemoveRange(i + 1, count - 1);
        }
        bool Letter(int i) => _words[i].Text is [>= 'A' and <= 'Z'];
    }

    // ---- My words

    private static readonly HashSet<string> Small = Set("a an the i you he she it we they me him her us them my your his its our their this that these those is are was were be been am do does did has have had will would can could should "
        + "to of in on at by for from with as up out off so if or and but not no then than there here who what when where how why all any some one two too very just into over about");

    // One entry of the list, with how it is spelled and roughly how it sounds.
    private sealed class Term
    {
        public readonly string Text, Letters, Sound, Name;
        public readonly int Count;
        public Term(string text)
        {
            string[] words = Split(text);
            (Text, Count, Letters) = (text, words.Length, string.Concat(words).Replace("'", ""));
            (Sound, Name) = (SoundOf(words, false), SoundOf(words, true));
        }
    }

    private void UseMyWords()
    {
        if (_terms.Length == 0) return;
        int most = _terms.Max(t => t.Count) + 2;
        for (int i = 0; i < _words.Count; i++)
        {
            (double Score, int Count, string Text)? best = null;
            var heard = new List<string>();
            for (int n = 1; n <= most && i + n <= _words.Count && (n == 1 || _words[i + n - 1].Before is " " or "-"); n++)
            {
                string word = _words[i + n - 1].Lower, owner = "";
                if (word.EndsWith("'s")) (word, owner) = (word[..^2], _words[i + n - 1].Text[^2..]);
                heard.Add(word.Replace("'", ""));
                string letters = string.Concat(heard);
                foreach (var term in _terms)
                    if (Math.Abs(letters.Length - term.Letters.Length) <= term.Letters.Length / 2 && Match(term, heard, letters, _words[i].Text) is { } m && (best == null || m.Score < best.Value.Score))
                        best = (m.Score, n, m.Text + owner);
                if (owner.Length > 0) break;
            }
            if (best is not { } b) continue;
            // An entry in small letters still gets its capital at the start of a sentence.
            _words[i].Text = StartsSentence(i) && !HasCapital(b.Text) && HasCapital(_words[i].Text) ? Capital(b.Text) : b.Text;
            _words[i].Settled = true;
            _words.RemoveRange(i + 1, b.Count - 1);
        }
    }

    private (double Score, string Text)? Match(Term term, List<string> heard, string letters, string asWritten)
    {
        bool exact = letters == term.Letters, sameCount = heard.Count == term.Count;
        if (heard.Count == 1)
        {
            // Written small, an ordinary word is probably just that: "no notion" isn't the app Notion.
            if (exact) return HasCapital(asWritten) || !_isWord(letters) ? (0, term.Text) : null;
            if (!CanGuess() || _isWord(letters)) return null;
            if (letters == term.Letters + "s") return (.01, term.Text + "s");
        }
        else
        {
            // "As your" sounds like Azure and "log in" spells Login, so small words only count when the entry has as many words.
            if (!sameCount && heard.Any(Small.Contains)) return null;
            if (exact) return (0, term.Text);
            if (!CanGuess()) return null;
        }
        double off = Distance(letters, term.Letters) / (double)Math.Max(letters.Length, term.Letters.Length);
        if (off > .5) return null;
        string sound = SoundOf(heard, false);
        if (sound[0] != term.Sound[0]) return null;
        bool same = sound == term.Sound, sameName = SoundOf(heard, true) == term.Name;
        bool fits = heard.Count == 1
            // Someone else's name: only another spelling of the very same sound, like Bryan for Brian.
            ? _isWord(Capital(letters)) ? sameName : off <= .15 || same
            // Ordinary words that together sound just like it: "new get" for NuGet, but not "now get".
            : heard.All(w => _isWord(w) || _isWord(Capital(w))) ? sameName && off <= .4 : off <= .15 || same;
        return fits ? (off * (same ? .5 : 1) + .02, term.Text) : null;

        bool CanGuess() => term.Letters.Length >= 5 && letters.Where(char.IsDigit).SequenceEqual(term.Letters.Where(char.IsDigit));
    }

    // Letters that sound alike become the same letter. Vowels all become one, unless they matter.
    private static string SoundOf(IEnumerable<string> words, bool vowelsMatter)
    {
        var all = new StringBuilder();
        void Add(char c) { if (all.Length == 0 || all[^1] != c) all.Append(c); }
        foreach (string word in words)
        {
            string s = word.Replace("ph", "f").Replace("sh", "S").Replace("ch", "C").Replace("ck", "k").Replace("ght", "t").Replace("x", "ks");
            if (vowelsMatter) s = s.Replace("ew", "u").Replace("oo", "u").Replace("ow", "o").Replace("ee", "i");
            if (s.StartsWith("kn")) s = s[1..];
            if (s.StartsWith("wr")) s = s[1..];
            if (s.Length > 3 && s[^1] == 'e' && !IsVowel(s[^2]) && s[..^2].Any(IsVowel)) s = s[..^1];
            for (int i = 0; i < s.Length; i++)
            {
                char c = s[i], next = i + 1 < s.Length ? s[i + 1] : ' ';
                bool afterVowel = i > 0 && IsVowel(s[i - 1]);
                if (IsVowel(c) || c == 'y' && i > 0 || c == 'w' && afterVowel) Add(!vowelsMatter ? 'V' : c == 'y' ? 'i' : c);
                else if (c == 'h' && i > 0) continue;
                else Add(c switch { 'c' => next is 'e' or 'i' or 'y' ? 's' : 'k', 'q' => 'k', 'z' => 's', _ => c });
            }
        }
        return all.Length == 0 ? " " : all.ToString();
        static bool IsVowel(char c) => c is 'a' or 'e' or 'i' or 'o' or 'u';
    }

    private static int Distance(string a, string b)
    {
        var row = Enumerable.Range(0, b.Length + 1).ToArray();
        for (int i = 1; i <= a.Length; i++)
        {
            int corner = row[0];
            row[0] = i;
            for (int j = 1; j <= b.Length; j++) (corner, row[j]) = (row[j], Math.Min(Math.Min(row[j], row[j - 1]) + 1, corner + (a[i - 1] == b[j - 1] ? 0 : 1)));
        }
        return row[^1];
    }

    // ---- To, too and two

    private static readonly HashSet<string> WantsTo = Set("want wants wanted need needs needed going trying try tried like liked able supposed used ought hope hoping plan planning");
    private static readonly HashSet<string> Counted = Set("minutes hours days weeks months years seconds people things times files dollars rupees pounds euros percent pages lines words miles kilometers metres meters");
    private static readonly HashSet<string> Durations = Set("minutes hours days weeks months years seconds");
    private static readonly HashSet<string> Verbs = Set("go do be get see make take have know say try use find give tell ask work come send check start stop add buy eat talk run keep change fix look move play read write call meet leave help pay put set show turn wait watch open close build test finish learn think");
    private static readonly HashSet<string> TooWhat = Set("late early big small expensive cheap loud heavy tall tired busy complicated difficult weak risky soon boring dangerous slow fast long short much many");
    private static readonly HashSet<string> SoFar = Set("way far bit little");
    private static readonly HashSet<string> ItIs = Set("it's that's he's she's they're we're you're i'm was were been");

    private void FixTo()
    {
        for (int i = 0; i < _words.Count; i++)
        {
            var w = _words[i];
            if (w.Settled || w.Lower is not ("to" or "too" or "two")) continue;
            var before = i > 0 && w.AfterSpace ? _words[i - 1] : null;
            var next = i + 1 < _words.Count && _words[i + 1].AfterSpace ? _words[i + 1] : null;
            string heard = w.Lower, after = After(i), word = heard;
            bool nextStops = next != null && (i + 2 == _words.Count || Ends(After(i + 1)) || After(i + 1).StartsWith(','));

            if (heard != "too" && next?.Lower is "much" or "many" && (heard == "two" || before?.Is(SoFar) == true && next.Lower == "much" || before?.Is(ItIs) == true && nextStops)) word = "too";
            else if (heard != "too" && next?.Is(TooWhat) == true && nextStops && (before?.Is(ItIs) == true || before?.Is(SoFar) == true)) word = "too";
            else if (heard == "to" && (after.Length == 0 || after[0] is '.' or '?' or '!') && (w.Before == ", " || before?.Lower == "me" && i == 1)) word = "too";
            else if (heard == "too" && (next?.Is(Counted) == true || next?.Lower == "of" && i + 2 < _words.Count && _words[i + 2].Lower is "them" or "us" or "these" or "those")) word = "two";
            else if (heard == "to" && next?.Is(Durations) == true && before?.Lower is "for" or "about" or "after" or "every" or "last" or "another") word = "two";
            else if (heard == "to" && next?.Lower == "or" && i + 2 < _words.Count && _words[i + 2].Lower is "three" or "3") word = "two";
            else if (heard != "two" && before?.Lower == "or" && i > 1 && _words[i - 2].Lower == "one" && next?.Is(Counted) == true) word = "two";
            else if (heard != "to" && before?.Is(WantsTo) == true && next?.Is(Verbs) == true && !nextStops && (heard == "too" || !before.Is(TakesTwo))) word = "to";
            if (word != heard) w.Text = HasCapital(w.Text) ? Capital(word) : word;
        }
    }
    // "I need two help desks"
    private static readonly HashSet<string> TakesTwo = Set("want wants wanted need needs needed like liked used try tried plan");

    // ---- Always replace

    private void AlwaysReplace()
    {
        for (int i = 0; i < _words.Count; i++)
            foreach (var (from, to) in _rules)
            {
                if (i + from.Length > _words.Count || !from.Select((f, n) => _words[i + n].Lower == f && (n == 0 || _words[i + n].Before is " " or "-")).All(x => x)) continue;
                _words[i].Text = StartsSentence(i) && HasCapital(_words[i].Text) && !HasCapital(to) ? Capital(to) : to;
                _words.RemoveRange(i + 1, from.Length - 1);
                break;
            }
    }
}
