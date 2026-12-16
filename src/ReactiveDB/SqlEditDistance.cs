// Copyright (c) 2019-2026 Chris Pulman and contributors. All rights reserved.
// Chris Pulman and contributors licenses this file to you under the MIT license.
// See the LICENSE file in the project root for full license information.

using System.Text;

namespace ReactiveDB;

/// <summary>Calculates edit distances between Unicode scalar sequences.</summary>
internal static class SqlEditDistance
{
    /// <summary>Identifies and binds a distance function.</summary>
    /// <typeparam name="T">Input row type.</typeparam>
    /// <param name="name">SQL function name.</param>
    /// <param name="args">Argument readers.</param>
    /// <returns>Distance reader or null when unsupported.</returns>
    /// <exception cref="FormatException">Incorrect argument count.</exception>
    internal static Func<T, object?>? Bind<T>(string name, List<Func<T, object?>> args)
    {
        if (name is not ("LEVENSHTEIN" or "EDITDIST3" or "DAMERAU_LEVENSHTEIN" or "HAMMING" or "MISMATCHES"))
        {
            return null;
        }

        if (args.Count != 2)
        {
            throw new FormatException("Distance requires two arguments.");
        }

        return row => args[0](row) is { } a && args[1](row) is { } b
            ? Compute(name, Runes(Text(a)), Runes(Text(b)))
            : null;
    }

    /// <summary>Validates a text operand.</summary>
    /// <param name="value">Input operand.</param>
    /// <returns>Text value.</returns>
    /// <exception cref="FormatException">The value is not text.</exception>
    private static string Text(object value) => value as string ?? throw new FormatException("Distance requires text values.");

    /// <summary>Materializes Unicode code points.</summary>
    /// <param name="value">Text to read.</param>
    /// <returns>Scalar sequence.</returns>
    private static Rune[] Runes(string value)
    {
        var items = new List<Rune>();
        foreach (var rune in value.EnumerateRunes())
        {
            items.Add(rune);
        }

        return items.ToArray();
    }

    /// <summary>Dispatches a bound distance.</summary>
    /// <param name="name">SQL name.</param>
    /// <param name="a">First sequence.</param>
    /// <param name="b">Second sequence.</param>
    /// <returns>Distance as a long.</returns>
    private static long Compute(string name, Rune[] a, Rune[] b) => name switch
    {
        "HAMMING" or "MISMATCHES" => Hamming(a, b),
        "DAMERAU_LEVENSHTEIN" => Damerau(a, b),
        _ => Levenshtein(a, b),
    };

    /// <summary>Counts positions with distinct scalars.</summary>
    /// <param name="a">First sequence.</param>
    /// <param name="b">Second sequence.</param>
    /// <returns>Mismatch count.</returns>
    /// <exception cref="FormatException">Lengths differ.</exception>
    private static long Hamming(Rune[] a, Rune[] b)
    {
        if (a.Length != b.Length)
        {
            throw new FormatException("Hamming distance requires equal lengths.");
        }

        long count = 0;
        for (var i = 0; i < a.Length; i++)
        {
            if (a[i] != b[i])
            {
                count++;
            }
        }

        return count;
    }

    /// <summary>Computes insertion, deletion and substitution distance in linear space.</summary>
    /// <param name="a">First sequence.</param>
    /// <param name="b">Second sequence.</param>
    /// <returns>Minimum edits.</returns>
    private static long Levenshtein(Rune[] a, Rune[] b)
    {
        if (a.Length < b.Length)
        {
            (a, b) = (b, a);
        }

        var previous = new int[b.Length + 1];
        var current = new int[b.Length + 1];
        for (var j = 0; j < previous.Length; j++)
        {
            previous[j] = j;
        }

        for (var i = 1; i <= a.Length; i++)
        {
            current[0] = i;
            for (var j = 1; j <= b.Length; j++)
            {
                current[j] = Math.Min(Math.Min(previous[j] + 1, current[j - 1] + 1), previous[j - 1] + (a[i - 1] == b[j - 1] ? 0 : 1));
            }

            (previous, current) = (current, previous);
        }

        return previous[b.Length];
    }

    /// <summary>Computes unrestricted Damerau distance using last-seen positions.</summary>
    /// <param name="a">First sequence.</param>
    /// <param name="b">Second sequence.</param>
    /// <returns>Minimum edits including adjacent transpositions.</returns>
    private static long Damerau(Rune[] a, Rune[] b)
    {
        const int extra = 2;
        var height = checked(a.Length + extra);
        var width = checked(b.Length + extra);
        var limit = checked(a.Length + b.Length);
        var cells = new int[checked(height * width)];
        cells[0] = limit;
        for (var i = 0; i <= a.Length; i++)
        {
            cells[((i + 1) * width)] = limit;
            cells[((i + 1) * width) + 1] = i;
        }

        for (var j = 0; j <= b.Length; j++)
        {
            cells[j + 1] = limit;
            cells[width + j + 1] = j;
        }

        var seen = new Dictionary<Rune, int>();
        for (var i = 1; i <= a.Length; i++)
        {
            var lastMatch = 0;
            for (var j = 1; j <= b.Length; j++)
            {
                _ = seen.TryGetValue(b[j - 1], out var previousRow);
                var previousColumn = lastMatch;
                var equal = a[i - 1] == b[j - 1];
                if (equal)
                {
                    lastMatch = j;
                }

                var substitution = cells[(i * width) + j] + (equal ? 0 : 1);
                var insertion = cells[((i + 1) * width) + j] + 1;
                var deletion = cells[(i * width) + j + 1] + 1;
                var transpose = cells[(previousRow * width) + previousColumn] + i - previousRow - 1 + 1 + j - previousColumn - 1;
                cells[((i + 1) * width) + j + 1] = Math.Min(Math.Min(substitution, insertion), Math.Min(deletion, transpose));
            }

            seen[a[i - 1]] = i;
        }

        return cells[(height * width) - 1];
    }
}
