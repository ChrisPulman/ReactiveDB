// Copyright (c) 2019-2026 Chris Pulman and contributors. All rights reserved.
// Chris Pulman and contributors licenses this file to you under the MIT license.
// See the LICENSE file in the project root for full license information.

using ReactiveDB.UI.Data.Charts;

namespace ReactiveDB.UI.State.Charts;

/// <summary>Rows of a tile after one run of its query.</summary>
/// <param name="Columns">Column names.</param>
/// <param name="Rows">First rows, or the last ones for a number.</param>
/// <param name="IsPart">Whether the query has more rows.</param>
/// <param name="Duration">Time of the query.</param>
internal sealed record TileResult(string[] Columns, object?[][] Rows, bool IsPart, TimeSpan Duration)
{
    /// <summary>Gets the meaning of the columns of a chart, or an empty list for other tiles.</summary>
    internal ChartColumn[] Meaning { get; init; } = [];

    /// <summary>Gets the chart, or null for other tiles.</summary>
    internal ChartModel? Chart { get; init; }

    /// <summary>Gets the text of the number, or null for other tiles and missing values.</summary>
    internal string? Number { get; init; }

    /// <summary>Gets the present number, or null when the tile shows something else.</summary>
    internal double? Value { get; init; }

    /// <summary>Gets the numbers over time, or an empty list.</summary>
    internal IReadOnlyList<double> Trend { get; init; } = [];
}
