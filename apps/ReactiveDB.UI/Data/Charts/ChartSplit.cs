// Copyright (c) 2019-2026 Chris Pulman and contributors. All rights reserved.
// Chris Pulman and contributors licenses this file to you under the MIT license.
// See the LICENSE file in the project root for full license information.

namespace ReactiveDB.UI.Data.Charts;

/// <summary>Assigns the numbers of a row to the series of a chart.</summary>
internal sealed class ChartSplit
{
    /// <summary>Left out names that are counted one by one.</summary>
    private const int MaximumCounted = 1000;

    /// <summary>Column that separates the series, or null.</summary>
    private readonly ChartColumn? _split;

    /// <summary>Columns with numbers.</summary>
    private readonly ChartColumn[] _values;

    /// <summary>Whether missing numbers count as rows.</summary>
    private readonly bool _counts;

    /// <summary>Series by the value of the separating column.</summary>
    private readonly Dictionary<string, int> _positions = [];

    /// <summary>Series that did not fit.</summary>
    private readonly HashSet<string> _omitted = [];

    /// <summary>Initializes a new instance of the <see cref="ChartSplit"/> class.</summary>
    /// <param name="request">Chart.</param>
    internal ChartSplit(ChartRequest request)
    {
        _split = request.Split;
        _values = request.Values;
        _counts = _values.Length == 0;
    }

    /// <summary>Gets the names of the series in the order of their first row.</summary>
    internal List<string> Names { get; } = [];

    /// <summary>Gets a sentence about left out series, or null.</summary>
    internal string? Note => _omitted.Count switch
    {
        0 => null,
        MaximumCounted => $"Only the first {ChartSettings.MaximumSeries} of many series are shown.",
        var omitted => $"Only the first {ChartSettings.MaximumSeries} of {omitted + ChartSettings.MaximumSeries:N0} series are shown.",
    };

    /// <summary>Gets the title of the axis with the numbers.</summary>
    /// <param name="aggregate">How numbers are combined.</param>
    /// <returns>Text such as <c>Sum of amount</c>.</returns>
    internal string Title(ChartAggregate aggregate) => _values switch
    {
        [] => "Rows",
        [var only] => ChartText.Measure(aggregate, only.Name),
        _ => ChartText.Measure(aggregate, string.Join(", ", Array.ConvertAll(_values, static column => column.Name))),
    };

    /// <summary>Passes the numbers of a row to their series.</summary>
    /// <param name="row">Values in column order.</param>
    /// <param name="add">Receives the series and the number.</param>
    internal void Add(object?[] row, Action<int, double> add)
    {
        if (_split is null)
        {
            AddColumns(row, add);
            return;
        }

        var series = Position(ChartValue.Name(ChartValue.Cell(row, _split)));
        var value = _counts ? 1 : ChartValue.Number(ChartValue.Cell(row, _values[0]));
        if (series >= 0 && !double.IsNaN(value))
        {
            add(series, value);
        }
    }

    /// <summary>Passes each number as a series of its own.</summary>
    /// <param name="row">Values in column order.</param>
    /// <param name="add">Receives the series and the number.</param>
    private void AddColumns(object?[] row, Action<int, double> add)
    {
        if (Names.Count == 0)
        {
            Names.AddRange(_counts ? ["Rows"] : Array.ConvertAll(_values, static column => column.Name));
        }

        if (_counts)
        {
            add(0, 1);
            return;
        }

        for (var index = 0; index < _values.Length; index++)
        {
            var value = ChartValue.Number(ChartValue.Cell(row, _values[index]));
            if (!double.IsNaN(value))
            {
                add(index, value);
            }
        }
    }

    /// <summary>Finds or adds a series.</summary>
    /// <param name="name">Value of the separating column.</param>
    /// <returns>Its position, or -1 when there are too many.</returns>
    private int Position(string name)
    {
        if (_positions.TryGetValue(name, out var position))
        {
            return position;
        }

        if (Names.Count == ChartSettings.MaximumSeries)
        {
            _ = _omitted.Count < MaximumCounted && _omitted.Add(name);
            return -1;
        }

        position = Names.Count;
        Names.Add(name);
        _positions.Add(name, position);
        return position;
    }
}
