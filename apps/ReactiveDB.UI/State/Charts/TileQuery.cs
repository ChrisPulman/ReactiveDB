// Copyright (c) 2019-2026 Chris Pulman and contributors. All rights reserved.
// Chris Pulman and contributors licenses this file to you under the MIT license.
// See the LICENSE file in the project root for full license information.

using ReactiveDB.UI.Data;
using ReactiveDB.UI.Data.Charts;
using ReactiveDB.UI.Data.Links;
using ReactiveDB.UI.Data.Native;
using ReactiveDB.UI.Data.Results;

namespace ReactiveDB.UI.State.Charts;

/// <summary>Runs the query of a tile with a limited number of rows.</summary>
internal static class TileQuery
{
    /// <summary>Largest number of points of a trend.</summary>
    internal const int TrendLength = 60;

    /// <summary>Rows of a small grid.</summary>
    private const int FewRows = 500;

    /// <summary>Rows of a chart.</summary>
    private const int ChartRows = 10_000;

    /// <summary>Checks the query of a tile. A dashboard file from another person must not change data.</summary>
    /// <param name="session">Source, or null when it is not open.</param>
    /// <param name="sql">Query.</param>
    /// <returns>A problem, or null.</returns>
    internal static string? Problem(IDataSession? session, string sql) => SqlScript.Split(sql).Count switch
    {
        0 => "Write a query.",
        1 when session is LinkSession link => link.Find(sql) is { IsCommand: false, SupportsSnapshots: true }
            ? null
            : "Choose a shared query that supports live results.",
        1 when SafeQuery.Applies(session, sql) => null,
        1 => "A tile can only read data.",
        _ => "Use one query for each tile.",
    };

    /// <summary>Runs a query.</summary>
    /// <param name="tile">Tile.</param>
    /// <param name="session">Source.</param>
    /// <param name="snapshot">State of a ReactiveDB database that all tiles of one refresh share, or null.</param>
    /// <param name="cancellationToken">Stops the query.</param>
    /// <returns>The rows with their number or chart.</returns>
    /// <exception cref="InputException">The query does more than read data.</exception>
    internal static async Task<TileResult> RunAsync(DashboardTile tile, IDataSession session, DatabaseSnapshot? snapshot, CancellationToken cancellationToken)
    {
        if (Problem(session, tile.Sql) is { } problem)
        {
            throw new InputException(problem);
        }

        if (session is LinkSession link)
        {
            // Even a one-off preview must use a subscription. The server can change
            // the operation after discovery, and a tile must never run a command.
            await using var watch = link.WatchQueryAsync(tile.Sql, cancellationToken).GetAsyncEnumerator(cancellationToken);
            if (!await watch.MoveNextAsync().ConfigureAwait(false))
            {
                throw new InputException("The shared query ended before sending rows.");
            }

            return await FromObservationAsync(tile, watch.Current, link.Find(tile.Sql)?.Columns ?? [], cancellationToken).ConfigureAwait(false);
        }

        var started = TimeProvider.System.GetTimestamp();
        var result = await ReadAsync(tile, session, snapshot, cancellationToken).ConfigureAwait(false);
        result = result with { Duration = TimeProvider.System.GetElapsedTime(started) };
        return tile.Kind switch
        {
            TileKind.Chart => await DrawAsync(tile, result, cancellationToken).ConfigureAwait(false),
            TileKind.Number => Measure(result),
            _ => result,
        };
    }

    /// <summary>Builds a tile from pushed rows without executing another operation.</summary>
    /// <param name="tile">Tile settings.</param>
    /// <param name="observation">Committed remote result.</param>
    /// <param name="columns">Declared names and SQL types.</param>
    /// <param name="cancellationToken">Stops chart construction.</param>
    /// <returns>The rendered tile result.</returns>
    internal static async Task<TileResult> FromObservationAsync(DashboardTile tile, QueryObservation observation, IReadOnlyList<SharedColumn> columns, CancellationToken cancellationToken)
    {
        var statement = LinkSnapshotChannel.CreateResult(tile.Sql, observation, columns, cancellationToken);
        var result = await CollectAsync(statement, tile.Kind, cancellationToken).ConfigureAwait(false);
        return tile.Kind switch
        {
            TileKind.Chart => await DrawAsync(tile, result, cancellationToken).ConfigureAwait(false),
            TileKind.Number => Measure(result),
            _ => result,
        };
    }

    /// <summary>Reads the rows that the tile shows.</summary>
    /// <param name="tile">Tile.</param>
    /// <param name="session">Source.</param>
    /// <param name="snapshot">State of a ReactiveDB database, or null.</param>
    /// <param name="cancellationToken">Stops the query.</param>
    /// <returns>The rows.</returns>
    private static async Task<TileResult> ReadAsync(DashboardTile tile, IDataSession session, DatabaseSnapshot? snapshot, CancellationToken cancellationToken)
    {
        var sql = tile.Sql;
        if (snapshot is not null)
        {
            var statement = SqlScript.Split(sql)[0];
            return await CollectAsync(NativeRows.Create(sql, snapshot.QuerySql(statement, cancellationToken), cancellationToken), tile.Kind, cancellationToken).ConfigureAwait(false);
        }

        // The present number is in the last row, which only the complete result has.
        var options = tile.Kind is TileKind.Number ? ExecutionOptions.Everything : new(Limit(tile.Kind) + 1);

        var channel = session.OpenChannel();
        await using var lifetime = channel.ConfigureAwait(false);
        await SafeQuery.ProtectAsync(session, channel, cancellationToken).ConfigureAwait(false);
        await foreach (var result in channel.ExecuteAsync(sql, options, cancellationToken).ConfigureAwait(false))
        {
            if (result.Rows is not null)
            {
                return await CollectAsync(result, tile.Kind, cancellationToken).ConfigureAwait(false);
            }
        }

        return new([], [], false, default);
    }

    /// <summary>Returns the largest number of rows of a tile.</summary>
    /// <param name="kind">Kind of the tile.</param>
    /// <returns>The number of rows that are kept.</returns>
    private static int Limit(TileKind kind) => kind switch
    {
        TileKind.Chart => ChartRows,
        TileKind.Number => TrendLength,
        _ => FewRows,
    };

    /// <summary>Keeps the first rows, or the last ones for a number with its trend.</summary>
    /// <param name="result">Result of a statement.</param>
    /// <param name="kind">Kind of the tile.</param>
    /// <param name="cancellationToken">Stops the read.</param>
    /// <returns>The rows.</returns>
    private static async Task<TileResult> CollectAsync(StatementResult result, TileKind kind, CancellationToken cancellationToken)
    {
        var set = result.Rows!;
        var limit = Limit(kind);
        var rows = new Queue<object?[]>();
        var isPart = false;
        await foreach (var row in set.Rows.WithCancellation(cancellationToken).ConfigureAwait(false))
        {
            if (rows.Count == limit)
            {
                isPart = kind is not TileKind.Number;
                if (isPart)
                {
                    break;
                }

                _ = rows.Dequeue();
            }

            rows.Enqueue(row);
        }

        return new(set.Columns.Current, [.. rows], isPart, default);
    }

    /// <summary>Computes the chart.</summary>
    /// <param name="tile">Tile.</param>
    /// <param name="result">Rows.</param>
    /// <param name="cancellationToken">Stops the calculation.</param>
    /// <returns>The result with its chart.</returns>
    private static async Task<TileResult> DrawAsync(DashboardTile tile, TileResult result, CancellationToken cancellationToken)
    {
        using var list = new RowList(result.Columns);
        list.Replace(result.Rows);
        var source = ChartSource.Of(list);
        var columns = await ChartProbe.ReadAsync(result.Columns, source.Rows(cancellationToken), cancellationToken).ConfigureAwait(false);
        var settings = tile.Chart?.Fits(columns) == true ? tile.Chart : ChartAdvisor.Suggest(columns);
        if (settings is null)
        {
            return result;
        }

        var model = await ChartBuilder.BuildAsync(new(source.Rows, columns, settings), cancellationToken).ConfigureAwait(false);
        return result with { Chart = model, Meaning = columns };
    }

    /// <summary>Finds the number of a tile. The last row of several rows is the present one.</summary>
    /// <param name="result">Rows.</param>
    /// <returns>The result with its number and trend.</returns>
    private static TileResult Measure(TileResult result)
    {
        if (result.Rows.Length == 0)
        {
            return result;
        }

        var last = result.Rows[^1];
        var column = Array.FindIndex(last, static value => !double.IsNaN(ChartValue.Number(value)));
        if (column < 0)
        {
            return result with { Number = last.Length == 0 || last[0] is null ? null : ChartValue.Name(last[0]) };
        }

        var trend = new List<double>();

        // A single row has no trend of its own. The dashboard adds its earlier values.
        for (var index = result.Rows.Length == 1 ? 1 : 0; index < result.Rows.Length; index++)
        {
            var value = ChartValue.Number(result.Rows[index][column]);
            if (!double.IsNaN(value))
            {
                trend.Add(value);
            }
        }

        var number = ChartValue.Number(last[column]);
        return result with { Number = ChartTicks.Full(number), Value = number, Trend = trend };
    }
}
