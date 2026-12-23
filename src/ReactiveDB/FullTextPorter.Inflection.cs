// Copyright (c) 2019-2026 Chris Pulman and contributors. All rights reserved.
// Chris Pulman and contributors licenses this file to you under the MIT license.
// See the LICENSE file in the project root for full license information.

namespace ReactiveDB;

/// <summary>Applies the original Porter English stemming algorithm.</summary>
internal static partial class FullTextPorter
{
    /// <summary>Number of characters in a doubled ending.</summary>
    private const int DoubleEndingLength = 2;

    /// <summary>Applies plural, past-tense and terminal-y inflections.</summary>
    /// <param name="word">Mutable word buffer with room for the original word.</param>
    /// <param name="length">Current word length.</param>
    /// <returns>The resulting word length.</returns>
    private static int Inflect(Span<char> word, int length)
    {
        length = InflectPlural(word, length);
        length = InflectPast(word, length);
        if (length > 1 && word[length - 1] == 'y' && HasVowel(word[..(length - 1)]))
        {
            word[length - 1] = 'i';
        }

        return length;
    }

    /// <summary>Applies the plural-ending rules.</summary>
    /// <param name="word">Mutable word buffer.</param>
    /// <param name="length">Current word length.</param>
    /// <returns>The word length after plural reduction.</returns>
    private static int InflectPlural(Span<char> word, int length)
    {
        var value = word[..length];
        if (value.EndsWith("sses", StringComparison.Ordinal) || value.EndsWith("ies", StringComparison.Ordinal))
        {
            return length - DoubleEndingLength;
        }

        if (value.EndsWith("ss", StringComparison.Ordinal))
        {
            return length;
        }

        return value.EndsWith("s", StringComparison.Ordinal) ? length - 1 : length;
    }

    /// <summary>Reduces past-tense or progressive endings when their stem qualifies.</summary>
    /// <param name="word">Mutable word buffer.</param>
    /// <param name="length">Current word length.</param>
    /// <returns>The word length after past-tense reduction.</returns>
    private static int InflectPast(Span<char> word, int length)
    {
        var value = word[..length];
        if (value.EndsWith("eed", StringComparison.Ordinal))
        {
            return Measure(value[..(length - "eed".Length)]) > 0 ? length - 1 : length;
        }

        var suffixLength = value.EndsWith("ed", StringComparison.Ordinal) ? "ed".Length : 0;
        if (value.EndsWith("ing", StringComparison.Ordinal))
        {
            suffixLength = "ing".Length;
        }

        return suffixLength != 0 && HasVowel(value[..(length - suffixLength)])
            ? RepairInflection(word, length - suffixLength)
            : length;
    }

    /// <summary>Repairs the stem after a qualifying ED or ING removal.</summary>
    /// <param name="word">Mutable word buffer.</param>
    /// <param name="length">Reduced stem length.</param>
    /// <returns>The repaired stem length.</returns>
    private static int RepairInflection(Span<char> word, int length)
    {
        var stem = word[..length];
        if (stem.EndsWith("at", StringComparison.Ordinal) || stem.EndsWith("bl", StringComparison.Ordinal) || stem.EndsWith("iz", StringComparison.Ordinal))
        {
            word[length] = 'e';
            return length + 1;
        }

        if (DoubleConsonant(stem))
        {
            return word[length - 1] is 'l' or 's' or 'z' ? length : length - 1;
        }

        if (Measure(stem) == 1 && ShortSyllable(stem))
        {
            word[length] = 'e';
            return length + 1;
        }

        return length;
    }

    /// <summary>Checks whether a stem ends in a doubled consonant.</summary>
    /// <param name="stem">Reduced stem.</param>
    /// <returns>Whether its final two letters are the same consonant.</returns>
    private static bool DoubleConsonant(ReadOnlySpan<char> stem) =>
        stem.Length >= DoubleEndingLength && stem[^1] == stem[^DoubleEndingLength] && Consonant(stem, stem.Length - 1);
}
