// Copyright (c) 2019-2026 Chris Pulman and contributors. All rights reserved.
// Chris Pulman and contributors licenses this file to you under the MIT license.
// See the LICENSE file in the project root for full license information.

namespace ReactiveDB.UI.Data.Charts;

/// <summary>What a chart shows. Columns are named, so that the settings survive another run of the query.</summary>
/// <param name="Kind">Shape.</param>
/// <param name="X">Column of the horizontal axis or of the groups, or null for the position of the row.</param>
/// <param name="Values">Columns with the numbers. Empty when only rows are counted.</param>
/// <param name="Split">Column whose values become separate series, or the vertical grouping of a heat map, or null.</param>
/// <param name="Aggregate">How several rows become one value.</param>
/// <param name="Step">Length of time groups.</param>
/// <param name="IsStacked">Whether series are placed on top of each other.</param>
internal sealed record ChartSettings(
    ChartKind Kind,
    string? X,
    string[] Values,
    string? Split = null,
    ChartAggregate Aggregate = ChartAggregate.None,
    ChartStep Step = ChartStep.Automatic,
    bool IsStacked = false)
{
    /// <summary>Largest number of separate series, which is the number of colors that can be told apart.</summary>
    internal const int MaximumSeries = 8;

    /// <summary>Gets a value indicating whether the rows are grouped before they are drawn.</summary>
    internal bool IsGrouped => Kind is ChartKind.Bar or ChartKind.HorizontalBar or ChartKind.Pie or ChartKind.HeatMap || Aggregate is not ChartAggregate.None;

    /// <summary>Tells whether every column that the chart uses still exists.</summary>
    /// <param name="columns">Columns of the rows.</param>
    /// <returns>Whether the settings fit.</returns>
    internal bool Fits(IReadOnlyList<ChartColumn> columns)
    {
        foreach (var value in Values)
        {
            if (ChartColumn.Find(columns, value) is null)
            {
                return false;
            }
        }

        return (X is null || ChartColumn.Find(columns, X) is not null) && (Split is null || ChartColumn.Find(columns, Split) is not null);
    }
}
