using System;
using System.Collections.Concurrent;
using System.Runtime.InteropServices;

namespace AgyPet.Native;

// Asks Windows' own spelling checker whether something is an ordinary English word. Works offline and keeps nothing.
public static class Spelling
{
    private static readonly Lazy<ISpellChecker?> Checker = new(Create);
    private static readonly ConcurrentDictionary<string, bool> Known = new();

    public static bool IsAvailable => Checker.Value != null;

    // Case counts: "brian" isn't a word, "Brian" is. Without the checker everything is one, so nothing gets corrected on a guess.
    public static bool IsWord(string word)
    {
        if (Known.TryGetValue(word, out bool known)) return known;
        if (Checker.Value is not { } checker) return true;
        try { known = checker.Check(word, out var errors) >= 0 && errors.Next(out _) != 0; }
        catch (Exception ex) when (ex is COMException or InvalidCastException) { return true; }
        if (Known.Count > 5000) Known.Clear();
        return Known[word] = known;
    }

    private static ISpellChecker? Create()
    {
        try
        {
            var factory = (ISpellCheckerFactory)Activator.CreateInstance(Type.GetTypeFromCLSID(new("7AB36653-1796-484B-BDFA-E74F1DB7C1DC"))!)!;
            foreach (string english in new[] { "en-US", "en-GB", "en-IN" })
                if (factory.IsSupported(english, out int yes) >= 0 && yes != 0 && factory.CreateSpellChecker(english, out var checker) >= 0) return checker;
        }
        catch (Exception ex) when (ex is COMException or InvalidCastException or ArgumentNullException) { }
        return null;
    }

    [ComImport, Guid("8E018A9D-2415-4677-BF08-794EA61F94BB"), InterfaceType(ComInterfaceType.InterfaceIsIUnknown)]
    private interface ISpellCheckerFactory
    {
        [PreserveSig] int GetSupportedLanguages(out nint languages);
        [PreserveSig] int IsSupported([MarshalAs(UnmanagedType.LPWStr)] string language, out int supported);
        [PreserveSig] int CreateSpellChecker([MarshalAs(UnmanagedType.LPWStr)] string language, out ISpellChecker checker);
    }

    [ComImport, Guid("B6FD0B71-E2BC-4653-8D05-F197E412770B"), InterfaceType(ComInterfaceType.InterfaceIsIUnknown)]
    private interface ISpellChecker
    {
        [PreserveSig] int GetLanguageTag(out nint language);
        [PreserveSig] int Check([MarshalAs(UnmanagedType.LPWStr)] string text, out IEnumSpellingError errors);
    }

    [ComImport, Guid("803E3BD4-2828-4410-8290-418D1D73C762"), InterfaceType(ComInterfaceType.InterfaceIsIUnknown)]
    private interface IEnumSpellingError
    {
        [PreserveSig] int Next(out nint error); // 0 while there is another one
    }
}
