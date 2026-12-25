// Copyright (c) 2019-2026 Chris Pulman and contributors. All rights reserved.
// Chris Pulman and contributors licenses this file to you under the MIT license.
// See the LICENSE file in the project root for full license information.

using ReactiveDB.UI.Data.Charts;
using ReactiveDB.UI.Data.Results;

namespace ReactiveDB.UI.Tests.Data.Charts;

/// <summary>Computes charts of rows that a test supplies.</summary>
internal static class ChartRows
{
    /// <summary>Creates a source.</summary>
    /// <param name="names">Column names.</param>
    /// <param name="count">Number of rows.</param>
    /// <param name="row">Creates a row.</param>
    /// <returns>The source.</returns>
    internal static ChartSource Of(string[] names, int count, Func<int, object?[]> row)
    {
        return new(names, _ => ReadAsync());

        async IAsyncEnumerable<object?[]> ReadAsync()
        {
            await Task.CompletedTask;
            for (var index = 0; index < count; index++)
            {
                yield return row(index);
            }
        }
    }

    /// <summary>Learns the columns.</summary>
    /// <param name="source">Rows.</param>
    /// <returns>The columns.</returns>
    [System.Runtime.CompilerServices.MethodImpl(System.Runtime.CompilerServices.MethodImplOptions.AggressiveInlining)]
    internal static Task<ChartColumn[]> ProbeAsync(ChartSource source) => ChartProbe.ReadAsync(source.Names, source.Rows(default), default);

    /// <summary>Computes the suggested chart.</summary>
    /// <param name="source">Rows.</param>
    /// <returns>The chart.</returns>
    internal static async Task<ChartModel> SuggestAsync(ChartSource source)
    {
        var columns = await ProbeAsync(source);
        return await ChartBuilder.BuildAsync(new(source.Rows, columns, ChartAdvisor.Suggest(columns)!), default);
    }

    /// <summary>Computes a chart.</summary>
    /// <param name="source">Rows.</param>
    /// <param name="settings">Settings.</param>
    /// <param name="range">Visible part, or null.</param>
    /// <returns>The chart.</returns>
    internal static async Task<ChartModel> BuildAsync(ChartSource source, ChartSettings settings, ChartRange? range = null)
    {
        var columns = await ProbeAsync(source);
        return await ChartBuilder.BuildAsync(new(source.Rows, columns, settings) { Range = range }, default);
    }

    /// <summary>Creates rows in memory.</summary>
    /// <param name="names">Column names.</param>
    /// <param name="rows">Rows.</param>
    /// <returns>The rows as the grid uses them.</returns>
    internal static RowList List(string[] names, params object?[][] rows)
    {
        var list = new RowList(names);
        list.Replace(rows);
        return list;
    }
}
