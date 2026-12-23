// Copyright (c) 2019-2026 Chris Pulman and contributors. All rights reserved.
// Chris Pulman and contributors licenses this file to you under the MIT license.
// See the LICENSE file in the project root for full license information.

using System.Data;
using System.Data.Common;

namespace ReactiveDB;

/// <summary>Executes parameterized commands within one owned connection scope.</summary>
public sealed partial class RelationalSession
{
    /// <summary>Executes one prepared command for each asynchronously supplied input row.</summary>
    /// <typeparam name="T">Input row type.</typeparam>
    /// <param name="configure">Configures command text, options and reusable parameter definitions once.</param>
    /// <param name="rows">Rows to consume sequentially within the session scope.</param>
    /// <param name="bind">Assigns parameter values for the current row. Values are reset to database null before every invocation.</param>
    /// <param name="cancellationToken">Cancellation for enumeration, preparation and execution.</param>
    /// <returns>The number of commands successfully executed, independent of their affected-row counts.</returns>
    /// <exception cref="ArgumentNullException">A required callback or input sequence is null.</exception>
    /// <exception cref="InvalidOperationException">The session expired, another operation is active, or configuration changes the connection.</exception>
    [System.Runtime.CompilerServices.MethodImpl(System.Runtime.CompilerServices.MethodImplOptions.AggressiveInlining)]
    public Task<long> ExecuteBatchAsync<T>(
        Action<DbCommand> configure,
        IAsyncEnumerable<T> rows,
        Action<DbParameterCollection, T> bind,
        CancellationToken cancellationToken) =>
        RunBatchAsync(configure, rows, bind, null, null, cancellationToken);

    /// <summary>Executes a prepared command per input and delivers zero or more records from each execution.</summary>
    /// <typeparam name="T">Input row type.</typeparam>
    /// <param name="configure">Configures command text and reusable parameters once.</param>
    /// <param name="rows">Inputs to execute in order.</param>
    /// <param name="bind">Assigns parameter values after each reset to database null.</param>
    /// <param name="receive">Copies the current record synchronously before the next read. Results are provisional until commit.</param>
    /// <param name="cancellationToken">Cancels input enumeration, execution and result reads.</param>
    /// <returns>The number of commands executed, including those returning no rows.</returns>
    /// <exception cref="ArgumentNullException">A required argument is null.</exception>
    /// <exception cref="InvalidOperationException">The session is busy or expired, or a command produces additional result sets.</exception>
    public Task<long> ExecuteReturningBatchAsync<T>(
        Action<DbCommand> configure,
        IAsyncEnumerable<T> rows,
        Action<DbParameterCollection, T> bind,
        Action<T, IDataRecord> receive,
        CancellationToken cancellationToken) =>
        receive is null
            ? Task.FromException<long>(new ArgumentNullException(nameof(receive)))
            : RunBatchAsync(configure, rows, bind, receive, null, cancellationToken);

    /// <summary>Clears old values and maps CLR null to database null after binding.</summary>
    /// <typeparam name="T">Input row type.</typeparam>
    /// <param name="parameters">Reusable parameter collection.</param>
    /// <param name="row">Current input.</param>
    /// <param name="bind">Input binder.</param>
    private static void BindRow<T>(DbParameterCollection parameters, T row, Action<DbParameterCollection, T> bind)
    {
        for (var i = 0; i < parameters.Count; i++)
        {
            parameters[i].Value = DBNull.Value;
        }

        bind(parameters, row);
        for (var i = 0; i < parameters.Count; i++)
        {
            parameters[i].Value ??= DBNull.Value;
        }
    }

    /// <summary>Shares command preparation, input enumeration and cleanup across both execution modes.</summary>
    /// <typeparam name="T">Input row type.</typeparam>
    /// <param name="configure">Initializes the command.</param>
    /// <param name="rows">Input sequence.</param>
    /// <param name="bind">Binds one input.</param>
    /// <param name="receive">Optional callback for every returned record.</param>
    /// <param name="scalar">Optional callback for one scalar per execution.</param>
    /// <param name="cancellationToken">Operation cancellation.</param>
    /// <returns>Commands executed.</returns>
    private async Task<long> RunBatchAsync<T>(
        Action<DbCommand> configure,
        IAsyncEnumerable<T> rows,
        Action<DbParameterCollection, T> bind,
        Action<T, IDataRecord>? receive,
        Action<T, RelationalScalar>? scalar,
        CancellationToken cancellationToken)
    {
        ArgumentNullException.ThrowIfNull(configure);
        ArgumentNullException.ThrowIfNull(rows);
        ArgumentNullException.ThrowIfNull(bind);
        cancellationToken.ThrowIfCancellationRequested();
        long executed = 0;
        Enter();
        try
        {
            var command = _connection.CreateCommand();
            _pendingCommand = command;
            Bind(command, configure, null);
            await command.PrepareAsync(cancellationToken).ConfigureAwait(false);
            await using var input = rows.GetAsyncEnumerator(cancellationToken);
            while (true)
            {
                cancellationToken.ThrowIfCancellationRequested();
                EnsureValid(true);
                var available = await input.MoveNextAsync().ConfigureAwait(false);
                EnsureValid(false);
                cancellationToken.ThrowIfCancellationRequested();
                if (!available)
                {
                    break;
                }

                var row = input.Current;
                BindRow(command.Parameters, row, bind);
                cancellationToken.ThrowIfCancellationRequested();
                EnsureValid(false);
                if (scalar is not null)
                {
                    var result = await ReadScalarAsync(command, cancellationToken).ConfigureAwait(false);
                    scalar(row, result);
                }
                else if (receive is null)
                {
                    _ = await command.ExecuteNonQueryAsync(cancellationToken).ConfigureAwait(false);
                }
                else
                {
                    await ReceiveAsync(command, row, receive, cancellationToken).ConfigureAwait(false);
                }

                executed = checked(executed + 1);
            }
        }
        finally
        {
            await ReleasePendingAsync().ConfigureAwait(false);
        }

        return executed;
    }

    /// <summary>Consumes the single result set before the prepared command is reused.</summary>
    /// <typeparam name="T">Input row type.</typeparam>
    /// <param name="command">Bound command.</param>
    /// <param name="row">Input associated with every returned record.</param>
    /// <param name="receive">Synchronous record callback.</param>
    /// <param name="cancellationToken">Read cancellation.</param>
    /// <returns>Completion after reader disposal.</returns>
    /// <exception cref="InvalidOperationException">Multiple result sets were returned.</exception>
    private async ValueTask ReceiveAsync<T>(DbCommand command, T row, Action<T, IDataRecord> receive, CancellationToken cancellationToken)
    {
        await using var reader = await command.ExecuteReaderAsync(cancellationToken).ConfigureAwait(false);
        while (true)
        {
            cancellationToken.ThrowIfCancellationRequested();
            EnsureValid(false);
            var available = await reader.ReadAsync(cancellationToken).ConfigureAwait(false);
            cancellationToken.ThrowIfCancellationRequested();
            EnsureValid(false);
            if (!available)
            {
                break;
            }

            receive(row, reader);
        }

        if (await reader.NextResultAsync(cancellationToken).ConfigureAwait(false))
        {
            throw new InvalidOperationException("Returning batch commands must produce at most one result set per input.");
        }
    }

    /// <summary>Releases the prepared command unless scope closure claimed it during enumeration.</summary>
    /// <returns>Completion after relinquishing the session slot.</returns>
    private async ValueTask ReleasePendingAsync()
    {
        DbCommand? pending;
        DbDataReader? reader;
        lock (_gate)
        {
            pending = _pendingCommand;
            _pendingCommand = null;
            reader = _pendingReader;
            _pendingReader = null;
            _yielded = false;
        }

        try
        {
            if (pending is not null)
            {
                _ = await DisposePendingAsync(pending, reader).ConfigureAwait(false);
            }
        }
        finally
        {
            Exit();
        }
    }
}
