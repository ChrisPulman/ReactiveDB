// Copyright (c) 2019-2026 Chris Pulman and contributors. All rights reserved.
// Chris Pulman and contributors licenses this file to you under the MIT license.
// See the LICENSE file in the project root for full license information.

namespace ReactiveDB.UI.Data.Charts;

/// <summary>Shapes that a chart can have.</summary>
internal enum ChartKind
{
    /// <summary>Connected values, for changes over time.</summary>
    Line = 0,

    /// <summary>Connected values with a filled area below.</summary>
    Area = 1,

    /// <summary>One column for each group.</summary>
    Bar = 2,

    /// <summary>One horizontal bar for each group, for long names.</summary>
    HorizontalBar = 3,

    /// <summary>One dot for each row.</summary>
    Scatter = 4,

    /// <summary>Shares of a whole with few parts.</summary>
    Pie = 5,

    /// <summary>Number of rows in ranges of one value.</summary>
    Histogram = 6,

    /// <summary>Colored cells for two groupings.</summary>
    HeatMap = 7,

    /// <summary>Spread of the values in each group.</summary>
    BoxPlot = 8,
}
