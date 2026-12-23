// Copyright (c) 2019-2026 Chris Pulman and contributors. All rights reserved.
// Chris Pulman and contributors licenses this file to you under the MIT license.
// See the LICENSE file in the project root for full license information.

using System.Data.Common;

namespace ReactiveDB;

/// <summary>Executes relational operations using a fresh owned connection for each operation.</summary>
public sealed partial class RelationalDatabase
{
    /// <summary>Executes a parameterized scalar command on a fresh connection.</summary>
    /// <param name="configure">Sets the provider command text and options.</param>
    /// <param name="parameters">Optional parameter names and typed values.</param>
    /// <param name="cancellationToken">Cancels connection opening and command execution.</param>
    /// <returns>The provider's first scalar result, including missing and database-null distinctions.</returns>
    /// <exception cref="ArgumentNullException">The command configuration callback is null.</exception>
    public Task<RelationalScalar> ExecuteScalarAsync(
        Action<DbCommand> configure,
        IReadOnlyDictionary<string, object?>? parameters,
        CancellationToken cancellationToken)
    {
        ArgumentNullException.ThrowIfNull(configure);
        return ExecuteScalarCoreAsync(configure, parameters, cancellationToken);
    }

    /// <summary>Executes a prepared scalar command for each input row in one transaction.</summary>
    /// <typeparam name="T">Input row type.</typeparam>
    /// <param name="configure">Configures the command and reusable parameters once.</param>
    /// <param name="rows">Rows consumed sequentially within the transaction.</param>
    /// <param name="bind">Assigns parameter values for each input row.</param>
    /// <param name="receive">Receives each scalar result synchronously with its input row.</param>
    /// <param name="cancellationToken">Cancels opening, enumeration, execution and commit.</param>
    /// <returns>The number of successfully executed input commands.</returns>
    /// <exception cref="ArgumentNullException">A required callback or input sequence is null.</exception>
    /// <exception cref="AggregateException">Rollback failed after an operation failed.</exception>
    public Task<long> ExecuteScalarBatchAsync<T>(
        Action<DbCommand> configure,
        IAsyncEnumerable<T> rows,
        Action<DbParameterCollection, T> bind,
        Action<T, RelationalScalar> receive,
        CancellationToken cancellationToken)
    {
        ArgumentNullException.ThrowIfNull(configure);
        ArgumentNullException.ThrowIfNull(rows);
        ArgumentNullException.ThrowIfNull(bind);
        ArgumentNullException.ThrowIfNull(receive);
        return ExecuteScalarBatchCoreAsync(configure, rows, bind, receive, cancellationToken);
    }

    /// <summary>Runs a scalar command within an owned connection and session.</summary>
    /// <param name="configure">Command configuration callback.</param>
    /// <param name="parameters">Optional parameter values.</param>
    /// <param name="cancellationToken">Cancellation signal.</param>
    /// <returns>The provider scalar result.</returns>
    private async Task<RelationalScalar> ExecuteScalarCoreAsync(
        Action<DbCommand> configure,
        IReadOnlyDictionary<string, object?>? parameters,
        CancellationToken cancellationToken)
    {
        cancellationToken.ThrowIfCancellationRequested();
        await using var connection = CreateConnection();
        await OpenConnectionAsync(connection, cancellationToken).ConfigureAwait(false);
        var session = new RelationalSession(connection, null);
        try
        {
            return await session.ExecuteScalarAsync(configure, parameters, cancellationToken).ConfigureAwait(false);
        }
        finally
        {
            _ = await session.CloseAsync().ConfigureAwait(false);
        }
    }

    /// <summary>Runs a session scalar batch in an owned transaction.</summary>
    /// <typeparam name="T">Input row type.</typeparam>
    /// <param name="configure">Command configuration callback.</param>
    /// <param name="rows">Input rows.</param>
    /// <param name="bind">Per-row parameter binding callback.</param>
    /// <param name="receive">Scalar result callback.</param>
    /// <param name="cancellationToken">Cancellation signal.</param>
    /// <returns>The number of input commands executed.</returns>
    private async Task<long> ExecuteScalarBatchCoreAsync<T>(
        Action<DbCommand> configure,
        IAsyncEnumerable<T> rows,
        Action<DbParameterCollection, T> bind,
        Action<T, RelationalScalar> receive,
        CancellationToken cancellationToken)
    {
        long count = 0;
        await TransactionAsync(
            async (session, token) =>
            {
                count = await session.ExecuteScalarBatchAsync(configure, rows, bind, receive, token).ConfigureAwait(false);
            },
            cancellationToken).ConfigureAwait(false);
        return count;
    }
}
