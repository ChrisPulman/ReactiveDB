// Copyright (c) 2019-2026 Chris Pulman and contributors. All rights reserved.
// Chris Pulman and contributors licenses this file to you under the MIT license.
// See the LICENSE file in the project root for full license information.

namespace ReactiveDB;

/// <summary>Managed implementations of the Snowball 2.0 Swedish and Norwegian algorithms.</summary>
internal static class FullTextScandinavian
{
    /// <summary>Installed algorithm revision, pinned to the Snowball 2.0 language rules.</summary>
    internal const int CurrentVersion = 1;

    /// <summary>Minimum prefix outside R1.</summary>
    private const int MinimumRegion = 3;

    /// <summary>Swedish main suffixes.</summary>
    private static readonly string[] _swedishMain =
    [
        "a", "arna", "erna", "heterna", "orna", "ad", "e", "ade", "ande", "arne", "are", "aste", "en", "anden", "aren", "heten", "ern", "ar", "er", "heter", "or", "s",
        "as", "arnas", "ernas", "ornas", "es", "ades", "andes", "ens", "arens", "hetens", "erns", "at", "andet", "het", "ast",
    ];

    /// <summary>Norwegian main suffixes.</summary>
    private static readonly string[] _norwegianMain =
    [
        "a", "e", "ede", "ande", "ende", "ane", "ene", "hetene", "en", "heten", "ar", "er", "heter", "s", "as", "es", "edes", "endes", "enes", "hetenes", "ens",
        "hetens", "ers", "ets", "et", "het", "ast", "erte", "ert",
    ];

    /// <summary>Swedish consonant pairs.</summary>
    private static readonly string[] _swedishPairs = ["dd", "gd", "nn", "dt", "gt", "kt", "tt"];

    /// <summary>Norwegian consonant pairs.</summary>
    private static readonly string[] _norwegianPairs = ["dt", "vt"];

    /// <summary>Swedish final suffixes.</summary>
    private static readonly string[] _swedishFinal = ["lig", "ig", "els", "löst", "fullt"];

    /// <summary>Norwegian final suffixes.</summary>
    private static readonly string[] _norwegianFinal = ["leg", "eleg", "ig", "eig", "lig", "elig", "els", "lov", "elov", "slov", "hetslov"];

    /// <summary>Reduces one lowercase token using the selected language.</summary>
    /// <param name="word">Normalized token.</param>
    /// <param name="language">Swedish or Norwegian.</param>
    /// <returns>The deterministic stem.</returns>
    internal static string Stem(string word, string language)
    {
        var swedish = language == "swedish";
        if (!Eligible(word, swedish))
        {
            return word;
        }

        var vowels = swedish ? "aeiouyäåö" : "aeiouyæåø";
        var region = Region(word, vowels);
        word = MainSuffix(word, region, vowels, swedish);
        if (Longest(word, region, swedish ? _swedishPairs : _norwegianPairs).Length != 0)
        {
            word = word[..^1];
        }

        var suffix = Longest(word, region, swedish ? _swedishFinal : _norwegianFinal);
        return swedish && suffix is "löst" or "fullt" ? word[..^1] : word[..(word.Length - suffix.Length)];
    }

    /// <summary>Checks the language alphabet without case-dependent platform behavior.</summary>
    /// <param name="word">Input.</param>
    /// <param name="swedish">Selected alphabet.</param>
    /// <returns>Whether every character belongs to the alphabet.</returns>
    private static bool Eligible(string word, bool swedish)
    {
        var extra = swedish ? "äåö" : "æåø";
        foreach (var letter in word)
        {
            if (letter is not (>= 'a' and <= 'z') && !extra.Contains(letter, StringComparison.Ordinal))
            {
                return false;
            }
        }

        return true;
    }

    /// <summary>Locates the first vowel-consonant transition and protects three initial characters.</summary>
    /// <param name="word">Input.</param>
    /// <param name="vowels">Selected vowel alphabet.</param>
    /// <returns>Fixed start of R1.</returns>
    private static int Region(string word, string vowels)
    {
        for (var index = 1; index < word.Length; index++)
        {
            if (!vowels.Contains(word[index - 1], StringComparison.Ordinal) || vowels.Contains(word[index], StringComparison.Ordinal))
            {
                continue;
            }

            return Math.Max(MinimumRegion, index + 1);
        }

        return word.Length;
    }

    /// <summary>Applies the main inflectional suffix step.</summary>
    /// <param name="word">Input.</param>
    /// <param name="region">Start of R1.</param>
    /// <param name="vowels">Selected vowels.</param>
    /// <param name="swedish">Selected algorithm.</param>
    /// <returns>Reduced token.</returns>
    private static string MainSuffix(string word, int region, string vowels, bool swedish)
    {
        var suffix = Longest(word, region, swedish ? _swedishMain : _norwegianMain);
        if (suffix == "s")
        {
            return ValidSEnding(word, vowels, swedish) ? word[..^1] : word;
        }

        return !swedish && suffix is "ert" or "erte" ? $"{word[..^suffix.Length]}er" : word[..(word.Length - suffix.Length)];
    }

    /// <summary>Checks the conditional s suffix using characters preceding R1 when needed.</summary>
    /// <param name="word">Token ending in s.</param>
    /// <param name="vowels">Selected vowels.</param>
    /// <param name="swedish">Selected algorithm.</param>
    /// <returns>Whether to remove s.</returns>
    private static bool ValidSEnding(string word, string vowels, bool swedish)
    {
        var previous = word[^(1 + 1)];
        var endings = swedish ? "bcdfghjklmnoprtvy" : "bcdfghjlmnoprtvyz";
        return endings.Contains(previous, StringComparison.Ordinal)
            || (!swedish && previous == 'k' && !vowels.Contains(word[^MinimumRegion], StringComparison.Ordinal));
    }

    /// <summary>Finds the longest suffix wholly within R1.</summary>
    /// <param name="word">Current token.</param>
    /// <param name="region">Start of R1.</param>
    /// <param name="suffixes">Candidate suffixes.</param>
    /// <returns>The suffix or an empty string.</returns>
    private static string Longest(string word, int region, string[] suffixes)
    {
        var result = string.Empty;
        foreach (var suffix in suffixes)
        {
            if (suffix.Length > result.Length && word.Length - suffix.Length >= region && word.EndsWith(suffix, StringComparison.Ordinal))
            {
                result = suffix;
            }
        }

        return result;
    }
}
