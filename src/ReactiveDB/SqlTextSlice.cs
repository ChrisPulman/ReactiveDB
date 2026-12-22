// Copyright (c) 2019-2026 Chris Pulman and contributors. All rights reserved.
// Chris Pulman and contributors licenses this file to you under the MIT license.
// See the LICENSE file in the project root for full license information.

using System.Globalization;
using System.Text;

namespace ReactiveDB;

/// <summary>Computes SQL substring ranges in Unicode scalar or grapheme coordinates.</summary>
internal static partial class SqlTextSlice
{
    /// <summary>Arity for an explicit substring length.</summary>
    private const int WithLength = 3;

    /// <summary>Shared length for a substring with no upper bound.</summary>
    private static readonly object ToEnd = (long)uint.MaxValue;

    /// <summary>Resolves scalar functions and their arities once for the projection.</summary>
    /// <typeparam name="T">Source row.</typeparam>
    /// <param name="name">Uppercase function name.</param>
    /// <param name="args">Bound input expressions.</param>
    /// <returns>A scalar function or null for a different function family.</returns>
    /// <exception cref="FormatException">Invalid regex arguments.</exception>
    internal static Func<T, object?>? Bind<T>(string name, List<Func<T, object?>> args) =>
        SqlRegexSplit.Bind(name, args) ?? SqlTextCode.Bind(name, args) ?? BindText(name, args);

    /// <summary>Binds text slicing expressions.</summary>
    /// <typeparam name="T">Source row.</typeparam>
    /// <param name="name">Uppercase function name.</param>
    /// <param name="args">Bound expressions.</param>
    /// <returns>A reader or null.</returns>
    private static Func<T, object?>? BindText<T>(string name, List<Func<T, object?>> args)
    {
        const int pair = 2;
        if (name == "REVERSE" && args.Count == 1)
        {
            return row => args[0](row) is { } value ? Reverse(SqlMath.Text(value)!) : null;
        }

        var graphemes = name.EndsWith("_GRAPHEME", StringComparison.Ordinal);
        var function = BaseName(name, graphemes);
        if (function is "LEFT" or "RIGHT" && args.Count == pair)
        {
            return row => Edge(args[0](row), args[1](row), function == "RIGHT", graphemes);
        }

        if (function is "SUBSTR" or "SUBSTRING" && args.Count is pair or WithLength)
        {
            return row => Slice(args[0](row), args[1](row), args.Count == WithLength ? args[pair](row) : ToEnd, graphemes);
        }

        return null;
    }

    /// <summary>Strips the optional segmentation suffix.</summary>
    /// <param name="name">Uppercase SQL function.</param>
    /// <param name="graphemes">Whether the suffix is present.</param>
    /// <returns>Underlying function name.</returns>
    private static string BaseName(string name, bool graphemes) => graphemes ? name[..^"_GRAPHEME".Length] : name;

    /// <summary>Reverses Unicode scalars without allocating a temporary character array.</summary>
    /// <param name="text">Source string.</param>
    /// <returns>Reversed text.</returns>
    [System.Runtime.CompilerServices.MethodImpl(System.Runtime.CompilerServices.MethodImplOptions.AggressiveInlining)]
    private static string Reverse(string text) => string.Create(text.Length, text, static (result, source) =>
    {
        var end = result.Length;
        foreach (var rune in source.EnumerateRunes())
        {
            end -= rune.Utf16SequenceLength;
            _ = rune.EncodeToUtf16(result[end..]);
        }
    });

    /// <summary>Extracts or removes characters from the ends of the input.</summary>
    /// <param name="value">Text operand.</param>
    /// <param name="count">Requested number of characters.</param>
    /// <param name="right">Keep the suffix.</param>
    /// <param name="graphemes">Count extended grapheme clusters.</param>
    /// <returns>Selected text or SQL null.</returns>
    private static string? Edge(object? value, object? count, bool right, bool graphemes)
    {
        if (value is null || count is null)
        {
            return null;
        }

        var text = SqlMath.Text(value)!;
        var size = Size(text, graphemes);
        var n = Convert.ToInt64(count, CultureInfo.InvariantCulture);
        var keep = (int)Math.Clamp(n < 0 ? size + n : n, 0, size);
        return right ? Extract(text, size - keep, size, graphemes) : Extract(text, 0, keep, graphemes);
    }

    /// <summary>Clips one-based ranges, accepting negative offsets and backwards lengths.</summary>
    /// <param name="value">Text operand.</param>
    /// <param name="offset">One-based start or negative position from the end.</param>
    /// <param name="length">Signed character count.</param>
    /// <param name="graphemes">Count extended grapheme clusters.</param>
    /// <returns>Selected text or SQL null.</returns>
    private static string? Slice(object? value, object? offset, object? length, bool graphemes)
    {
        if (value is null || offset is null || length is null)
        {
            return null;
        }

        var text = SqlMath.Text(value)!;
        var size = Size(text, graphemes);
        var position = (Int128)Convert.ToInt64(offset, CultureInfo.InvariantCulture);
        var start = position < 0 ? size + position : position - 1;
        var end = start + Convert.ToInt64(length, CultureInfo.InvariantCulture);
        var first = (int)Int128.Clamp(Int128.Min(start, end), 0, size);
        var last = (int)Int128.Clamp(Int128.Max(start, end), 0, size);
        return Extract(text, first, last, graphemes);
    }

    /// <summary>Counts the text units used for clipping.</summary>
    /// <param name="text">Text input.</param>
    /// <param name="graphemes">Count extended grapheme clusters.</param>
    /// <returns>Number of text units.</returns>
    private static int Size(string text, bool graphemes)
    {
        if (!graphemes && !text.AsSpan().ContainsAnyInRange('\uD800', '\uDBFF'))
        {
            return text.Length;
        }

        var count = 0;
        var rest = text.AsSpan();
        while (!rest.IsEmpty)
        {
            rest = rest[Width(rest, graphemes)..];
            count++;
        }

        return count;
    }

    /// <summary>Converts a clipped range to UTF-16 boundaries in one pass.</summary>
    /// <param name="text">Source text.</param>
    /// <param name="first">First unit to retain.</param>
    /// <param name="last">First unit after the result.</param>
    /// <param name="graphemes">Count extended grapheme clusters.</param>
    /// <returns>Selected text.</returns>
    private static string Extract(string text, int first, int last, bool graphemes)
    {
        if (!graphemes && !text.AsSpan().ContainsAnyInRange('\uD800', '\uDBFF'))
        {
            return text[first..last];
        }

        var start = 0;
        for (var i = 0; i < first; i++)
        {
            start += Width(text.AsSpan(start), graphemes);
        }

        var end = start;
        for (var i = first; i < last; i++)
        {
            end += Width(text.AsSpan(end), graphemes);
        }

        return text[start..end];
    }

    /// <summary>Reads one scalar or grapheme without splitting a surrogate pair.</summary>
    /// <param name="text">Nonempty remaining text.</param>
    /// <param name="graphemes">Use grapheme segmentation.</param>
    /// <returns>Number of UTF-16 code units.</returns>
    private static int Width(ReadOnlySpan<char> text, bool graphemes)
    {
        if (graphemes)
        {
            return StringInfo.GetNextTextElementLength(text);
        }

        _ = Rune.DecodeFromUtf16(text, out _, out var consumed);
        return consumed;
    }
}
