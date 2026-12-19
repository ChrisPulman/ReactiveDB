// Copyright (c) 2019-2026 Chris Pulman and contributors. All rights reserved.
// Chris Pulman and contributors licenses this file to you under the MIT license.
// See the LICENSE file in the project root for full license information.

namespace ReactiveDB;

/// <summary>Selects closed-form reductions for whole and range-filtered integer series.</summary>
internal sealed partial class SqlSeries
{
    /// <summary>Gets the progression an ungrouped aggregate can reduce from its endpoints.</summary>
    /// <typeparam name="T">Row type of the scan.</typeparam>
    /// <param name="source">Bound aggregate input.</param>
    /// <returns>The whole or clamped series, or <see langword="null"/> for any other input.</returns>
    internal static SqlSeries? Reducible<T>(IAsyncEnumerable<T> source) => source switch
    {
        SqlSeries series => series,
        BetweenScan filtered => filtered.Clamp(),
        SqlExplainSource<T> counted => Reducible(counted.Inner) is { } inner ? counted.Reduced(inner) : null,
        _ => null,
    };

    /// <summary>Intersects the progression with an inclusive interval, which yields another progression in the same order.</summary>
    /// <param name="lower">Inclusive minimum.</param>
    /// <param name="upper">Inclusive maximum.</param>
    /// <returns>Retained terms, or an empty series.</returns>
    private SqlSeries Clamp(long lower, long upper)
    {
        var direction = Math.Sign(step);
        var stride = Int128.Abs(step);
        var count = Int128.Max(0, (((bound - start) * direction) + stride - 1) / stride);
        var nearest = ((Int128)(direction > 0 ? lower : upper) - start) * direction;
        var farthest = ((Int128)(direction > 0 ? upper : lower) - start) * direction;
        var first = Int128.Max(0, (nearest + stride - 1) / stride);
        var last = farthest < 0 ? -1 : Int128.Min(count - 1, farthest / stride);
        if (last < first)
        {
            return new(start, step, start, column);
        }

        var origin = start + (first * step);
        return new((long)origin, step, origin + ((last - first + 1) * step), column);
    }
}
