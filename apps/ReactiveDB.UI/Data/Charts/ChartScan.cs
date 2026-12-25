// Copyright (c) 2019-2026 Chris Pulman and contributors. All rights reserved.
// Chris Pulman and contributors licenses this file to you under the MIT license.
// See the LICENSE file in the project root for full license information.

namespace ReactiveDB.UI.Data.Charts;

/// <summary>Reads the rows of a chart once from the start.</summary>
internal static class ChartScan
{
    /// <summary>Rows between two progress reports.</summary>
    private const int Interval = 8192;

    /// <summary>Chooses the length of time that forms a group.</summary>
    /// <param name="request">Chart.</param>
    /// <param name="column">Column with times.</param>
    /// <param name="maximum">Largest number of groups when the length is chosen automatically.</param>
    /// <param name="cancellationToken">Stops the read.</param>
    /// <returns>The chosen length, or one that fits the covered time and is not shorter than the distance between the times.</returns>
    internal static async Task<ChartStep> StepAsync(ChartRequest request, ChartColumn column, int maximum, CancellationToken cancellationToken)
    {
        if (request.Settings.Step is not ChartStep.Automatic)
        {
            return request.Settings.Step;
        }

        var domain = request.Range ?? await DomainAsync(request, column, cancellationToken).ConfigureAwait(false);
        var shortest = ChartTime.Fit(domain?.Length ?? 0, maximum);
        return column.Rhythm > shortest ? column.Rhythm : shortest;
    }

    /// <summary>Reads every row.</summary>
    /// <param name="request">Chart.</param>
    /// <param name="add">Receives the values and the position of each row.</param>
    /// <param name="cancellationToken">Stops the read.</param>
    /// <returns>The number of rows.</returns>
    internal static async Task<long> RunAsync(ChartRequest request, Action<object?[], long> add, CancellationToken cancellationToken)
    {
        var count = 0L;
        await foreach (var row in request.Rows(cancellationToken).WithCancellation(cancellationToken).ConfigureAwait(false))
        {
            add(row, count);
            count++;
            if (count % Interval != 0)
            {
                continue;
            }

            cancellationToken.ThrowIfCancellationRequested();
            request.Progress?.Report(count);
        }

        return count;
    }

    /// <summary>Finds the smallest and largest place on an axis.</summary>
    /// <param name="request">Chart.</param>
    /// <param name="column">Column, or null for the position of the row.</param>
    /// <param name="cancellationToken">Stops the read.</param>
    /// <returns>The covered part, or null when every value is missing.</returns>
    internal static async Task<ChartRange?> DomainAsync(ChartRequest request, ChartColumn? column, CancellationToken cancellationToken)
    {
        var domain = new ChartDomain();
        _ = await RunAsync(request, (row, position) => domain.Add(ChartValue.Place(column, row, position)), cancellationToken).ConfigureAwait(false);
        return domain.Range;
    }
}
