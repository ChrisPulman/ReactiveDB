// Copyright (c) 2019-2026 Chris Pulman and contributors. All rights reserved.
// Chris Pulman and contributors licenses this file to you under the MIT license.
// See the LICENSE file in the project root for full license information.

using System.Data;
using System.Data.Common;
using System.Runtime.CompilerServices;

namespace ReactiveDB;

/// <summary>Executes parameterized commands within one owned connection scope.</summary>
/// <remarks>Use operations sequentially and consume query enumerators inside the scope that supplied this session.</remarks>
[System.Diagnostics.DebuggerDisplay("RelationalSession")]
public sealed partial class RelationalSession
{
    /// <summary>Connection owned by the enclosing database operation.</summary>
    private readonly DbConnection _connection;

    /// <summary>Optional transaction owned by the enclosing callback.</summary>
    private readonly DbTransaction? _transaction;

    /// <summary>Serializes lifetime and operation admission.</summary>
    private readonly Lock _gate = new();

    /// <summary>Whether the enclosing scope has ended.</summary>
    private bool _invalid;

    /// <summary>Whether an operation or query enumeration owns this session.</summary>
    private bool _busy;

    /// <summary>Whether user code controls row delivery, batch input or a savepoint callback.</summary>
    private bool _yielded;

    /// <summary>Command available to close while a stream is suspended.</summary>
    private DbCommand? _pendingCommand;

    /// <summary>Multiple-result reader paired with the pending command.</summary>
    private DbDataReader? _pendingReader;

    /// <summary>Signals cleanup of an outstanding operation during scope exit.</summary>
    private TaskCompletionSource<bool>? _drained;

    /// <summary>Initializes a new instance of the <see cref="RelationalSession"/> class.</summary>
    /// <param name="connection">Open scoped connection.</param>
    /// <param name="transaction">Optional scoped transaction.</param>
    internal RelationalSession(DbConnection connection, DbTransaction? transaction)
    {
        ArgumentNullException.ThrowIfNull(connection);
        _connection = connection;
        _transaction = transaction;
        _root = this;
    }

    /// <summary>Executes a parameterized nonquery command.</summary>
    /// <param name="configure">Sets the provider command text and options. Bind values separately.</param>
    /// <param name="parameters">Parameter names and values; null values become database null.</param>
    /// <param name="cancellationToken">Cancellation for command execution.</param>
    /// <returns>The provider's affected-row count.</returns>
    /// <exception cref="InvalidOperationException">The session expired or another operation is active.</exception>
    public async Task<int> ExecuteAsync(Action<DbCommand> configure, IReadOnlyDictionary<string, object?>? parameters, CancellationToken cancellationToken)
    {
        ArgumentNullException.ThrowIfNull(configure);
        cancellationToken.ThrowIfCancellationRequested();
        int affected;
        Enter();
        try
        {
            await using var command = _connection.CreateCommand();
            Bind(command, configure, parameters);
            affected = await command.ExecuteNonQueryAsync(cancellationToken).ConfigureAwait(false);
        }
        finally
        {
            Exit();
        }

        return affected;
    }

    /// <summary>Streams detached rows from a parameterized query.</summary>
    /// <param name="configure">Sets the provider command text and options. Bind values separately.</param>
    /// <param name="parameters">Parameter names and values; null values become database null.</param>
    /// <param name="cancellationToken">Cancellation checked for every read.</param>
    /// <returns>Rows with case insensitive, unique column names and CLR null values.</returns>
    /// <exception cref="InvalidOperationException">The session expired, is busy, or output names are duplicated.</exception>
    public IAsyncEnumerable<IReadOnlyDictionary<string, object?>> QueryAsync(
        Action<DbCommand> configure,
        IReadOnlyDictionary<string, object?>? parameters,
        CancellationToken cancellationToken)
    {
        ArgumentNullException.ThrowIfNull(configure);
        return StreamAsync(configure, parameters, cancellationToken);
    }

    /// <summary>Streams projected values from a parameterized query.</summary>
    /// <typeparam name="T">Projected result type.</typeparam>
    /// <param name="configure">Sets the provider command text and options. Bind values separately.</param>
    /// <param name="parameters">Parameter names and values; null values become database null.</param>
    /// <param name="project">Copies the current record into a result before the next read.</param>
    /// <param name="cancellationToken">Cancellation checked for every read.</param>
    /// <returns>Projected rows within the session lifetime.</returns>
    /// <exception cref="InvalidOperationException">The session expired or another operation is active.</exception>
    public IAsyncEnumerable<T> QueryAsync<T>(
        Action<DbCommand> configure,
        IReadOnlyDictionary<string, object?>? parameters,
        Func<IDataRecord, T> project,
        CancellationToken cancellationToken)
    {
        ArgumentNullException.ThrowIfNull(configure);
        ArgumentNullException.ThrowIfNull(project);
        return StreamAsync(configure, parameters, project, cancellationToken);
    }

    /// <summary>Adds typed provider parameters to a command.</summary>
    /// <param name="command">Destination command.</param>
    /// <param name="parameters">Input values.</param>
    internal static void AddParameters(DbCommand command, IReadOnlyDictionary<string, object?>? parameters)
    {
        if (parameters is not null)
        {
            foreach (var pair in parameters)
            {
                ArgumentException.ThrowIfNullOrWhiteSpace(pair.Key);
                var parameter = command.CreateParameter();
                parameter.ParameterName = pair.Key;
                parameter.Value = pair.Value ?? DBNull.Value;
                _ = command.Parameters.Add(parameter);
            }
        }
    }

    /// <summary>Streams projected rows and validates transaction lifetime.</summary>
    /// <typeparam name="T">Projected result type.</typeparam>
    /// <param name="command">Bound query.</param>
    /// <param name="session">Optional owning session.</param>
    /// <param name="project">Copies the current record before it advances.</param>
    /// <param name="cancellationToken">Enumeration cancellation.</param>
    /// <returns>Projected rows.</returns>
    internal static async IAsyncEnumerable<T> RowsAsync<T>(
        DbCommand command,
        RelationalSession? session,
        Func<IDataRecord, T> project,
        [EnumeratorCancellation] CancellationToken cancellationToken)
    {
        cancellationToken.ThrowIfCancellationRequested();
        await using var reader = await command.ExecuteReaderAsync(cancellationToken).ConfigureAwait(false);
        var completed = false;
        try
        {
            while (true)
            {
                session?.EnsureValid(false);
                cancellationToken.ThrowIfCancellationRequested();
                if (!await reader.ReadAsync(cancellationToken).ConfigureAwait(false))
                {
                    completed = true;
                    yield break;
                }

                session?.EnsureValid(false);
                cancellationToken.ThrowIfCancellationRequested();
                var row = project(reader);
                cancellationToken.ThrowIfCancellationRequested();
                session?.EnsureValid(true);
                yield return row;
            }
        }
        finally
        {
            CancelAbandoned(command, session, completed);
        }
    }

    /// <summary>Streams detached rows and validates transaction lifetime.</summary>
    /// <param name="command">Bound query.</param>
    /// <param name="session">Optional owning session.</param>
    /// <param name="cancellationToken">Enumeration cancellation.</param>
    /// <returns>Detached rows.</returns>
    /// <exception cref="InvalidOperationException">Column names are ambiguous.</exception>
    internal static async IAsyncEnumerable<IReadOnlyDictionary<string, object?>> RowsAsync(
        DbCommand command,
        RelationalSession? session,
        [EnumeratorCancellation] CancellationToken cancellationToken)
    {
        await using var reader = await command.ExecuteReaderAsync(cancellationToken).ConfigureAwait(false);
        var names = ResultNames(reader);

        var completed = false;
        try
        {
            while (true)
            {
                session?.EnsureValid(false);
                cancellationToken.ThrowIfCancellationRequested();
                if (!await reader.ReadAsync(cancellationToken).ConfigureAwait(false))
                {
                    completed = true;
                    yield break;
                }

                session?.EnsureValid(false);
                var row = await ReadValuesAsync(reader, names, cancellationToken).ConfigureAwait(false);

                session?.EnsureValid(true);
                yield return row;
            }
        }
        finally
        {
            CancelAbandoned(command, session, completed);
        }
    }

    /// <summary>Stops admission and drains pending provider calls before rollback.</summary>
    /// <returns>Whether the transaction can commit.</returns>
    internal ValueTask<bool> CloseAsync()
    {
        RelationalSession? child;
        DbCommand? pending;
        DbDataReader? reader = null;
        ValueTask<bool> result;
        lock (_gate)
        {
            _invalid = true;
            child = _child;
            _child = null;
            pending = _yielded ? _pendingCommand : null;
            if (pending is not null)
            {
                _pendingCommand = null;
                reader = _pendingReader;
                _pendingReader = null;
            }

            if (!_busy || _yielded)
            {
                result = new(!_busy && !_root._rollbackOnly);
            }
            else
            {
                _drained = new(TaskCreationOptions.RunContinuationsAsynchronously);
                result = new(_drained.Task);
            }
        }

        if (child is not null)
        {
            return CloseChildAsync(child);
        }

        return pending is null ? result : DisposePendingAsync(pending, reader);
    }

    /// <summary>Validates the output names once for a result set.</summary>
    /// <param name="reader">Reader positioned on the current result.</param>
    /// <returns>Ordinal column names.</returns>
    /// <exception cref="InvalidOperationException">Output names collide.</exception>
    private static string[] ResultNames(DbDataReader reader)
    {
        var names = new string[reader.FieldCount];
        var unique = new HashSet<string>(StringComparer.OrdinalIgnoreCase);
        for (var index = 0; index < names.Length; index++)
        {
            names[index] = reader.GetName(index);
            if (!unique.Add(names[index]))
            {
                throw new InvalidOperationException($"Duplicate query output name '{names[index]}'.");
            }
        }

        return names;
    }

    /// <summary>Copies the current record into a detached dictionary.</summary>
    /// <param name="reader">Reader positioned on the row.</param>
    /// <param name="names">Validated column names.</param>
    /// <param name="cancellationToken">Enumeration cancellation.</param>
    /// <returns>Copied values.</returns>
    private static async ValueTask<IReadOnlyDictionary<string, object?>> ReadValuesAsync(DbDataReader reader, string[] names, CancellationToken cancellationToken)
    {
        var row = new Dictionary<string, object?>(names.Length, StringComparer.OrdinalIgnoreCase);
        for (var index = 0; index < names.Length; index++)
        {
            cancellationToken.ThrowIfCancellationRequested();
            row.Add(names[index], await reader.IsDBNullAsync(index, cancellationToken).ConfigureAwait(false) ? null : reader.GetValue(index));
        }

        return row;
    }

    /// <summary>Cancels a query whose rows are not all needed, because closing its reader would otherwise receive the rest.</summary>
    /// <param name="command">Executed query.</param>
    /// <param name="session">Owning session. A query in a transaction continues, because a cancellation can invalidate the transaction.</param>
    /// <param name="completed">Whether every row was read.</param>
    private static void CancelAbandoned(DbCommand command, RelationalSession? session, bool completed)
    {
        if (completed || session?._transaction is not null)
        {
            return;
        }

        command.Cancel();
    }

    /// <summary>Releases a suspended batch command before the transaction rolls back.</summary>
    /// <param name="command">Prepared command claimed under the session lock.</param>
    /// <param name="reader">Optional result reader claimed with the command.</param>
    /// <returns>False because the callback returned with an unfinished operation.</returns>
    private static async ValueTask<bool> DisposePendingAsync(DbCommand command, DbDataReader? reader)
    {
        try
        {
            if (reader is not null)
            {
                await reader.DisposeAsync().ConfigureAwait(false);
            }
        }
        finally
        {
            await command.DisposeAsync().ConfigureAwait(false);
        }

        return false;
    }

    /// <summary>Enumerates projected results within the connection lifetime.</summary>
    /// <typeparam name="T">Projected result type.</typeparam>
    /// <param name="configure">Configures the command.</param>
    /// <param name="parameters">Optional bound values.</param>
    /// <param name="project">Copies each current record.</param>
    /// <param name="cancellationToken">Enumeration cancellation.</param>
    /// <returns>Projected rows.</returns>
    private async IAsyncEnumerable<T> StreamAsync<T>(
        Action<DbCommand> configure,
        IReadOnlyDictionary<string, object?>? parameters,
        Func<IDataRecord, T> project,
        [EnumeratorCancellation] CancellationToken cancellationToken)
    {
        cancellationToken.ThrowIfCancellationRequested();
        Enter();
        try
        {
            await using var command = _connection.CreateCommand();
            Bind(command, configure, parameters);
            await foreach (var row in RowsAsync(command, this, project, cancellationToken).ConfigureAwait(false))
            {
                yield return row;
            }
        }
        finally
        {
            Exit();
        }
    }

    /// <summary>Enumerates results within the connection lifetime.</summary>
    /// <param name="configure">Configures the command.</param>
    /// <param name="parameters">Optional bound values.</param>
    /// <param name="cancellationToken">Enumeration cancellation.</param>
    /// <returns>Detached rows.</returns>
    /// <exception cref="InvalidOperationException">The session expired or column names are ambiguous.</exception>
    private async IAsyncEnumerable<IReadOnlyDictionary<string, object?>> StreamAsync(
        Action<DbCommand> configure,
        IReadOnlyDictionary<string, object?>? parameters,
        [EnumeratorCancellation] CancellationToken cancellationToken)
    {
        cancellationToken.ThrowIfCancellationRequested();
        Enter();
        try
        {
            await using var command = _connection.CreateCommand();
            Bind(command, configure, parameters);
            await foreach (var row in RowsAsync(command, this, cancellationToken).ConfigureAwait(false))
            {
                yield return row;
            }
        }
        finally
        {
            Exit();
        }
    }

    /// <summary>Configures a provider command and binds values without SQL interpolation.</summary>
    /// <param name="command">Owned command.</param>
    /// <param name="configure">Sets the provider command text and options. Bind values separately.</param>
    /// <param name="parameters">Parameter values.</param>
    /// <exception cref="InvalidOperationException">Configuration changed the owned connection.</exception>
    private void Bind(DbCommand command, Action<DbCommand> configure, IReadOnlyDictionary<string, object?>? parameters)
    {
        configure(command);
        if (!ReferenceEquals(command.Connection, _connection))
        {
            throw new InvalidOperationException("Command configuration must preserve the session connection.");
        }

        ArgumentException.ThrowIfNullOrWhiteSpace(command.CommandText);
        command.Transaction = _transaction;
        AddParameters(command, parameters);
    }

    /// <summary>Claims the sole active operation slot.</summary>
    /// <exception cref="InvalidOperationException">The scope has ended or is busy.</exception>
    private void Enter()
    {
        lock (_gate)
        {
            if (_invalid || _root._rollbackOnly)
            {
                throw new InvalidOperationException("The relational session scope has ended.");
            }

            if (_busy)
            {
                throw new InvalidOperationException("Concurrent relational session operations are not supported.");
            }

            _yielded = false;
            _busy = true;
        }
    }

    /// <summary>Rejects continuation after the owner ends the scope.</summary>
    /// <param name="yielded">Whether a row is leaving the reader.</param>
    /// <exception cref="InvalidOperationException">The scope has ended.</exception>
    private void EnsureValid(bool yielded)
    {
        lock (_gate)
        {
            if (_invalid || _root._rollbackOnly)
            {
                throw new InvalidOperationException("The relational session scope has ended.");
            }

            _yielded = yielded;
        }
    }

    /// <summary>Releases the operation slot after command and reader cleanup.</summary>
    private void Exit()
    {
        lock (_gate)
        {
            _busy = false;
            _ = _drained?.TrySetResult(false);
        }
    }
}
