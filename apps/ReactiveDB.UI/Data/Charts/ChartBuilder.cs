// Copyright (c) 2019-2026 Chris Pulman and contributors. All rights reserved.
// Chris Pulman and contributors licenses this file to you under the MIT license.
// See the LICENSE file in the project root for full license information.

namespace ReactiveDB.UI.Data.Charts;

/// <summary>Computes charts from rows with memory that does not depend on their number.</summary>
internal static class ChartBuilder
{
    /// <summary>Reads the rows and computes the marks.</summary>
    /// <param name="request">Rows and settings.</param>
    /// <param name="cancellationToken">Stops the read.</param>
    /// <returns>The chart.</returns>
    internal static Task<ChartModel> BuildAsync(ChartRequest request, CancellationToken cancellationToken) => request.Settings switch
    {
        { Kind: ChartKind.Histogram } => HistogramChart.BuildAsync(request, cancellationToken),
        { Kind: ChartKind.Scatter } => ScatterChart.BuildAsync(request, cancellationToken),
        { Kind: ChartKind.HeatMap } => HeatChart.BuildAsync(request, cancellationToken),
        { Kind: ChartKind.BoxPlot } => BoxChart.BuildAsync(request, cancellationToken),
        { IsGrouped: false } when request.X is not { Kind: AxisKind.Category } => LineChart.BuildAsync(request, cancellationToken),
        _ => GroupChart.BuildAsync(request, cancellationToken),
    };
}
