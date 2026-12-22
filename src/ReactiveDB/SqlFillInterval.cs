// Copyright (c) 2019-2026 Chris Pulman and contributors. All rights reserved.
// Chris Pulman and contributors licenses this file to you under the MIT license.
// See the LICENSE file in the project root for full license information.

namespace ReactiveDB;

/// <summary>Interpolates independently stored calendar interval components.</summary>
internal static class SqlFillInterval
{
    /// <summary>Interpolates each component with exact integer arithmetic and even midpoint rounding.</summary>
    /// <param name="a">Left sample.</param>
    /// <param name="b">Right sample.</param>
    /// <param name="x">Target coordinate.</param>
    /// <param name="left">Left coordinate.</param>
    /// <param name="right">Right coordinate.</param>
    /// <returns>The interpolated calendar components.</returns>
    internal static Interval Interpolate(Interval a, Interval b, decimal x, decimal left, decimal right) => new(
        (int)SqlFillWide.Interpolate(a.Months, b.Months, x, left, right),
        (int)SqlFillWide.Interpolate(a.Days, b.Days, x, left, right),
        (long)SqlFillWide.Interpolate(a.Microseconds, b.Microseconds, x, left, right));

    /// <summary>Gets the exact comparison coordinate using thirty days per month.</summary>
    /// <param name="value">The ordering interval.</param>
    /// <returns>The interval comparison magnitude in microseconds.</returns>
    internal static decimal Coordinate(Interval value) => (decimal)value.Magnitude;
}
