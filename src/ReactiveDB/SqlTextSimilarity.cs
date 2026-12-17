// Copyright (c) 2019-2026 Chris Pulman and contributors. All rights reserved.
// Chris Pulman and contributors licenses this file to you under the MIT license.
// See the LICENSE file in the project root for full license information.

using System.Text;

namespace ReactiveDB;

/// <summary>Unicode text similarity measures.</summary>
internal static class SqlTextSimilarity
{
    /// <summary>Jaccard function name.</summary>
    private const string JaccardName = "JACCARD";

    /// <summary>Binds a supported similarity function.</summary>
    /// <typeparam name="T">Input row.</typeparam>
    /// <param name="name">SQL name.</param>
    /// <param name="args">Arguments.</param>
    /// <returns>Reader or null.</returns>
    /// <exception cref="FormatException">Invalid arity.</exception>
    internal static Func<T, object?>? Bind<T>(string name, List<Func<T, object?>> args)
    {
        if (name is "STRIP_ACCENTS" or "NFC_NORMALIZE")
        {
            return SqlUnicodeText.Bind(name, args);
        }

        if (name is not ("JARO_SIMILARITY" or "JARO_WINKLER_SIMILARITY" or JaccardName))
        {
            return null;
        }

        const int pair = 2;
        const int maximum = 3;
        if (args.Count < pair || args.Count > (name == JaccardName ? pair : maximum))
        {
            throw new FormatException("Invalid similarity arguments.");
        }

        return row =>
        {
            var a = args[0](row);
            var b = args[1](row);
            var cutoff = args.Count == maximum ? args[pair](row) : 0D;
            return a is null || b is null || cutoff is null
                ? null
                : Score(SqlMath.Text(a)!, SqlMath.Text(b)!, name, Convert.ToDouble(cutoff, System.Globalization.CultureInfo.InvariantCulture));
        };
    }

    /// <summary>Applies a score cutoff.</summary>
    /// <param name="a">First text.</param>
    /// <param name="b">Second text.</param>
    /// <param name="name">Metric.</param>
    /// <param name="cutoff">Minimum score.</param>
    /// <returns>Similarity.</returns>
    private static double Score(string a, string b, string name, double cutoff)
    {
        var score = name == JaccardName ? Jaccard(a, b) : Jaro(a, b, name == "JARO_WINKLER_SIMILARITY");
        return score < cutoff ? 0 : score;
    }

    /// <summary>Computes intersection over union of Unicode character sets.</summary>
    /// <param name="a">First text.</param>
    /// <param name="b">Second text.</param>
    /// <returns>Similarity.</returns>
    /// <exception cref="FormatException">Empty input.</exception>
    private static double Jaccard(string a, string b)
    {
        if (a.Length == 0 || b.Length == 0)
        {
            throw new FormatException("Jaccard requires nonempty strings.");
        }

        if (Ascii.IsValid(a) && Ascii.IsValid(b))
        {
            var first = Characters(a);
            var second = Characters(b);
            return (double)UInt128.PopCount(first & second) / (double)UInt128.PopCount(first | second);
        }

        var left = Distinct(a);
        var right = Distinct(b);
        var intersection = 0;
        foreach (var item in left)
        {
            if (right.Contains(item))
            {
                intersection++;
            }
        }

        return (double)intersection / (left.Count + right.Count - intersection);
    }

    /// <summary>Computes Jaro with optional Winkler prefix weighting.</summary>
    /// <param name="a">First text.</param>
    /// <param name="b">Second text.</param>
    /// <param name="winkler">Apply prefix bonus.</param>
    /// <returns>Similarity.</returns>
    private static double Jaro(string a, string b, bool winkler)
    {
        if (a == b)
        {
            return 1;
        }

        const int stackLimit = 256;
        var size = checked(a.Length + b.Length);
        Span<Rune> symbols = size <= stackLimit ? stackalloc Rune[size] : new Rune[size];
        Span<bool> matches = size <= stackLimit ? stackalloc bool[size] : new bool[size];
        matches.Clear();
        var left = Runes(a, symbols[..a.Length]);
        var right = Runes(b, symbols[a.Length..]);
        var lmatch = matches[..a.Length];
        var rmatch = matches[a.Length..];
        var count = Match(left, right, lmatch, rmatch);
        if (count == 0)
        {
            return 0;
        }

        var transposed = 0;
        var next = 0;
        for (var i = 0; i < left.Length; i++)
        {
            if (!lmatch[i])
            {
                continue;
            }

            while (!rmatch[next])
            {
                next++;
            }

            if (left[i] != right[next])
            {
                transposed++;
            }

            next++;
        }

        const double components = 3;
        const int half = 2;
        var score = (((double)count / left.Length) + ((double)count / right.Length) + ((double)(count - (transposed / half)) / count)) / components;
        return winkler ? Prefix(left, right, score) : score;
    }

    /// <summary>Matches characters within the Jaro window.</summary>
    /// <param name="a">First text.</param>
    /// <param name="b">Second text.</param>
    /// <param name="am">First marks.</param>
    /// <param name="bm">Second marks.</param>
    /// <returns>Number matched.</returns>
    private static int Match(ReadOnlySpan<Rune> a, ReadOnlySpan<Rune> b, Span<bool> am, Span<bool> bm)
    {
        const int divisor = 2;
        var window = Math.Max(0, (Math.Max(a.Length, b.Length) / divisor) - 1);
        var count = 0;
        for (var i = 0; i < a.Length; i++)
        {
            for (var j = Math.Max(0, i - window); j < Math.Min(b.Length, i + window + 1); j++)
            {
                if (bm[j] || a[i] != b[j])
                {
                    continue;
                }

                am[i] = true;
                bm[j] = true;
                count++;
                break;
            }
        }

        return count;
    }

    /// <summary>Builds a bitmap for an ASCII character set.</summary>
    /// <param name="text">ASCII text.</param>
    /// <returns>One bit per distinct character.</returns>
    private static UInt128 Characters(string text)
    {
        UInt128 bits = 0;
        foreach (var symbol in text)
        {
            bits |= UInt128.One << symbol;
        }

        return bits;
    }

    /// <summary>Collects distinct Unicode scalar values.</summary>
    /// <param name="text">Text.</param>
    /// <returns>Unique characters.</returns>
    private static HashSet<Rune> Distinct(string text)
    {
        var result = new HashSet<Rune>();
        foreach (var rune in text.EnumerateRunes())
        {
            _ = result.Add(rune);
        }

        return result;
    }

    /// <summary>Decodes Unicode scalar values.</summary>
    /// <param name="text">Text.</param>
    /// <param name="buffer">Space for one scalar per code unit.</param>
    /// <returns>Decoded characters.</returns>
    private static ReadOnlySpan<Rune> Runes(string text, Span<Rune> buffer)
    {
        var count = 0;
        foreach (var rune in text.EnumerateRunes())
        {
            buffer[count] = rune;
            count++;
        }

        return buffer[..count];
    }

    /// <summary>Applies the Winkler prefix adjustment above its threshold.</summary>
    /// <param name="a">First text.</param>
    /// <param name="b">Second text.</param>
    /// <param name="score">Jaro score.</param>
    /// <returns>Adjusted score.</returns>
    private static double Prefix(ReadOnlySpan<Rune> a, ReadOnlySpan<Rune> b, double score)
    {
        const double threshold = 0.7;
        const double scale = 0.1;
        const int maximum = 4;
        var prefix = 0;
        while (prefix < Math.Min(maximum, Math.Min(a.Length, b.Length)) && a[prefix] == b[prefix])
        {
            prefix++;
        }

        return score > threshold ? score + (prefix * scale * (1 - score)) : score;
    }
}
