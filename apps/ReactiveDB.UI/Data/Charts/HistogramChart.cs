// Copyright (c) 2019-2026 Chris Pulman and contributors. All rights reserved.
// Chris Pulman and contributors licenses this file to you under the MIT license.
// See the LICENSE file in the project root for full license information.

namespace ReactiveDB.UI.Data.Charts;

/// <summary>Counts the rows in ranges of one value.</summary>
internal static class HistogramChart
{
    /// <summary>Largest number of ranges.</summary>
    internal const int Bins = 40;

    /// <summary>Computes the chart.</summary>
    /// <param name="request">Chart.</param>
    /// <param name="cancellationToken">Stops the read.</param>
    /// <returns>The chart.</returns>
    internal static async Task<ChartModel> BuildAsync(ChartRequest request, CancellationToken cancellationToken)
    {
        var column = ChartColumn.Find(request.Columns, request.Settings.Values is [var name, ..] ? name : request.Settings.X);
        if (column is null or { Kind: AxisKind.Category })
        {
            return Empty(request, column?.Name ?? string.Empty);
        }

        var domain = new ChartDomain();
        var isWhole = column.Kind is AxisKind.Number;
        var empty = 0L;
        _ = await ChartScan.RunAsync(
            request,
            (row, position) =>
            {
                var place = ChartValue.Place(column, row, position);
                empty += double.IsNaN(place) ? 1 : 0;
                if (request.Range?.Contains(place) != false)
                {
                    domain.Add(place);
                }

                isWhole &= double.IsNaN(place) || double.IsInteger(place);
            },
            cancellationToken).ConfigureAwait(false);
        if (domain.Range is not { } range)
        {
            return Empty(request, column.Name);
        }

        var bins = ChartBins.Create(column, range, Bins, isWhole);
        var counts = new long[bins.Count];
        var rows = await ChartScan.RunAsync(
            request,
            (row, position) =>
            {
                var place = ChartValue.Place(column, row, position);
                var index = double.IsNaN(place) || place < range.From || place > range.To ? -1 : bins.Find(place);
                if (index >= 0)
                {
                    counts[index]++;
                }
            },
            cancellationToken).ConfigureAwait(false);
        var note = empty == 0 ? null : $"{State.StatusText.Rows(empty)} without a value {(empty == 1 ? "is" : "are")} not shown.";
        return Finish(request.Settings, column, bins, counts) with { Rows = rows, IsCondensed = true, Note = note };
    }

    /// <summary>Creates a chart from known counts.</summary>
    /// <param name="settings">Settings.</param>
    /// <param name="column">Column with numbers or times.</param>
    /// <param name="bins">Ranges.</param>
    /// <param name="counts">Rows in each range.</param>
    /// <returns>The chart.</returns>
    internal static ChartModel Finish(ChartSettings settings, ChartColumn column, ChartBins bins, long[] counts)
    {
        var points = new ChartPoint[counts.Length];
        var largest = 0L;
        for (var index = 0; index < points.Length; index++)
        {
            points[index] = new(bins.From(index), counts[index], bins.From(index), bins.From(index + 1), counts[index]);
            largest = Math.Max(largest, counts[index]);
        }

        return new(settings, bins.Axis(column), new(AxisKind.Number, "Rows", 0, Math.Max(1, largest)) { IsWhole = true }, [new("Rows", points)]);
    }

    /// <summary>Creates a chart without marks.</summary>
    /// <param name="request">Chart.</param>
    /// <param name="title">Column name.</param>
    /// <returns>The chart.</returns>
    private static ChartModel Empty(ChartRequest request, string title) =>
        new(request.Settings, new(AxisKind.Number, title, 0, 1), new(AxisKind.Number, "Rows", 0, 1), []) { Note = "Choose a column with numbers or dates." };
}
