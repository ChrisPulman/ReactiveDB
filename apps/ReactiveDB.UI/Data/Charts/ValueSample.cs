// Copyright (c) 2019-2026 Chris Pulman and contributors. All rights reserved.
// Chris Pulman and contributors licenses this file to you under the MIT license.
// See the LICENSE file in the project root for full license information.

namespace ReactiveDB.UI.Data.Charts;

/// <summary>Keeps an even sample of many numbers to estimate quartiles. Few numbers give exact ones.</summary>
/// <param name="capacity">Largest number of kept values.</param>
internal sealed class ValueSample(int capacity = ValueSample.Capacity)
{
    /// <summary>Usual number of kept values.</summary>
    internal const int Capacity = 2000;

    /// <summary>Share of the rows below the lower quartile.</summary>
    private const double Quarter = 0.25;

    /// <summary>Kept values.</summary>
    private readonly List<double> _values = [];

    /// <summary>Chooses the values that are kept.</summary>
    private readonly EvenChoice _choice = new(capacity);

    /// <summary>Gets the number of values.</summary>
    internal long Count => _choice.Count;

    /// <summary>Gets the smallest value.</summary>
    internal double Minimum { get; private set; } = double.PositiveInfinity;

    /// <summary>Gets the largest value.</summary>
    internal double Maximum { get; private set; } = double.NegativeInfinity;

    /// <summary>Gets a value indicating whether some values were not kept.</summary>
    internal bool IsSample => _choice.IsSample;

    /// <summary>Finds the values that divide sorted numbers into four equal parts.</summary>
    /// <param name="count">Number of values.</param>
    /// <param name="read">Reads the value at a position from zero.</param>
    /// <returns>Lower quartile, median and upper quartile, or not a number without values.</returns>
    internal static (double Lower, double Median, double Upper) Quartiles(long count, Func<long, double> read)
    {
        return count == 0 ? (double.NaN, double.NaN, double.NaN) : (At(Quarter), At(Quarter + Quarter), At(1 - Quarter));

        double At(double share)
        {
            var place = share * (count - 1);
            var index = (long)place;
            var value = read(index);
            return index + 1 < count ? value + ((place - index) * (read(index + 1) - value)) : value;
        }
    }

    /// <summary>Adds a value.</summary>
    /// <param name="value">Number.</param>
    internal void Add(double value)
    {
        Minimum = Math.Min(Minimum, value);
        Maximum = Math.Max(Maximum, value);
        var place = _choice.Next();
        if (place == _values.Count)
        {
            _values.Add(value);
        }
        else if (place >= 0)
        {
            _values[place] = value;
        }
    }

    /// <summary>Estimates the values that divide the rows into four equal parts.</summary>
    /// <returns>Lower quartile, median and upper quartile, or not a number without values.</returns>
    internal (double Lower, double Median, double Upper) Quartiles()
    {
        double[] sorted = [.. _values];
        Array.Sort(sorted);
        return Quartiles(sorted.Length, index => sorted[index]);
    }
}
