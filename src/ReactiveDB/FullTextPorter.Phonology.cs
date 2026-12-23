// Copyright (c) 2019-2026 Chris Pulman and contributors. All rights reserved.
// Chris Pulman and contributors licenses this file to you under the MIT license.
// See the LICENSE file in the project root for full license information.

namespace ReactiveDB;

/// <summary>Applies the original Porter stemming rules to lowercase ASCII words.</summary>
internal static partial class FullTextPorter
{
    /// <summary>Counts vowel-to-consonant transitions in a stem.</summary>
    /// <param name="stem">Lowercase ASCII stem.</param>
    /// <returns>The Porter measure.</returns>
    private static int Measure(ReadOnlySpan<char> stem)
    {
        var previousConsonant = false;
        var measure = 0;
        var hasPrevious = false;
        foreach (var letter in stem)
        {
            var consonant = PhonologyConsonant(letter, previousConsonant);
            if (hasPrevious && !previousConsonant && consonant)
            {
                measure++;
            }

            previousConsonant = consonant;
            hasPrevious = true;
        }

        return measure;
    }

    /// <summary>Checks whether a stem contains a Porter vowel.</summary>
    /// <param name="stem">Lowercase ASCII stem.</param>
    /// <returns>Whether the stem contains a vowel.</returns>
    private static bool HasVowel(ReadOnlySpan<char> stem)
    {
        var previousConsonant = false;
        foreach (var letter in stem)
        {
            var consonant = PhonologyConsonant(letter, previousConsonant);
            if (!consonant)
            {
                return true;
            }

            previousConsonant = consonant;
        }

        return false;
    }

    /// <summary>Checks whether a character is a Porter consonant.</summary>
    /// <param name="word">Lowercase ASCII word.</param>
    /// <param name="index">Character index.</param>
    /// <returns>Whether the character is a consonant.</returns>
    private static bool Consonant(ReadOnlySpan<char> word, int index)
    {
        if (word[index] != 'y')
        {
            return PhonologyConsonant(word[index], false);
        }

        var start = index;
        while (start > 0 && word[start - 1] == 'y')
        {
            start--;
        }

        var previousConsonant = start > 0 && PhonologyConsonant(word[start - 1], false);
        return ((index - start) & 1) == 0 ? !previousConsonant : previousConsonant;
    }

    /// <summary>Checks the terminal consonant-vowel-consonant pattern excluding w, x and y.</summary>
    /// <param name="stem">Lowercase ASCII stem.</param>
    /// <returns>Whether the stem has a short terminal syllable.</returns>
    private static bool ShortSyllable(ReadOnlySpan<char> stem)
    {
        const int syllableLength = 3;
        const int secondFromEnd = 2;
        if (stem.Length < syllableLength || stem[^1] is 'w' or 'x' or 'y')
        {
            return false;
        }

        var previousConsonant = false;
        for (var index = 0; index < stem.Length - syllableLength; index++)
        {
            previousConsonant = PhonologyConsonant(stem[index], previousConsonant);
        }

        var first = PhonologyConsonant(stem[^syllableLength], previousConsonant);
        var second = PhonologyConsonant(stem[^secondFromEnd], first);
        var third = PhonologyConsonant(stem[^1], second);
        return first && !second && third;
    }

    /// <summary>Classifies a character from the immediately preceding classification.</summary>
    /// <param name="letter">Lowercase ASCII letter.</param>
    /// <param name="previousConsonant">Whether the preceding letter is a consonant.</param>
    /// <returns>Whether the letter is a consonant.</returns>
    private static bool PhonologyConsonant(char letter, bool previousConsonant) => letter switch
    {
        'a' or 'e' or 'i' or 'o' or 'u' => false,
        'y' => !previousConsonant,
        _ => true,
    };
}
