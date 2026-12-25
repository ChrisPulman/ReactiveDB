// Copyright (c) 2019-2026 Chris Pulman and contributors. All rights reserved.
// Chris Pulman and contributors licenses this file to you under the MIT license.
// See the LICENSE file in the project root for full license information.

namespace ReactiveDB.UI.Data.Charts;

/// <summary>Rows and settings of a chart that has to be computed.</summary>
/// <param name="Rows">Reads all rows from the start. It can be called more than once.</param>
/// <param name="Columns">Columns of the rows.</param>
/// <param name="Settings">What the chart shows.</param>
internal sealed record ChartRequest(Func<CancellationToken, IAsyncEnumerable<object?[]>> Rows, IReadOnlyList<ChartColumn> Columns, ChartSettings Settings)
{
    /// <summary>Gets the visible part, or null for everything.</summary>
    internal ChartRange? Range { get; init; }

    /// <summary>Gets the receiver of the number of rows read so far, or null.</summary>
    internal IProgress<long>? Progress { get; init; }

    /// <summary>Gets the column of the horizontal axis, or null for the position of the row.</summary>
    internal ChartColumn? X => ChartColumn.Find(Columns, Settings.X);

    /// <summary>Gets the column that separates the series, or null.</summary>
    internal ChartColumn? Split => ChartColumn.Find(Columns, Settings.Split);

    /// <summary>Gets the columns with numbers.</summary>
    internal ChartColumn[] Values => FindValues();

    /// <summary>Finds the columns with numbers.</summary>
    /// <returns>As many as there are colors.</returns>
    private ChartColumn[] FindValues()
    {
        var values = new List<ChartColumn>(Settings.Values.Length);
        foreach (var name in Settings.Values)
        {
            if (ChartColumn.Find(Columns, name) is { } column && values.Count < ChartSettings.MaximumSeries)
            {
                values.Add(column);
            }
        }

        return [.. values];
    }
}
