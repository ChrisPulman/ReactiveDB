// Copyright (c) 2019-2026 Chris Pulman and contributors. All rights reserved.
// Chris Pulman and contributors licenses this file to you under the MIT license.
// See the LICENSE file in the project root for full license information.

namespace ReactiveDB.Paged;

/// <summary>Inclusive range of primary keys that a query can return.</summary>
/// <param name="Low">Smallest key.</param>
/// <param name="High">Largest key. The range is empty when it is below the smallest key.</param>
internal readonly record struct KeyRange(long Low, long High)
{
    /// <summary>Combines all advisory comparisons of the primary key.</summary>
    /// <param name="filters">Comparisons that every returned row must satisfy.</param>
    /// <returns>Smallest range that contains every matching key.</returns>
    internal static KeyRange From(IReadOnlyList<ApplicationTableFilter> filters)
    {
        var range = new KeyRange(long.MinValue, long.MaxValue);
        foreach (var filter in filters)
        {
            if (filter.Column == 0)
            {
                range = range.Restrict(filter.Operator, (long)filter.Value);
            }
        }

        return range;
    }

    /// <summary>Finds the matching rows of one page.</summary>
    /// <param name="keys">Ascending keys of the page.</param>
    /// <returns>First matching row, the row after the last matching one, and whether later pages have no matching key.</returns>
    internal (int Start, int End, bool IsLast) Locate(ReadOnlySpan<long> keys)
    {
        var start = keys.BinarySearch(Low);
        var end = keys.BinarySearch(High);
        return (start < 0 ? ~start : start, end < 0 ? ~end : end + 1, keys[^1] >= High);
    }

    /// <summary>Applies one more comparison.</summary>
    /// <param name="operation">SQL comparison operator.</param>
    /// <param name="value">Right operand.</param>
    /// <returns>Smaller range, or the same one for an inequality.</returns>
    private KeyRange Restrict(string operation, long value) => operation switch
    {
        "=" => new(Math.Max(Low, value), Math.Min(High, value)),
        "<=" => this with { High = Math.Min(High, value) },
        ">=" => this with { Low = Math.Max(Low, value) },
        "<" => value == long.MinValue ? new(long.MaxValue, long.MinValue) : this with { High = Math.Min(High, value - 1) },
        ">" => value == long.MaxValue ? new(long.MaxValue, long.MinValue) : this with { Low = Math.Max(Low, value + 1) },
        _ => this,
    };
}
