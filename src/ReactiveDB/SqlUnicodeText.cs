// Copyright (c) 2019-2026 Chris Pulman and contributors. All rights reserved.
// Chris Pulman and contributors licenses this file to you under the MIT license.
// See the LICENSE file in the project root for full license information.

using System.Globalization;
using System.Text;

namespace ReactiveDB;

/// <summary>Unicode normalization and mark removal.</summary>
internal static class SqlUnicodeText
{
    /// <summary>Binds a unary Unicode text function.</summary>
    /// <typeparam name="T">Input row type.</typeparam>
    /// <param name="name">Function name.</param>
    /// <param name="args">Function arguments.</param>
    /// <returns>Function evaluator.</returns>
    /// <exception cref="FormatException">Incorrect argument count.</exception>
    internal static Func<T, object?> Bind<T>(string name, List<Func<T, object?>> args)
    {
        if (args.Count != 1)
        {
            throw new FormatException("Unicode text functions require one argument.");
        }

        return row =>
        {
            var value = args[0](row);
            return value is null ? null : Normalize(value as string ?? throw new FormatException("Unicode text functions require text values."), name == "STRIP_ACCENTS");
        };
    }

    /// <summary>Normalizes text and optionally removes combining marks.</summary>
    /// <param name="text">Input text.</param>
    /// <param name="strip">Whether to remove marks.</param>
    /// <returns>Normalized text.</returns>
    private static string Normalize(string text, bool strip)
    {
        if (!strip)
        {
            return text.Normalize(NormalizationForm.FormC);
        }

        var result = new StringBuilder(text.Length);
        foreach (var rune in text.Normalize(NormalizationForm.FormD).EnumerateRunes())
        {
            if (Rune.GetUnicodeCategory(rune) is not (UnicodeCategory.NonSpacingMark or UnicodeCategory.SpacingCombiningMark or UnicodeCategory.EnclosingMark))
            {
                _ = result.Append(rune);
            }
        }

        return result.ToString().Normalize(NormalizationForm.FormC);
    }
}
