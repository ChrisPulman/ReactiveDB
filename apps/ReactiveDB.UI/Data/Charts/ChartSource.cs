// Copyright (c) 2019-2026 Chris Pulman and contributors. All rights reserved.
// Chris Pulman and contributors licenses this file to you under the MIT license.
// See the LICENSE file in the project root for full license information.

using System.Runtime.CompilerServices;
using ReactiveDB.UI.Data.Results;

namespace ReactiveDB.UI.Data.Charts;

/// <summary>Rows that can be read more than once.</summary>
/// <param name="Names">Column names.</param>
/// <param name="Rows">Starts a read of every row.</param>
internal sealed record ChartSource(string[] Names, Func<CancellationToken, IAsyncEnumerable<object?[]>> Rows)
{
    /// <summary>Uses rows that the application has received.</summary>
    /// <param name="rows">Rows.</param>
    /// <returns>The source.</returns>
    internal static ChartSource Of(IRowSource rows) => new(rows.Columns.Current, token => rows.ScanAsync(0, rows.Count, token));

    /// <summary>Uses all rows of a query. Every read runs the query again and keeps no rows.</summary>
    /// <param name="names">Column names.</param>
    /// <param name="session">Source.</param>
    /// <param name="sql">Query without changes to data.</param>
    /// <returns>The source.</returns>
    internal static ChartSource Of(string[] names, IDataSession session, string sql) => new(names, token => ReadAsync(session, sql, token));

    /// <summary>Runs a query.</summary>
    /// <param name="session">Source.</param>
    /// <param name="sql">Query.</param>
    /// <param name="cancellationToken">Stops the read.</param>
    /// <returns>The rows of its first result.</returns>
    internal static async IAsyncEnumerable<object?[]> ReadAsync(IDataSession session, string sql, [EnumeratorCancellation] CancellationToken cancellationToken)
    {
        var channel = LinkSession.OpenQueries(session);
        await using var lifetime = channel.ConfigureAwait(false);
        await SafeQuery.ProtectAsync(session, channel, cancellationToken).ConfigureAwait(false);
        await foreach (var result in channel.ExecuteAsync(sql, ExecutionOptions.Everything, cancellationToken).ConfigureAwait(false))
        {
            if (result.Rows is not { } set)
            {
                continue;
            }

            await foreach (var row in set.Rows.WithCancellation(cancellationToken).ConfigureAwait(false))
            {
                yield return row;
            }

            yield break;
        }
    }
}
