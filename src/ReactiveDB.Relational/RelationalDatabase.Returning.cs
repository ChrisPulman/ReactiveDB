// Copyright (c) 2019-2026 Chris Pulman and contributors. All rights reserved.
// Chris Pulman and contributors licenses this file to you under the MIT license.
// See the LICENSE file in the project root for full license information.

using System.Data;
using System.Data.Common;

namespace ReactiveDB;

/// <summary>Executes relational operations using a fresh owned connection for each operation.</summary>
public sealed partial class RelationalDatabase
{
    /// <summary>Executes a prepared returning command for each input row in one transaction.</summary>
    /// <typeparam name="T">Input row type.</typeparam>
    /// <param name="configure">Configures the command and reusable parameters once.</param>
    /// <param name="rows">Rows to consume sequentially within the transaction.</param>
    /// <param name="bind">Assigns parameter values for the current input row.</param>
    /// <param name="receive">Receives each returned record synchronously with its input row. The record is valid only during the callback.</param>
    /// <param name="cancellationToken">Cancels opening, enumeration, execution and commit.</param>
    /// <returns>The number of input commands successfully executed.</returns>
    /// <exception cref="ArgumentNullException">A required callback or input sequence is null.</exception>
    /// <exception cref="InvalidOperationException">A command returns more than one result set.</exception>
    /// <exception cref="AggregateException">Rollback failed after an operation failed.</exception>
    public Task<long> ExecuteReturningBatchAsync<T>(
        Action<DbCommand> configure,
        IAsyncEnumerable<T> rows,
        Action<DbParameterCollection, T> bind,
        Action<T, IDataRecord> receive,
        CancellationToken cancellationToken)
    {
        ArgumentNullException.ThrowIfNull(configure);
        ArgumentNullException.ThrowIfNull(rows);
        ArgumentNullException.ThrowIfNull(bind);
        ArgumentNullException.ThrowIfNull(receive);
        return ExecuteReturningBatchCoreAsync(configure, rows, bind, receive, cancellationToken);
    }

    /// <summary>Runs a session returning batch in an owned transaction.</summary>
    /// <typeparam name="T">Input row type.</typeparam>
    /// <param name="configure">Command configuration callback.</param>
    /// <param name="rows">Input rows.</param>
    /// <param name="bind">Per-row parameter binding callback.</param>
    /// <param name="receive">Returned record callback.</param>
    /// <param name="cancellationToken">Cancellation signal.</param>
    /// <returns>The number of input commands executed.</returns>
    private async Task<long> ExecuteReturningBatchCoreAsync<T>(
        Action<DbCommand> configure,
        IAsyncEnumerable<T> rows,
        Action<DbParameterCollection, T> bind,
        Action<T, IDataRecord> receive,
        CancellationToken cancellationToken)
    {
        long count = 0;
        await TransactionAsync(
            async (session, token) =>
            {
                count = await session.ExecuteReturningBatchAsync(configure, rows, bind, receive, token).ConfigureAwait(false);
            },
            cancellationToken).ConfigureAwait(false);
        return count;
    }
}
