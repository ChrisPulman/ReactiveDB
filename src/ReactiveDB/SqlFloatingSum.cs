// Copyright (c) 2019-2026 Chris Pulman and contributors. All rights reserved.
// Chris Pulman and contributors licenses this file to you under the MIT license.
// See the LICENSE file in the project root for full license information.

namespace ReactiveDB;

/// <summary>Preserves decimal-domain floating sums with a tail for exceptional magnitudes.</summary>
internal record struct SqlFloatingSum
{
    /// <summary>Ordinary values accumulated in the SQL decimal domain.</summary>
    private decimal _ordinary;

    /// <summary>Floating values requiring extended range or precision.</summary>
    private SqlFloatingTail _tail;

    /// <summary>Gets the completed sum in its appropriate numeric domain.</summary>
    internal readonly object Value => _tail.HasValue ? _tail.Total((double)_ordinary) : (object)_ordinary;

    /// <summary>Accumulates one floating value without discarding exceptional magnitudes.</summary>
    /// <param name="value">Non-null floating input.</param>
    internal void Add(double value)
    {
        if (!_tail.TryAdd(value, false))
        {
            _ordinary += (decimal)value;
        }
    }

    /// <summary>Completes a mean after combining the ordinary sum and floating tail.</summary>
    /// <param name="count">Positive non-null input count.</param>
    /// <returns>The average in the completed numeric domain.</returns>
    [System.Runtime.CompilerServices.MethodImpl(System.Runtime.CompilerServices.MethodImplOptions.AggressiveInlining)]
    internal readonly object Average(long count) => _tail.HasValue ? _tail.Total((double)_ordinary, count) : (object)(_ordinary / count);
}
