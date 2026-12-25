// Copyright (c) 2019-2026 Chris Pulman and contributors. All rights reserved.
// Chris Pulman and contributors licenses this file to you under the MIT license.
// See the LICENSE file in the project root for full license information.

namespace ReactiveDB.UI.Data.Charts;

/// <summary>Finds the smallest and largest of many numbers.</summary>
internal sealed class ChartDomain
{
    /// <summary>Space around a single value, as a share of it.</summary>
    private const double Share = 0.5;

    /// <summary>Smallest number.</summary>
    private double _minimum = double.PositiveInfinity;

    /// <summary>Largest number.</summary>
    private double _maximum = double.NegativeInfinity;

    /// <summary>Gets the covered part, or null before a number was added.</summary>
    internal ChartRange? Range => _minimum > _maximum ? null : new(_minimum, _maximum);

    /// <summary>Adds a number. Missing ones are ignored.</summary>
    /// <param name="value">Number, or not a number.</param>
    internal void Add(double value)
    {
        if (double.IsNaN(value))
        {
            return;
        }

        _minimum = Math.Min(_minimum, value);
        _maximum = Math.Max(_maximum, value);
    }

    /// <summary>Creates an axis of the numbers.</summary>
    /// <param name="kind">Kind of axis.</param>
    /// <param name="title">What the numbers are.</param>
    /// <param name="isFromZero">Whether zero is part of the axis, so that the length of a mark shows its value.</param>
    /// <returns>The axis.</returns>
    internal ChartAxis Axis(AxisKind kind, string title, bool isFromZero = false)
    {
        var (low, high) = Range is { } range ? (range.From, range.To) : (0, 1);
        if (isFromZero)
        {
            (low, high) = (Math.Min(0, low), Math.Max(0, high));
        }

        if (high <= low)
        {
            var space = low == 0 ? 1 : Math.Abs(low) * Share;
            (low, high) = isFromZero && low == 0 ? (0, 1) : (low - space, high + space);
        }

        return new(kind, title, low, high);
    }
}
