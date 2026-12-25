// Copyright (c) 2019-2026 Chris Pulman and contributors. All rights reserved.
// Chris Pulman and contributors licenses this file to you under the MIT license.
// See the LICENSE file in the project root for full license information.

namespace ReactiveDB.UI.Data.Charts;

/// <summary>Computes colored cells for two groupings.</summary>
internal static class HeatChart
{
    /// <summary>Computes the chart. The marks of the only series are its rows of cells, from left to right and from the first vertical group to the last.</summary>
    /// <param name="request">Chart.</param>
    /// <param name="cancellationToken">Stops the read.</param>
    /// <returns>The chart. The value of a mark is in <see cref="ChartPoint.High"/> and its vertical place in <see cref="ChartPoint.Y"/>.</returns>
    internal static async Task<ChartModel> BuildAsync(ChartRequest request, CancellationToken cancellationToken)
    {
        if (request.X is not { } first || request.Split is not { } second)
        {
            return new(request.Settings, ChartAxis.Of(string.Empty, []), ChartAxis.Of(string.Empty, []), []) { Note = "Choose two columns to compare." };
        }

        var (x, y) = (new HeatAxis(first), new HeatAxis(second));
        _ = await ChartScan.RunAsync(
            request,
            (row, _) =>
            {
                x.Learn(row);
                y.Learn(row);
            },
            cancellationToken).ConfigureAwait(false);
        x.Arrange();
        y.Arrange();
        var cells = new ChartTotal?[x.Count * y.Count];
        var value = request.Values is [var only, ..] && request.Settings.Aggregate is not ChartAggregate.Count ? only : null;
        var rows = await ChartScan.RunAsync(request, (row, _) => Add(cells, x, y, value, row), cancellationToken).ConfigureAwait(false);
        var aggregate = value is null ? ChartAggregate.Count : request.Settings.Aggregate;
        var points = new List<ChartPoint>(cells.Length);
        for (var index = 0; index < cells.Length; index++)
        {
            if (cells[index] is not { } total)
            {
                continue;
            }

            var number = total.Value(aggregate);
            points.Add(new(x.Place(index % x.Count), y.Place(index / x.Count), number, number, total.Count));
        }

        var title = value is null ? "Rows" : ChartText.Measure(aggregate, value.Name);
        return new(request.Settings, x.Axis, y.Axis, [new(title, [.. points])]) { Rows = rows, Note = ChartText.Join(x.Note, y.Note) };
    }

    /// <summary>Adds a row to its cell.</summary>
    /// <param name="cells">Cells.</param>
    /// <param name="x">Horizontal groups.</param>
    /// <param name="y">Vertical groups.</param>
    /// <param name="value">Column with numbers, or null to count rows.</param>
    /// <param name="row">Values in column order.</param>
    private static void Add(ChartTotal?[] cells, HeatAxis x, HeatAxis y, ChartColumn? value, object?[] row)
    {
        var (column, line) = (x.Find(row), y.Find(row));
        var number = value is null ? 1 : ChartValue.Number(ChartValue.Cell(row, value));
        if (column < 0 || line < 0 || double.IsNaN(number))
        {
            return;
        }

        var total = cells[(line * x.Count) + column] ??= new();
        total.Add(number);
    }
}
