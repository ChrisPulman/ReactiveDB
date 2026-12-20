// Copyright (c) 2019-2026 Chris Pulman and contributors. All rights reserved.
// Chris Pulman and contributors licenses this file to you under the MIT license.
// See the LICENSE file in the project root for full license information.

using System.Data.Common;
using System.Runtime.CompilerServices;

namespace ReactiveDB;

/// <summary>Executes parameterized commands within one owned connection scope.</summary>
/// <remarks>Use operations sequentially and consume query enumerators inside the scope that supplied this session.</remarks>
[System.Diagnostics.DebuggerDisplay("RelationalSession")]
public sealed class RelationalSession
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

    /// <summary>Whether the consumer owns the current row between reads.</summary>
    private bool _yielded;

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

        while (true)
        {
            session?.EnsureValid(false);
            cancellationToken.ThrowIfCancellationRequested();
            if (!await reader.ReadAsync(cancellationToken).ConfigureAwait(false))
            {
                yield break;
            }

            session?.EnsureValid(false);
            var row = new Dictionary<string, object?>(names.Length, StringComparer.OrdinalIgnoreCase);
            for (var index = 0; index < names.Length; index++)
            {
                cancellationToken.ThrowIfCancellationRequested();
                row.Add(names[index], await reader.IsDBNullAsync(index, cancellationToken).ConfigureAwait(false) ? null : reader.GetValue(index));
            }

            session?.EnsureValid(true);
            yield return row;
        }
    }

    /// <summary>Stops admission and drains pending provider calls before rollback.</summary>
    /// <returns>Whether the transaction can commit.</returns>
    internal ValueTask<bool> CloseAsync()
    {
        ValueTask<bool> result;
        lock (_gate)
        {
            _invalid = true;
            if (!_busy || _yielded)
            {
                result = new(!_busy);
            }
            else
            {
                _drained = new(TaskCreationOptions.RunContinuationsAsynchronously);
                result = new(_drained.Task);
            }
        }

        return result;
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
            if (_invalid)
            {
                throw new InvalidOperationException("The relational session scope has ended.");
            }

            if (_busy)
            {
                throw new InvalidOperationException("Concurrent relational session operations are not supported.");
            }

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
            if (_invalid)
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
