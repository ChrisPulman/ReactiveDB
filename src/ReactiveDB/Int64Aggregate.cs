// Copyright (c) 2019-2026 Chris Pulman and contributors. All rights reserved.
// Chris Pulman and contributors licenses this file to you under the MIT license.
// See the LICENSE file in the project root for full license information.

namespace ReactiveDB;

/// <summary>Running SUM, COUNT, MIN and MAX state for signed 64-bit integers.</summary>
internal record struct Int64Aggregate
{
    /// <summary>Exact running sum.</summary>
    private Int128 _sum;

    /// <summary>Number of non-null inputs.</summary>
    private long _count;

    /// <summary>Smallest input.</summary>
    private long _minimum;

    /// <summary>Largest input.</summary>
    private long _maximum;

    /// <summary>Gets the materialized statistics.</summary>
    internal readonly Int64Reduction Result => new(_sum, _count, _count == 0 ? null : _minimum, _count == 0 ? null : _maximum);

    /// <summary>Adds one non-null input.</summary>
    /// <param name="value">Input value.</param>
    [System.Runtime.CompilerServices.MethodImpl(System.Runtime.CompilerServices.MethodImplOptions.AggressiveInlining)]
    internal void Add(long value) => Merge(value, 1, value, value);

    /// <summary>Merges the state of another worker.</summary>
    /// <param name="other">Statistics of a disjoint input.</param>
    [System.Runtime.CompilerServices.MethodImpl(System.Runtime.CompilerServices.MethodImplOptions.AggressiveInlining)]
    internal void Merge(Int64Aggregate other) => Merge(other._sum, other._count, other._minimum, other._maximum);

    /// <summary>Merges the statistics of following inputs.</summary>
    /// <param name="sum">Exact sum.</param>
    /// <param name="count">Number of inputs; zero leaves the state unchanged.</param>
    /// <param name="minimum">Smallest input.</param>
    /// <param name="maximum">Largest input.</param>
    /// <exception cref="OverflowException">The count overflows.</exception>
    internal void Merge(Int128 sum, long count, long minimum, long maximum)
    {
        if (count == 0)
        {
            return;
        }

        _minimum = _count == 0 ? minimum : Math.Min(_minimum, minimum);
        _maximum = _count == 0 ? maximum : Math.Max(_maximum, maximum);
        _sum += sum;
        _count = checked(_count + count);
    }
}
