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
            ? Compute(name, Text(a), Text(b))
            : null;
    }

    /// <summary>Counts the insertions, deletions, substitutions and transpositions between two words.</summary>
    /// <param name="a">First word.</param>
    /// <param name="b">Second word.</param>
    /// <returns>Number of edits.</returns>
    [System.Runtime.CompilerServices.MethodImpl(System.Runtime.CompilerServices.MethodImplOptions.AggressiveInlining)]
    internal static long Damerau(string a, string b) => Compute("DAMERAU_LEVENSHTEIN", a, b);

    /// <summary>Validates a text operand.</summary>
    /// <param name="value">Input operand.</param>
    /// <returns>Text value.</returns>
    /// <exception cref="FormatException">The value is not text.</exception>
    private static string Text(object value) => value as string ?? throw new FormatException("Distance requires text values.");

    /// <summary>Materializes Unicode code points.</summary>
    /// <param name="value">Text to read.</param>
    /// <param name="items">Destination with capacity for every code unit.</param>
    /// <returns>Scalar sequence.</returns>
    private static ReadOnlySpan<Rune> Runes(string value, Span<Rune> items)
    {
        var count = 0;
        foreach (var rune in value.EnumerateRunes())
        {
            items[count] = rune;
            count++;
        }

        return items[..count];
    }

    /// <summary>Dispatches a bound distance.</summary>
    /// <param name="name">SQL name.</param>
    /// <param name="a">First sequence.</param>
    /// <param name="b">Second sequence.</param>
    /// <returns>Distance as a long.</returns>
    private static long Compute(string name, string a, string b)
    {
        const int stackLimit = 256;
        var length = checked(a.Length + b.Length);
        Span<Rune> buffer = length <= stackLimit ? stackalloc Rune[length] : new Rune[length];
        var left = Runes(a, buffer[..a.Length]);
        var right = Runes(b, buffer[a.Length..]);
        return name switch
        {
            "HAMMING" or "MISMATCHES" => Hamming(left, right),
            "DAMERAU_LEVENSHTEIN" => Damerau(left, right),
            _ => left.Length >= right.Length ? Levenshtein(left, right) : Levenshtein(right, left),
        };
    }

    /// <summary>Counts positions with distinct scalars.</summary>
    /// <param name="a">First sequence.</param>
    /// <param name="b">Second sequence.</param>
    /// <returns>Mismatch count.</returns>
    /// <exception cref="FormatException">Lengths differ.</exception>
    private static long Hamming(ReadOnlySpan<Rune> a, ReadOnlySpan<Rune> b)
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
    private static long Levenshtein(ReadOnlySpan<Rune> a, ReadOnlySpan<Rune> b)
    {
        const int stackLimit = 256;
        Span<int> costs = b.Length < stackLimit ? stackalloc int[b.Length + 1] : new int[b.Length + 1];
        for (var j = 0; j < costs.Length; j++)
        {
            costs[j] = j;
        }

        for (var i = 1; i <= a.Length; i++)
        {
            var diagonal = costs[0];
            costs[0] = i;
            for (var j = 1; j <= b.Length; j++)
            {
                var above = costs[j];
                costs[j] = Math.Min(Math.Min(above, costs[j - 1]) + 1, diagonal + (a[i - 1] == b[j - 1] ? 0 : 1));
                diagonal = above;
            }
        }

        return costs[b.Length];
    }

    /// <summary>Computes unrestricted Damerau distance using last-seen positions.</summary>
    /// <param name="a">First sequence.</param>
    /// <param name="b">Second sequence.</param>
    /// <returns>Minimum edits including adjacent transpositions.</returns>
    private static long Damerau(ReadOnlySpan<Rune> a, ReadOnlySpan<Rune> b)
    {
        const int extra = 2;
        var height = checked(a.Length + extra);
        var width = checked(b.Length + extra);
        var limit = checked(a.Length + b.Length);
        const int stackLimit = 512;
        var size = checked(height * width);
        Span<int> cells = size <= stackLimit ? stackalloc int[size] : new int[size];
        cells[0] = limit;
        for (var i = 0; i <= a.Length; i++)
        {
            cells[(i + 1) * width] = limit;
            cells[((i + 1) * width) + 1] = i;
        }

        for (var j = 0; j <= b.Length; j++)
        {
            cells[j + 1] = limit;
            cells[width + j + 1] = j;
        }

        const int asciiSize = 128;
        Span<int> ascii = stackalloc int[asciiSize];
        ascii.Clear();
        var seen = new Positions(ascii);
        for (var i = 1; i <= a.Length; i++)
        {
            var lastMatch = 0;
            for (var j = 1; j <= b.Length; j++)
            {
                var symbol = b[j - 1];
                var previousRow = seen[symbol];
                var previousColumn = lastMatch;
                var equal = a[i - 1] == b[j - 1];
                if (equal)
                {
                    lastMatch = j;
                }

                var substitution = cells[(i * width) + j] + (equal ? 0 : 1);
                var insertion = cells[((i + 1) * width) + j] + 1;
                var deletion = cells[(i * width) + j + 1] + 1;
                var transpose = cells[(previousRow * width) + previousColumn] + i - previousRow + j - previousColumn - 1;
                cells[((i + 1) * width) + j + 1] = Math.Min(Math.Min(substitution, insertion), Math.Min(deletion, transpose));
            }

            seen[a[i - 1]] = i;
        }

        return cells[(height * width) - 1];
    }

    /// <summary>Tracks last-seen rows without allocating a dictionary for ASCII input.</summary>
    /// <param name="ascii">Zero-initialized ASCII positions.</param>
    private ref struct Positions(Span<int> ascii)
    {
        /// <summary>Last rows for ASCII scalars.</summary>
        private readonly Span<int> _ascii = ascii;

        /// <summary>Positions of non-ASCII scalars.</summary>
        private Dictionary<Rune, int>? _others;

        /// <summary>Gets or sets the last row containing a scalar.</summary>
        /// <param name="symbol">Input scalar.</param>
        /// <returns>One-based row, or zero if absent.</returns>
        public int this[Rune symbol]
        {
            get => symbol.IsAscii ? _ascii[symbol.Value] : _others?.GetValueOrDefault(symbol) ?? 0;
            set
            {
                if (symbol.IsAscii)
                {
                    _ascii[symbol.Value] = value;
                }
                else
                {
                    (_others ??= [])[symbol] = value;
                }
            }
        }
    }
}
