// Copyright (c) 2019-2026 Chris Pulman and contributors. All rights reserved.
// Chris Pulman and contributors licenses this file to you under the MIT license.
// See the LICENSE file in the project root for full license information.

namespace ReactiveDB.UI.Data.Charts;

/// <summary>Combines the values of one group.</summary>
internal sealed class ChartTotal
{
    /// <summary>Gets the number of values.</summary>
    internal long Count { get; private set; }

    /// <summary>Gets the total.</summary>
    internal double Sum { get; private set; }

    /// <summary>Gets the smallest value.</summary>
    internal double Minimum { get; private set; } = double.PositiveInfinity;

    /// <summary>Gets the largest value.</summary>
    internal double Maximum { get; private set; } = double.NegativeInfinity;

    /// <summary>Adds a value.</summary>
    /// <param name="value">Number.</param>
    internal void Add(double value)
    {
        Count++;
        Sum += value;
        Minimum = Math.Min(Minimum, value);
        Maximum = Math.Max(Maximum, value);
    }

    /// <summary>Adds the values of another group.</summary>
    /// <param name="other">Group.</param>
    internal void Add(ChartTotal other)
    {
        Count += other.Count;
        Sum += other.Sum;
        Minimum = Math.Min(Minimum, other.Minimum);
        Maximum = Math.Max(Maximum, other.Maximum);
    }

    /// <summary>Returns the combined value.</summary>
    /// <param name="aggregate">How to combine.</param>
    /// <returns>The number, or not a number without values.</returns>
    internal double Value(ChartAggregate aggregate) => (aggregate, Count) switch
    {
        (ChartAggregate.Count, _) => Count,
        (_, 0) => double.NaN,
        (ChartAggregate.Average, _) => Sum / Count,
        (ChartAggregate.Minimum, _) => Minimum,
        (ChartAggregate.Maximum, _) => Maximum,
        _ => Sum,
    };

    /// <summary>Creates a mark.</summary>
    /// <param name="x">Position.</param>
    /// <param name="aggregate">How to combine.</param>
    /// <returns>The mark.</returns>
    internal ChartPoint Point(double x, ChartAggregate aggregate)
    {
        var value = Value(aggregate);
        return new(x, value, value, value, Count);
    }
}
