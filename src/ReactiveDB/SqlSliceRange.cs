// Copyright (c) 2019-2026 Chris Pulman and contributors. All rights reserved.
// Chris Pulman and contributors licenses this file to you under the MIT license.
// See the LICENSE file in the project root for full license information.

namespace ReactiveDB;

/// <summary>Describes an exact bounded slice over zero-based source positions.</summary>
/// <param name="Start">Zero-based first position, or zero for an empty slice.</param>
/// <param name="Count">Exact number of selected positions.</param>
/// <param name="Step">Signed source stride.</param>
internal readonly record struct SqlSliceRange(int Start, int Count, long Step)
{
    /// <summary>Normalizes SQL inclusive one-based slice bounds without overflowing extreme strides.</summary>
    /// <param name="length">Source length.</param>
    /// <param name="begin">Inclusive first bound, with negative values measured from the end.</param>
    /// <param name="end">Inclusive last bound, with negative values measured from the end.</param>
    /// <param name="step">Nonzero signed stride.</param>
    /// <returns>The normalized exact slice.</returns>
    /// <exception cref="FormatException">The stride is zero.</exception>
    internal static SqlSliceRange Create(int length, long? begin, long? end, long step)
    {
        if (step == 0)
        {
            throw new FormatException("Step must not be zero.");
        }

        if (length == 0)
        {
            return new(0, 0, step);
        }

        var (first, last) = Bounds(length, begin, end, step > 0);
        var distance = step > 0 ? last - first : first - last;
        if (distance < 0)
        {
            return new(0, 0, step);
        }

        var count = (int)(((Int128)distance / Int128.Abs(step)) + 1);
        return new((int)(first - 1), count, step);
    }

    /// <summary>Clamps directional bounds while retaining empty endpoint sentinels.</summary>
    /// <param name="length">Source length.</param>
    /// <param name="begin">Optional first bound.</param>
    /// <param name="end">Optional last bound.</param>
    /// <param name="forward">Whether the stride is positive.</param>
    /// <returns>One-based first and last bounds.</returns>
    private static (long First, long Last) Bounds(int length, long? begin, long? end, bool forward)
    {
        var first = Normalize(begin ?? (forward ? 1L : length), length);
        var last = Normalize(end ?? (forward ? length : 1L), length);
        return forward
            ? (Math.Clamp(first, 1L, length + 1L), Math.Clamp(last, 0L, length))
            : (Math.Clamp(first, 0L, length), Math.Clamp(last, 1L, length + 1L));
    }

    /// <summary>Translates a negative SQL bound relative to the source end.</summary>
    /// <param name="bound">One-based signed bound.</param>
    /// <param name="length">Source length.</param>
    /// <returns>The one-based absolute bound.</returns>
    [System.Runtime.CompilerServices.MethodImpl(System.Runtime.CompilerServices.MethodImplOptions.AggressiveInlining)]
    private static long Normalize(long bound, int length) => bound < 0 ? bound + length + 1L : bound;
}
