// Copyright (c) 2019-2026 Chris Pulman and contributors. All rights reserved.
// Chris Pulman and contributors licenses this file to you under the MIT license.
// See the LICENSE file in the project root for full license information.

using System.Data.Common;

namespace ReactiveDB;

/// <summary>Executes relational operations using a fresh owned connection for each operation.</summary>
public sealed partial class RelationalDatabase
{
    /// <summary>Executes a prepared command for each input row in one transaction.</summary>
    /// <typeparam name="T">Input row type.</typeparam>
    /// <param name="configure">Configures the command and its reusable parameters once.</param>
    /// <param name="rows">Rows to consume sequentially within the transaction.</param>
    /// <param name="bind">Assigns parameter values for the current row.</param>
    /// <param name="cancellationToken">Cancels opening, enumeration, execution and commit.</param>
    /// <returns>The number of commands successfully executed, independent of affected-row counts.</returns>
    /// <exception cref="ArgumentNullException">A required callback or input sequence is null.</exception>
    /// <exception cref="AggregateException">Rollback failed after an operation failed.</exception>
    public Task<long> ExecuteBatchAsync<T>(
        Action<DbCommand> configure,
        IAsyncEnumerable<T> rows,
        Action<DbParameterCollection, T> bind,
        CancellationToken cancellationToken)
    {
        ArgumentNullException.ThrowIfNull(configure);
        ArgumentNullException.ThrowIfNull(rows);
        ArgumentNullException.ThrowIfNull(bind);
        return ExecuteBatchCoreAsync(configure, rows, bind, cancellationToken);
    }

    /// <summary>Runs a session batch in an owned transaction.</summary>
    /// <typeparam name="T">Input row type.</typeparam>
    /// <param name="configure">Command configuration callback.</param>
    /// <param name="rows">Input rows.</param>
    /// <param name="bind">Per-row parameter binding callback.</param>
    /// <param name="cancellationToken">Cancellation signal.</param>
    /// <returns>The number of commands executed.</returns>
    private async Task<long> ExecuteBatchCoreAsync<T>(
        Action<DbCommand> configure,
        IAsyncEnumerable<T> rows,
        Action<DbParameterCollection, T> bind,
        CancellationToken cancellationToken)
    {
        long count = 0;
        await TransactionAsync(
            async (session, token) =>
            {
                count = await session.ExecuteBatchAsync(configure, rows, bind, token).ConfigureAwait(false);
            },
            cancellationToken).ConfigureAwait(false);
        return count;
    }
}
