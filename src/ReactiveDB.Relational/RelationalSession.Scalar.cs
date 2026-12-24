// Copyright (c) 2019-2026 Chris Pulman and contributors. All rights reserved.
// Chris Pulman and contributors licenses this file to you under the MIT license.
// See the LICENSE file in the project root for full license information.

using System.Data.Common;

namespace ReactiveDB;

/// <summary>Executes scalar commands on the current connection and transaction.</summary>
public sealed partial class RelationalSession
{
    /// <summary>Reads the first field of the first row, preserving the difference between an empty result and SQL NULL.</summary>
    /// <param name="configure">Configures the trusted command and its options.</param>
    /// <param name="parameters">Optional parameter values, bound separately from command text.</param>
    /// <param name="cancellationToken">Operation cancellation.</param>
    /// <returns>The provider scalar or an explicit empty result.</returns>
    /// <exception cref="ArgumentNullException">The configuration callback is null.</exception>
    /// <exception cref="InvalidOperationException">The session is expired or busy, or configuration changed the connection.</exception>
    public async Task<RelationalScalar> ExecuteScalarAsync(
        Action<DbCommand> configure,
        IReadOnlyDictionary<string, object?>? parameters,
        CancellationToken cancellationToken)
    {
        ArgumentNullException.ThrowIfNull(configure);
        cancellationToken.ThrowIfCancellationRequested();
        RelationalScalar result;
        Enter();
        try
        {
            await using var command = _connection.CreateCommand();
            Bind(command, configure, parameters);
            cancellationToken.ThrowIfCancellationRequested();
            EnsureValid(false);
            result = await ReadScalarAsync(command, cancellationToken).ConfigureAwait(false);
        }
        finally
        {
            Exit();
        }

        return result;
    }

    /// <summary>Executes a prepared scalar command for every input in this session.</summary>
    /// <typeparam name="T">Input type.</typeparam>
    /// <param name="configure">Defines the command and reusable parameters once.</param>
    /// <param name="rows">Inputs consumed in order.</param>
    /// <param name="bind">Assigns values after all parameters are reset to database null.</param>
    /// <param name="receive">Receives one provisional result per execution, including missing rows and SQL NULL.</param>
    /// <param name="cancellationToken">Operation cancellation.</param>
    /// <returns>The number of successful executions. Results are provisional until the transaction commits.</returns>
    public Task<long> ExecuteScalarBatchAsync<T>(
        Action<DbCommand> configure,
        IAsyncEnumerable<T> rows,
        Action<DbParameterCollection, T> bind,
        Action<T, RelationalScalar> receive,
        CancellationToken cancellationToken) =>
        receive is null
            ? Task.FromException<long>(new ArgumentNullException(nameof(receive)))
            : RunBatchAsync(configure, rows, bind, null, receive, cancellationToken);

    /// <summary>Checks for cancellation and expired session ownership before delivering the result.</summary>
    /// <param name="command">Bound provider command.</param>
    /// <param name="cancellationToken">Operation cancellation.</param>
    /// <returns>The first provider value, preserving SQL NULL and no-row states.</returns>
    private async ValueTask<RelationalScalar> ReadScalarAsync(DbCommand command, CancellationToken cancellationToken)
    {
        var value = await command.ExecuteScalarAsync(cancellationToken).ConfigureAwait(false);
        cancellationToken.ThrowIfCancellationRequested();
        EnsureValid(false);
        return new(value);
    }
}
