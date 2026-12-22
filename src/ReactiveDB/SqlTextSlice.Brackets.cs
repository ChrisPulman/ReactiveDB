// Copyright (c) 2019-2026 Chris Pulman and contributors. All rights reserved.
// Chris Pulman and contributors licenses this file to you under the MIT license.
// See the LICENSE file in the project root for full license information.

namespace ReactiveDB;

/// <summary>Computes SQL text slices in Unicode scalar coordinates.</summary>
internal static partial class SqlTextSlice
{
    /// <summary>Selects a one-based inclusive slice with an optional stride.</summary>
    /// <param name="text">Source text.</param>
    /// <param name="begin">One-based inclusive start, or null when omitted.</param>
    /// <param name="end">One-based inclusive end, or null when omitted.</param>
    /// <param name="step">Nonzero stride.</param>
    /// <returns>Selected text in slice order.</returns>
    /// <exception cref="FormatException">The step is zero.</exception>
    internal static string Slice(string text, long? begin, long? end, long step)
    {
        var length = Size(text, false);
        var range = SqlSliceRange.Create(length, begin, end, step);
        if (range.Count == 0)
        {
            return string.Empty;
        }

        return range.Step == 1
            ? Extract(text, range.Start, range.Start + range.Count, false)
            : Stepped(text, length, range);
    }

    /// <summary>Extracts one Unicode scalar using a one-based or negative index.</summary>
    /// <param name="text">Source text.</param>
    /// <param name="index">One-based position, or negative offset from the end.</param>
    /// <returns>Selected scalar, or null when out of range.</returns>
    internal static string? Extract(string text, long index)
    {
        var length = Size(text, false);
        var position = index < 0 ? length + index : index - 1;
        return position < 0 || position >= length ? null : Extract(text, (int)position, (int)position + 1, false);
    }

    /// <summary>Creates only the final string, including for multi-unit scalars.</summary>
    /// <param name="text">Source text.</param>
    /// <param name="length">Scalar count.</param>
    /// <param name="range">Nonempty selection.</param>
    /// <returns>Selected scalars in traversal order.</returns>
    private static string Stepped(string text, int length, in SqlSliceRange range)
    {
        if (length == text.Length)
        {
            return string.Create(range.Count, (text, range), static (result, state) =>
            {
                for (var index = 0; index < result.Length; index++)
                {
                    result[index] = state.text[(int)(state.range.Start + (index * state.range.Step))];
                }
            });
        }

        var size = Traverse(text, range, Span<char>.Empty);
        return string.Create(size, (text, range), static (result, state) => Traverse(state.text, state.range, result));
    }

    /// <summary>Scans forward to measure or copy selected scalars, filling from the end for negative strides.</summary>
    /// <param name="text">Source text.</param>
    /// <param name="range">Nonempty selection.</param>
    /// <param name="result">Exact destination or an empty span for measurement.</param>
    /// <returns>Number of UTF-16 code units selected.</returns>
    private static int Traverse(string text, in SqlSliceRange range, Span<char> result)
    {
        const int pair = 2;
        var offset = 0;
        var scalar = 0;
        var size = 0;
        for (var index = 0; index < range.Count; index++)
        {
            var rank = range.Step > 0 ? index : range.Count - 1 - index;
            var target = (int)(range.Start + (rank * range.Step));
            while (scalar < target)
            {
                offset += char.IsSurrogatePair(text, offset) ? pair : 1;
                scalar++;
            }

            var width = char.IsSurrogatePair(text, offset) ? pair : 1;
            if (!result.IsEmpty)
            {
                var destination = range.Step > 0 ? size : result.Length - size - width;
                text.AsSpan(offset, width).CopyTo(result[destination..]);
            }

            size += width;
        }

        return size;
    }
}
