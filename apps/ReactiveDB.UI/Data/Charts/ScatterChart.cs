// Copyright (c) 2019-2026 Chris Pulman and contributors. All rights reserved.
// Chris Pulman and contributors licenses this file to you under the MIT license.
// See the LICENSE file in the project root for full license information.

namespace ReactiveDB.UI.Data.Charts;

/// <summary>Computes one dot for each row. Many rows are represented by an even sample.</summary>
internal sealed class ScatterChart
{
    /// <summary>Largest number of dots.</summary>
    internal const int MaximumPoints = 5000;

    /// <summary>Dots with their series.</summary>
    private readonly List<(int Series, ChartPoint Point)> _points = [];

    /// <summary>Covered part of the horizontal axis.</summary>
    private readonly ChartDomain _x = new();

    /// <summary>Covered part of the vertical axis.</summary>
    private readonly ChartDomain _y = new();

    /// <summary>Chooses the dots that are kept.</summary>
    private readonly EvenChoice _choice = new(MaximumPoints);

    /// <summary>What to draw.</summary>
    private readonly ChartRequest _request;

    /// <summary>Series of the chart.</summary>
    private readonly ChartSplit _split;

    /// <summary>Place of the current row on the horizontal axis.</summary>
    private double _place;

    /// <summary>Initializes a new instance of the <see cref="ScatterChart"/> class.</summary>
    /// <param name="request">Chart.</param>
    private ScatterChart(ChartRequest request)
    {
        _request = request;
        _split = new(request);
    }

    /// <summary>Computes the chart.</summary>
    /// <param name="request">Chart.</param>
    /// <param name="cancellationToken">Stops the read.</param>
    /// <returns>The chart.</returns>
    internal static async Task<ChartModel> BuildAsync(ChartRequest request, CancellationToken cancellationToken)
    {
        var chart = new ScatterChart(request);
        Action<int, double> add = chart.Add;
        var rows = await ChartScan.RunAsync(request, (row, position) => chart.Read(row, position, add), cancellationToken).ConfigureAwait(false);
        return chart.Finish(rows);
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

    /// <summary>Keeps a dot, or replaces an earlier one with the same chance for every row.</summary>
    /// <param name="series">Series.</param>
    /// <param name="value">Value.</param>
    private void Add(int series, double value)
    {
        _x.Add(_place);
        _y.Add(value);
        var place = _choice.Next();
        if (place == _points.Count)
        {
            _points.Add((series, ChartPoint.At(_place, value)));
        }
        else if (place >= 0)
        {
            _points[place] = (series, ChartPoint.At(_place, value));
        }
    }

    /// <summary>Creates the chart.</summary>
    /// <param name="rows">Number of rows.</param>
    /// <returns>The chart.</returns>
    private ChartModel Finish(long rows)
    {
        var series = new ChartSeries[_split.Names.Count];
        for (var index = 0; index < series.Length; index++)
        {
            var points = new List<ChartPoint>();
            foreach (var (owner, point) in _points)
            {
                if (owner == index)
                {
                    points.Add(point);
                }
            }

            points.Sort(static (left, right) => left.X.CompareTo(right.X));
            series[index] = new(_split.Names[index], [.. points]);
        }

        var x = _x.Axis(_request.X?.Kind ?? AxisKind.Number, _request.X?.Name ?? "Row");
        var isSample = _choice.IsSample;
        return new(_request.Settings, x, _y.Axis(AxisKind.Number, _split.Title(ChartAggregate.None)), series)
        {
            Rows = rows,
            IsCondensed = isSample,
            Note = ChartText.Join(_split.Note, isSample ? $"An even sample of {MaximumPoints:N0} of {_choice.Count:N0} dots is shown." : null),
        };
    }
}
