// Copyright (c) 2019-2026 Chris Pulman and contributors. All rights reserved.
// Chris Pulman and contributors licenses this file to you under the MIT license.
// See the LICENSE file in the project root for full license information.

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
    public async Task<long> ExecuteBatchAsync<T>(
        Action<DbCommand> configure,
        IAsyncEnumerable<T> rows,
        Action<DbParameterCollection, T> bind,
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

                for (var i = 0; i < command.Parameters.Count; i++)
                {
                    var parameter = command.Parameters[i];
                    parameter.Value = DBNull.Value;
                }

                bind(command.Parameters, input.Current);
                for (var i = 0; i < command.Parameters.Count; i++)
                {
                    var parameter = command.Parameters[i];
                    parameter.Value ??= DBNull.Value;
                }

                cancellationToken.ThrowIfCancellationRequested();
                EnsureValid(false);
                _ = await command.ExecuteNonQueryAsync(cancellationToken).ConfigureAwait(false);
                executed = checked(executed + 1);
            }
        }
        finally
        {
            await ReleasePendingAsync().ConfigureAwait(false);
        }

        return executed;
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
