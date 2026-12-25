// Copyright (c) 2019-2026 Chris Pulman and contributors. All rights reserved.
// Chris Pulman and contributors licenses this file to you under the MIT license.
// See the LICENSE file in the project root for full license information.

namespace ReactiveDB.UI.Data.Charts;

/// <summary>Everything that is needed to draw a chart. Its size does not depend on the number of rows.</summary>
/// <param name="Settings">What the chart shows.</param>
/// <param name="X">Horizontal axis, or the groups.</param>
/// <param name="Y">Axis of the values.</param>
/// <param name="Series">Marks.</param>
internal sealed record ChartModel(ChartSettings Settings, ChartAxis X, ChartAxis Y, ChartSeries[] Series)
{
    /// <summary>Gets the number of rows that were read.</summary>
    internal long Rows { get; init; }

    /// <summary>Gets a value indicating whether marks stand for several rows, so that a closer look needs the rows again.</summary>
    internal bool IsCondensed { get; init; }

    /// <summary>Gets what the reader should know, such as left out groups, or null.</summary>
    internal string? Note { get; init; }

    /// <summary>Gets a value indicating whether there is something to draw.</summary>
    internal bool IsEmpty => !Array.Exists(Series, static series => Array.Exists(series.Points, static point => point.IsFilled));
}
