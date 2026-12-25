// Copyright (c) 2019-2026 Chris Pulman and contributors. All rights reserved.
// Chris Pulman and contributors licenses this file to you under the MIT license.
// See the LICENSE file in the project root for full license information.

using System.Runtime.CompilerServices;

namespace ReactiveDB.UI.Data;

/// <summary>Runs a script for a tool that needs only the last result with rows. Every statement still runs, and every failure is reported.</summary>
internal static class ProviderResult
{
    /// <summary>Rows kept in memory while a later statement could still return the wanted result.</summary>
    internal const int Buffered = 10_000;

    /// <summary>Runs a script.</summary>
    /// <param name="dialect">Adapter.</param>
    /// <param name="channel">Private channel, owned by the result.</param>
    /// <param name="sql">Script.</param>
    /// <param name="cancellationToken">Stops execution and row reads.</param>
    /// <returns>The last rows and the total of changed rows. A script that only reads starts when its rows are enumerated.</returns>
    internal static async ValueTask<ExecutionResult> RunAsync(ProviderDialect dialect, ProviderChannel channel, string sql, CancellationToken cancellationToken)
    {
        var units = ProviderScript.Split(dialect, sql);
        if (units.Count != 0 && units.TrueForAll(static unit => unit.IsQuery))
        {
            var columns = new ColumnNames();
            return new(new(columns, LastAsync(channel, sql, units.Count, columns, cancellationToken)), 0, units.Count);
        }

        var outcomes = channel.ExecuteAsync(sql, ExecutionOptions.Everything, cancellationToken).GetAsyncEnumerator(cancellationToken);
        var isOwned = true;
        try
        {
            ResultSet? last = null;
            long affected = 0;
            while (await outcomes.MoveNextAsync().ConfigureAwait(false))
            {
                affected += outcomes.Current.Affected;
                if (outcomes.Current.Rows is not { } result)
                {
                    continue;
                }

                var rows = new List<object?[]>();
                var cursor = result.Rows.GetAsyncEnumerator(cancellationToken);
                while (rows.Count < Buffered && await cursor.MoveNextAsync().ConfigureAwait(false))
                {
                    rows.Add(cursor.Current);
                }

                if (rows.Count == Buffered)
                {
                    isOwned = false;
                    return new(new(result.Columns, RemainingAsync(rows, cursor, outcomes, channel)), affected, units.Count);
                }

                last = new(result.Columns, rows.ToAsyncEnumerable());
            }

            CheckTransaction(channel);
            return new(last, affected, units.Count);
        }
        finally
        {
            if (isOwned)
            {
                await outcomes.DisposeAsync().ConfigureAwait(false);
                await channel.DisposeAsync().ConfigureAwait(false);
            }
        }
    }

    /// <summary>Runs a script that only reads and streams its last result.</summary>
    /// <param name="channel">Private channel, disposed at the end.</param>
    /// <param name="sql">Script.</param>
    /// <param name="count">Number of queries.</param>
    /// <param name="columns">Receives the column names before the first row.</param>
    /// <param name="cancellationToken">Stops execution and row reads.</param>
    /// <returns>Rows of the last query.</returns>
    private static async IAsyncEnumerable<object?[]> LastAsync(
        ProviderChannel channel,
        string sql,
        int count,
        ColumnNames columns,
        [EnumeratorCancellation] CancellationToken cancellationToken)
    {
        await using var owned = channel.ConfigureAwait(false);
        var remaining = count;
        await foreach (var outcome in channel.ExecuteAsync(sql, ExecutionOptions.Everything, cancellationToken).ConfigureAwait(false))
        {
            if (outcome.Rows is not { } result)
            {
                continue;
            }

            remaining--;
            if (remaining == 0)
            {
                columns.Set(result.Columns.Current);
            }

            await foreach (var row in result.Rows.ConfigureAwait(false))
            {
                if (remaining == 0)
                {
                    yield return row;
                }
            }
        }
    }

    /// <summary>Streams a long result and then completes its script.</summary>
    /// <param name="rows">Rows read so far.</param>
    /// <param name="cursor">Position in the result.</param>
    /// <param name="outcomes">Position in the script, disposed at the end.</param>
    /// <param name="channel">Private channel, disposed at the end.</param>
    /// <returns>Every row of the result.</returns>
    /// <exception cref="InvalidOperationException">Another result follows.</exception>
    private static async IAsyncEnumerable<object?[]> RemainingAsync(
        List<object?[]> rows,
        IAsyncEnumerator<object?[]> cursor,
        IAsyncEnumerator<StatementResult> outcomes,
        ProviderChannel channel)
    {
        await using var ownedChannel = channel.ConfigureAwait(false);
        await using var ownedOutcomes = outcomes.ConfigureAwait(false);
        foreach (var row in rows)
        {
            yield return row;
        }

        rows.Clear();
        while (await cursor.MoveNextAsync().ConfigureAwait(false))
        {
            yield return cursor.Current;
        }

        while (await outcomes.MoveNextAsync().ConfigureAwait(false))
        {
            if (outcomes.Current.Rows is not null)
            {
                throw new InvalidOperationException("The script returned a long result before its last one. Run the statements one at a time.");
            }
        }

        CheckTransaction(channel);
    }

    /// <summary>Refuses to lose changes silently, because the channel ends with the script.</summary>
    /// <param name="channel">Private channel.</param>
    /// <exception cref="InvalidOperationException">A transaction is still open.</exception>
    private static void CheckTransaction(ProviderChannel channel)
    {
        if (channel.InTransaction)
        {
            throw new InvalidOperationException("The script left a transaction open, so its changes were undone. End the script with COMMIT to keep them.");
        }
    }
}
