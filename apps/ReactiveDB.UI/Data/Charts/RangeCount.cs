// Copyright (c) 2019-2026 Chris Pulman and contributors. All rights reserved.
// Chris Pulman and contributors licenses this file to you under the MIT license.
// See the LICENSE file in the project root for full license information.

using System.Runtime.InteropServices;

namespace ReactiveDB.UI.Data.Charts;

/// <summary>Counts numbers in ranges without knowing the smallest and the largest number before. Ranges grow while numbers arrive.</summary>
/// <param name="isTime">Whether the numbers are seconds since 1970.</param>
internal sealed class RangeCount(bool isTime)
{
    /// <summary>Largest number of ranges in memory.</summary>
    private const int Maximum = 1000;

    /// <summary>Largest position of a range, below which every position is exact.</summary>
    private const double Farthest = 1e15;

    /// <summary>Digits that a new counter keeps of its first number.</summary>
    private const int Digits = 9;

    /// <summary>Base of the decimal system.</summary>
    private const int Ten = 10;

    /// <summary>Tolerance for numbers on the limit of a range, as a part of their position.</summary>
    private const double Tolerance = 1e-15;

    /// <summary>Factors from one second to ten seconds, one minute, ten minutes, one hour, six hours and one day.</summary>
    private static readonly int[] TimeFactors = [10, 6, 10, 6, 6, 4];

    /// <summary>Round numbers of ranges that form one bar.</summary>
    private static readonly int[] Groups = [1, 2, 5, 10, 20, 50, 100, 200, 500, 1000];

    /// <summary>Covered numbers.</summary>
    private readonly ChartDomain _domain = new();

    /// <summary>Rows by position of the range.</summary>
    private Dictionary<long, long> _counts = [];

    /// <summary>Width of a range.</summary>
    private double _width;

    /// <summary>Number of times that the ranges were enlarged.</summary>
    private int _grown;

    /// <summary>Whether every number is whole.</summary>
    private bool _isWhole = true;

    /// <summary>Adds a number.</summary>
    /// <param name="value">Number.</param>
    internal void Add(double value)
    {
        const double smallest = 1e-3;
        if (_width == 0)
        {
            _width = isTime ? 1 : Math.Pow(Ten, Math.Floor(Math.Log10(Math.Max(Math.Abs(value), smallest))) - Digits);
        }

        while (Math.Abs(value) / _width > Farthest)
        {
            Grow();
        }

        _domain.Add(value);
        _isWhole &= double.IsInteger(value);
        CollectionsMarshal.GetValueRefOrAddDefault(_counts, Position(value), out _)++;
        while (_counts.Count > Maximum)
        {
            Grow();
        }
    }

    /// <summary>Creates a histogram.</summary>
    /// <param name="column">Column.</param>
    /// <param name="bars">Largest number of bars.</param>
    /// <returns>The chart, or null without numbers.</returns>
    internal ChartModel? Finish(ChartColumn column, int bars)
    {
        if (_domain.Range is not { } range)
        {
            return null;
        }

        while ((range.Length / _width) + 1 > bars * Maximum || (_isWhole && _width < 1))
        {
            Grow();
        }

        // Enlarged ranges can lie one position beside the exact limits.
        var (from, to) = (double.PositiveInfinity, double.NegativeInfinity);
        foreach (var position in _counts.Keys)
        {
            (from, to) = (Math.Min(from, position), Math.Max(to, position));
        }

        var group = Array.Find(Groups, count => (Math.Floor(to / count) - Math.Floor(from / count)) + 1 <= bars);
        group = group == 0 ? Maximum : group;
        var first = (long)Math.Floor(from / group);
        var last = (long)Math.Floor(to / group);
        var counts = new long[Math.Min(bars + 1, last - first + 1)];
        foreach (var (position, rows) in _counts)
        {
            counts[Math.Min(counts.Length - 1, (long)Math.Floor(position / (double)group) - first)] += rows;
        }

        var width = _width * group;
        return HistogramChart.Finish(new(ChartKind.Histogram, null, [column.Name]), column, new(first * width, width, counts.Length), counts);
    }

    /// <summary>Finds the range of a number.</summary>
    /// <param name="value">Number.</param>
    /// <returns>Its position. The division of a number on the limit can give slightly less.</returns>
    private long Position(double value)
    {
        const double smallest = 1e-9;
        var place = value / _width;
        var nearest = Math.Round(place);
        return (long)(Math.Abs(place - nearest) <= Math.Max(smallest, Math.Abs(place) * Tolerance) ? nearest : Math.Floor(place));
    }

    /// <summary>Combines neighboring ranges.</summary>
    private void Grow()
    {
        var factor = isTime && _grown < TimeFactors.Length ? TimeFactors[_grown] : Ten;
        _grown++;
        _width = isTime || _width >= 1 ? _width * factor : Math.Pow(Ten, Math.Round(Math.Log10(_width)) + 1);
        var counts = new Dictionary<long, long>(_counts.Count);
        foreach (var (position, rows) in _counts)
        {
            CollectionsMarshal.GetValueRefOrAddDefault(counts, (long)Math.Floor(position / (double)factor), out _) += rows;
        }

        _counts = counts;
    }
}
