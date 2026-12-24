// Copyright (c) 2019-2026 Chris Pulman and contributors. All rights reserved.
// Chris Pulman and contributors licenses this file to you under the MIT license.
// See the LICENSE file in the project root for full license information.

using System.Globalization;
using System.Text;

namespace ReactiveDB;

/// <summary>Trims Unicode scalar values from text.</summary>
internal static class SqlTextTrim
{
    /// <summary>Binds the trimming operation.</summary>
    /// <typeparam name="T">Row type.</typeparam>
    /// <param name="name">Operation name.</param>
    /// <param name="args">Argument readers.</param>
    /// <returns>Bound operation.</returns>
    /// <exception cref="FormatException">Invalid argument count.</exception>
    internal static Func<T, object?>? Bind<T>(string name, List<Func<T, object?>> args)
    {
        if (name is not ("LTRIM" or "RTRIM" or "TRIM"))
        {
            return null;
        }

        const int pair = 2;
        if (args.Count is < 1 or > pair)
        {
            throw new FormatException("Trimming requires one or two arguments.");
        }

        return row =>
        {
            var value = args[0](row);
            var characters = args.Count == pair ? args[1](row) : null;
            if (value is null || (args.Count == pair && characters is null))
            {
                return null;
            }

            return Trim(SqlMath.Text(value)!, characters is null ? null : SqlMath.Text(characters), name);
        };
    }

    /// <summary>Removes the selected scalars from the requested edges.</summary>
    /// <param name="text">Input.</param>
    /// <param name="characters">Character set, or null for Unicode space separators.</param>
    /// <param name="name">Operation name.</param>
    /// <returns>Trimmed text.</returns>
    internal static string Trim(string text, string? characters, string name)
    {
        HashSet<Rune>? set = characters is null ? null : [.. characters.EnumerateRunes()];
        var start = 0;
        var end = text.Length;
        if (name != "RTRIM")
        {
            while (start < end)
            {
                _ = Rune.DecodeFromUtf16(text.AsSpan(start, end - start), out var rune, out var consumed);
                if (!Matches(rune, set))
                {
                    break;
                }

                start += consumed;
            }
        }

        if (name != "LTRIM")
        {
            while (end > start)
            {
                _ = Rune.DecodeLastFromUtf16(text.AsSpan(start, end - start), out var rune, out var consumed);
                if (!Matches(rune, set))
                {
                    break;
                }

                end -= consumed;
            }
        }

        return text[start..end];
    }

    /// <summary>Tests a scalar against the specified or default set.</summary>
    /// <param name="rune">Scalar.</param>
    /// <param name="set">Explicit set, if any.</param>
    /// <returns>Whether the scalar is removable.</returns>
    private static bool Matches(Rune rune, HashSet<Rune>? set) =>
        set is null ? Rune.GetUnicodeCategory(rune) == UnicodeCategory.SpaceSeparator : set.Contains(rune);
}
