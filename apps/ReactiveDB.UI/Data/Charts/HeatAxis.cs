// Copyright (c) 2019-2026 Chris Pulman and contributors. All rights reserved.
// Chris Pulman and contributors licenses this file to you under the MIT license.
// See the LICENSE file in the project root for full license information.

namespace ReactiveDB.UI.Data.Charts;

/// <summary>Divides one direction of a heat map into groups.</summary>
/// <param name="column">Column.</param>
internal sealed class HeatAxis(ChartColumn column)
{
    /// <summary>Largest number of names.</summary>
    internal const int MaximumNames = 40;

    /// <summary>Largest number of ranges.</summary>
    internal const int MaximumRanges = 40;

    /// <summary>Names that are counted while reading.</summary>
    private const int MaximumCounted = 20_000;

    /// <summary>Rows by name.</summary>
    private readonly Dictionary<string, long> _names = [];

    /// <summary>Covered part of a continuous column.</summary>
    private readonly ChartDomain _domain = new();

    /// <summary>Position of each name.</summary>
    private readonly Dictionary<string, int> _positions = [];

    /// <summary>Ranges of a continuous column.</summary>
    private ChartBins? _bins;

    /// <summary>Whether every number is whole.</summary>
    private bool _isWhole = column.Kind is AxisKind.Number;

    /// <summary>Gets the axis.</summary>
    internal ChartAxis Axis { get; private set; } = ChartAxis.Of(column.Name, []);

    /// <summary>Gets the number of groups.</summary>
    internal int Count { get; private set; }

    /// <summary>Gets a sentence about left out names, or null.</summary>
    internal string? Note { get; private set; }

    /// <summary>Learns the values of a row.</summary>
    /// <param name="row">Values in column order.</param>
    internal void Learn(object?[] row)
    {
        if (column.Kind is AxisKind.Category)
        {
            var name = ChartValue.Name(ChartValue.Cell(row, column));
            if (_names.Count < MaximumCounted || _names.ContainsKey(name))
            {
                _names[name] = _names.GetValueOrDefault(name) + 1;
            }

            return;
        }

        var place = ChartValue.Place(column, row, 0);
        _domain.Add(place);
        _isWhole &= double.IsNaN(place) || double.IsInteger(place);
    }

    /// <summary>Chooses the groups after every row was seen.</summary>
    internal void Arrange()
    {
        if (column.Kind is AxisKind.Category)
        {
            ArrangeNames();
            return;
        }

        if (_domain.Range is not { } range)
        {
            return;
        }

        _bins = ChartBins.Create(column, range, MaximumRanges, _isWhole);
        Axis = _bins.Axis(column);
        Count = _bins.Count;
    }

    /// <summary>Finds the group of a row.</summary>
    /// <param name="row">Values in column order.</param>
    /// <returns>The position, or -1 when the row is left out.</returns>
    internal int Find(object?[] row)
    {
        if (_bins is null)
        {
            return _positions.GetValueOrDefault(ChartValue.Name(ChartValue.Cell(row, column)), -1);
        }

        var place = ChartValue.Place(column, row, 0);
        return double.IsNaN(place) ? -1 : _bins.Find(place);
    }

    /// <summary>Returns the place of a group.</summary>
    /// <param name="index">Position.</param>
    /// <returns>Its position, or the lower limit of its range.</returns>
    internal double Place(int index) => _bins?.From(index) ?? index;

    /// <summary>Keeps the most frequent names in the order of their text.</summary>
    private void ArrangeNames()
    {
        string[] names = [.. _names.Keys];
        if (names.Length > MaximumNames)
        {
            Array.Sort(names, (left, right) => _names[right].CompareTo(_names[left]));
            Note = $"The {MaximumNames} most frequent of {names.Length:N0} values of {column.Name} are shown.";
            names = names[..MaximumNames];
        }

        Array.Sort(names, StringComparer.CurrentCultureIgnoreCase);
        for (var index = 0; index < names.Length; index++)
        {
            _positions.Add(names[index], index);
        }

        Axis = ChartAxis.Of(column.Name, names);
        Count = names.Length;
    }
}
