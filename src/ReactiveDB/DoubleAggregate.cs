// Copyright (c) 2019-2026 Chris Pulman and contributors. All rights reserved.
// Chris Pulman and contributors licenses this file to you under the MIT license.
// See the LICENSE file in the project root for full license information.

namespace ReactiveDB;

/// <summary>Running SUM, COUNT, MIN and MAX state for doubles that keeps the first of equal extremes.</summary>
internal record struct DoubleAggregate
{
    /// <summary>Running sum in logical order.</summary>
    private double _sum;

    /// <summary>Number of non-null inputs.</summary>
    private long _count;

    /// <summary>Smallest input under SQL ordering.</summary>
    private double _minimum;

    /// <summary>Largest input under SQL ordering.</summary>
    private double _maximum;

    /// <summary>Gets the running sum.</summary>
    internal readonly double Sum => _sum;

    /// <summary>Gets the materialized statistics.</summary>
    internal readonly DoubleReduction Result => new(_sum, _count, _count == 0 ? null : _minimum, _count == 0 ? null : _maximum);

    /// <summary>Adds one non-null input.</summary>
    /// <param name="value">Input value.</param>
    [System.Runtime.CompilerServices.MethodImpl(System.Runtime.CompilerServices.MethodImplOptions.AggressiveInlining)]
    internal void Add(double value) => Advance(_sum + value, 1, value, value);

    /// <summary>Advances past following inputs.</summary>
    /// <param name="sum">Running sum after adding the inputs in logical order.</param>
    /// <param name="count">Number of inputs, at least one.</param>
    /// <param name="minimum">First smallest input.</param>
    /// <param name="maximum">First largest input.</param>
    internal void Advance(double sum, long count, double minimum, double maximum)
    {
        _minimum = _count == 0 || DoubleVectorKernel.Order(minimum, _minimum) < 0 ? minimum : _minimum;
        _maximum = _count == 0 || DoubleVectorKernel.Order(maximum, _maximum) > 0 ? maximum : _maximum;
        _sum = sum;
        _count = checked(_count + count);
    }
}
