// Copyright (c) 2019-2026 Chris Pulman and contributors. All rights reserved.
// Chris Pulman and contributors licenses this file to you under the MIT license.
// See the LICENSE file in the project root for full license information.

namespace ReactiveDB;

/// <summary>Applies the original Porter stemming algorithm to normalized ASCII words.</summary>
internal static partial class FullTextPorter
{
    /// <summary>Step-two suffix replacements in longest-first order.</summary>
    private static readonly (string Suffix, string Replacement)[] DerivationStepTwo =
    [
        ("ational", "ate"), ("ization", "ize"), ("iveness", "ive"), ("fulness", "ful"), ("ousness", "ous"),
        ("tional", "tion"), ("biliti", "ble"),
        ("entli", "ent"), ("ousli", "ous"), ("ation", "ate"), ("alism", "al"), ("aliti", "al"), ("iviti", "ive"),
        ("enci", "ence"), ("anci", "ance"), ("izer", "ize"), ("abli", "able"), ("alli", "al"), ("ator", "ate"),
        ("eli", "e"),
    ];

    /// <summary>Step-three suffix replacements in longest-first order.</summary>
    private static readonly (string Suffix, string Replacement)[] DerivationStepThree =
    [
        ("icate", "ic"), ("ative", string.Empty), ("alize", "al"), ("iciti", "ic"),
        ("ical", "ic"), ("ness", string.Empty), ("ful", string.Empty),
    ];

    /// <summary>Step-four suffixes in longest-first order.</summary>
    private static readonly string[] DerivationStepFour =
    [
        "ement", "ance", "ence", "able", "ible", "ment", "ant", "ent", "ion", "ism", "ate", "iti", "ous", "ive", "ize",
        "al", "er", "ic", "ou",
    ];

    /// <summary>Applies derivational replacement and removal steps two through four.</summary>
    /// <param name="word">Mutable buffer holding the current stem.</param>
    /// <param name="length">Current stem length.</param>
    /// <returns>The updated stem length.</returns>
    private static int Derive(Span<char> word, int length)
    {
        length = ApplyDerivation(word, length, DerivationStepTwo);
        length = ApplyDerivation(word, length, DerivationStepThree);
        return RemoveDerivation(word, length);
    }

    /// <summary>Applies the first matching replacement when the stem measure is positive.</summary>
    /// <param name="word">Mutable buffer holding the current stem.</param>
    /// <param name="length">Current stem length.</param>
    /// <param name="rules">Longest-first replacement rules.</param>
    /// <returns>The updated stem length.</returns>
    private static int ApplyDerivation(Span<char> word, int length, (string Suffix, string Replacement)[] rules)
    {
        var current = (ReadOnlySpan<char>)word[..length];
        foreach (var (suffix, replacement) in rules)
        {
            if (!current.EndsWith(suffix.AsSpan(), StringComparison.Ordinal))
            {
                continue;
            }

            var stemLength = length - suffix.Length;
            if (Measure(current[..stemLength]) == 0)
            {
                return length;
            }

            replacement.AsSpan().CopyTo(word[stemLength..]);
            return stemLength + replacement.Length;
        }

        return length;
    }

    /// <summary>Removes the longest matching step-four suffix subject to measure and ion constraints.</summary>
    /// <param name="word">Mutable buffer holding the current stem.</param>
    /// <param name="length">Current stem length.</param>
    /// <returns>The updated stem length.</returns>
    private static int RemoveDerivation(Span<char> word, int length)
    {
        const int requiredMeasure = 2;
        var current = (ReadOnlySpan<char>)word[..length];
        foreach (var suffix in DerivationStepFour)
        {
            if (!current.EndsWith(suffix.AsSpan(), StringComparison.Ordinal))
            {
                continue;
            }

            var stemLength = length - suffix.Length;
            if (suffix == "ion" && (stemLength == 0 || word[stemLength - 1] is not ('s' or 't')))
            {
                return length;
            }

            return Measure(current[..stemLength]) >= requiredMeasure ? stemLength : length;
        }

        return length;
    }
}
