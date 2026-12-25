// Copyright (c) 2019-2026 Chris Pulman and contributors. All rights reserved.
// Chris Pulman and contributors licenses this file to you under the MIT license.
// See the LICENSE file in the project root for full license information.

namespace ReactiveDB.UI.Data.Charts;

/// <summary>Computes lines and areas that show every value. Many values are condensed to the smallest, largest and mean value of narrow columns.</summary>
internal sealed class LineChart
{
    /// <summary>Values of all series that are drawn one by one.</summary>
    internal const int MaximumPoints = 6000;

    /// <summary>Columns of a condensed line. They are about as narrow as a pixel.</summary>
    internal const int Columns = 1600;

    /// <summary>Values of each series, until there are too many.</summary>
    private readonly List<List<ChartPoint>> _points = [];

    /// <summary>Condensed columns of each series.</summary>
    private readonly List<ChartTotal?[]> _totals = [];

    /// <summary>Covered part of the horizontal axis.</summary>
    private readonly ChartDomain _x = new();

    /// <summary>Covered part of the vertical axis.</summary>
    private readonly ChartDomain _y = new();

    /// <summary>What to draw.</summary>
    private readonly ChartRequest _request;

    /// <summary>Series of the chart.</summary>
    private readonly ChartSplit _split;

    /// <summary>Number of kept values.</summary>
    private int _count;

    /// <summary>Place of the current row on the horizontal axis.</summary>
    private double _place;

    /// <summary>Narrow column of the current row.</summary>
    private int _column;

    /// <summary>Whether there are too many values to keep.</summary>
    private bool _isFull;

    /// <summary>Initializes a new instance of the <see cref="LineChart"/> class.</summary>
    /// <param name="request">Chart.</param>
    private LineChart(ChartRequest request)
    {
        _request = request;
        _split = new(request);
    }

    /// <summary>Gets the horizontal axis. It is complete after the first read.</summary>
    private ChartAxis Axis
    {
        get
        {
            var axis = _x.Axis(_request.X?.Kind ?? AxisKind.Number, _request.X?.Name ?? "Row");
            return _request.Range is { } range ? axis with { Minimum = range.From, Maximum = range.To } : axis;
        }
    }

    /// <summary>Computes the chart.</summary>
    /// <param name="request">Chart.</param>
    /// <param name="cancellationToken">Stops the read.</param>
    /// <returns>The chart.</returns>
    internal static async Task<ChartModel> BuildAsync(ChartRequest request, CancellationToken cancellationToken)
    {
        var chart = new LineChart(request);
        Action<int, double> keep = chart.Keep;
        var rows = await ChartScan.RunAsync(request, (row, position) => chart.Read(row, position, keep), cancellationToken).ConfigureAwait(false);
        if (chart._isFull)
        {
            var axis = chart.Axis;
            Action<int, double> condense = chart.Condense;
            _ = await ChartScan.RunAsync(request, (row, position) => chart.Read(row, position, axis, condense), cancellationToken).ConfigureAwait(false);
        }

        return chart.Finish(rows);
    }

    /// <summary>Sorts the values from left to right.</summary>
    /// <param name="points">Values in the order of the rows.</param>
    /// <returns>Sorted values.</returns>
    private static ChartPoint[] Sorted(List<ChartPoint> points)
    {
        points.Sort(static (left, right) => left.X.CompareTo(right.X));
        return [.. points];
    }

    /// <summary>Creates the marks of narrow columns.</summary>
    /// <param name="totals">Columns.</param>
    /// <param name="axis">Horizontal axis.</param>
    /// <returns>Marks at the centers of the columns with values.</returns>
    private static ChartPoint[] Condensed(ChartTotal?[] totals, ChartAxis axis)
    {
        const double center = 0.5;
        var points = new List<ChartPoint>(totals.Length);
        for (var column = 0; column < totals.Length; column++)
        {
            if (totals[column] is { } total)
            {
                points.Add(new(axis.Minimum + ((column + center) * axis.Length / totals.Length), total.Value(ChartAggregate.Average), total.Minimum, total.Maximum, total.Count));
            }
        }

        return [.. points];
    }

    /// <summary>Passes the visible values of a row on.</summary>
    /// <param name="row">Values in column order.</param>
    /// <param name="position">Position of the row.</param>
    /// <param name="add">Receives the series and the value.</param>
    private void Read(object?[] row, long position, Action<int, double> add)
    {
        _place = ChartValue.Place(_request.X, row, position);
        if (!double.IsNaN(_place) && _request.Range?.Contains(_place) != false)
        {
            _split.Add(row, add);
        }
    }

    /// <summary>Passes the visible values of a row on with their narrow column.</summary>
    /// <param name="row">Values in column order.</param>
    /// <param name="position">Position of the row.</param>
    /// <param name="axis">Horizontal axis.</param>
    /// <param name="add">Receives the series and the value.</param>
    private void Read(object?[] row, long position, ChartAxis axis, Action<int, double> add)
    {
        var place = ChartValue.Place(_request.X, row, position);
        if (double.IsNaN(place) || place < axis.Minimum || place > axis.Maximum)
        {
            return;
        }

        _column = Math.Min(Columns - 1, (int)((place - axis.Minimum) / axis.Length * Columns));
        _split.Add(row, add);
    }

    /// <summary>Keeps a value while there are few.</summary>
    /// <param name="series">Series.</param>
    /// <param name="value">Value.</param>
    private void Keep(int series, double value)
    {
        _x.Add(_place);
        _y.Add(value);
        _count++;
        if (_count > MaximumPoints)
        {
            _isFull = true;
            _points.Clear();
            return;
        }

        while (_points.Count <= series)
        {
            _points.Add([]);
        }

        _points[series].Add(ChartPoint.At(_place, value));
    }

    /// <summary>Adds a value to its narrow column.</summary>
    /// <param name="series">Series.</param>
    /// <param name="value">Value.</param>
    private void Condense(int series, double value)
    {
        while (_totals.Count <= series)
        {
            _totals.Add(new ChartTotal?[Columns]);
        }

        var total = _totals[series][_column] ??= new();
        total.Add(value);
    }

    /// <summary>Creates the chart.</summary>
    /// <param name="rows">Number of rows.</param>
    /// <returns>The chart.</returns>
    private ChartModel Finish(long rows)
    {
        var settings = _request.Settings with { IsStacked = false };
        var x = Axis;
        var y = _y.Axis(AxisKind.Number, _split.Title(settings.Aggregate), settings.Kind is ChartKind.Area) with { IsWhole = settings.Aggregate is ChartAggregate.Count };
        var series = new ChartSeries[_isFull ? _totals.Count : _points.Count];
        for (var index = 0; index < series.Length; index++)
        {
            series[index] = new(_split.Names[index], _isFull ? Condensed(_totals[index], x) : Sorted(_points[index]));
        }

        var note = _isFull ? "The band shows the smallest and largest value of each step, the line their average." : null;
        return new(settings, x, y, series) { Rows = rows, IsCondensed = _isFull, Note = ChartText.Join(_split.Note, note) };
    }
}
