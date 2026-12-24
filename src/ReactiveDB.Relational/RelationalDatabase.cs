// Copyright (c) 2019-2026 Chris Pulman and contributors. All rights reserved.
// Chris Pulman and contributors licenses this file to you under the MIT license.
// See the LICENSE file in the project root for full license information.

using System.Data;
using System.Data.Common;
using System.Runtime.CompilerServices;
using System.Runtime.ExceptionServices;

namespace ReactiveDB;

/// <summary>Executes relational operations using a fresh owned connection for each operation.</summary>
/// <param name="connectionFactory">Creates a fresh unopened connection whose ownership transfers to this database.</param>
[System.Diagnostics.DebuggerDisplay("RelationalDatabase")]
public sealed partial class RelationalDatabase(Func<DbConnection> connectionFactory)
{
    /// <summary>Creates operation-scoped owned connections.</summary>
    private readonly Func<DbConnection> _connectionFactory = connectionFactory ?? throw new ArgumentNullException(nameof(connectionFactory));

    /// <summary>Gets the adapter's fallback for drivers that do not advertise savepoints.</summary>
    internal RelationalDialect? SavepointDialect { get; init; }

    /// <summary>Executes a parameterized command on a fresh connection.</summary>
    /// <param name="configure">Sets the provider command text and options. Bind values separately.</param>
    /// <param name="parameters">Optional parameter names and typed values.</param>
    /// <param name="cancellationToken">Cancels connection opening or command execution.</param>
    /// <returns>The affected row count.</returns>
    public async Task<int> ExecuteAsync(Action<DbCommand> configure, IReadOnlyDictionary<string, object?>? parameters, CancellationToken cancellationToken)
    {
        ArgumentNullException.ThrowIfNull(configure);
        cancellationToken.ThrowIfCancellationRequested();
        await using var connection = CreateConnection();
        await OpenConnectionAsync(connection, cancellationToken).ConfigureAwait(false);
        var session = new RelationalSession(connection, null);
        try
        {
            return await session.ExecuteAsync(configure, parameters, cancellationToken).ConfigureAwait(false);
        }
        finally
        {
            _ = await session.CloseAsync().ConfigureAwait(false);
        }
    }

    /// <summary>Streams a parameterized query while retaining its owned connection until enumeration ends.</summary>
    /// <param name="configure">Sets the provider command text and options. Bind values separately.</param>
    /// <param name="parameters">Optional parameter names and typed values.</param>
    /// <param name="cancellationToken">Cancels connection opening, execution, or enumeration.</param>
    /// <returns>Rows containing column names and typed values.</returns>
    public IAsyncEnumerable<IReadOnlyDictionary<string, object?>> QueryAsync(
        Action<DbCommand> configure,
        IReadOnlyDictionary<string, object?>? parameters,
        CancellationToken cancellationToken)
    {
        ArgumentNullException.ThrowIfNull(configure);
        return StreamAsync(configure, parameters, cancellationToken);
    }

    /// <summary>Streams projected results while retaining the owned connection until enumeration ends.</summary>
    /// <typeparam name="T">Projected result type.</typeparam>
    /// <param name="configure">Configures the provider command.</param>
    /// <param name="parameters">Optional bound values.</param>
    /// <param name="project">Projects the current record before the reader advances.</param>
    /// <param name="cancellationToken">Operation cancellation.</param>
    /// <returns>Projected query results.</returns>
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

    /// <summary>Runs a callback in one transaction and commits only after successful completion.</summary>
    /// <param name="action">Callback using a session valid only for this transaction scope.</param>
    /// <param name="cancellationToken">Cancels opening, transaction execution, or commit.</param>
    /// <returns>The transaction completion task.</returns>
    /// <exception cref="AggregateException">Session cleanup or rollback failed after an operation failed.</exception>
    /// <exception cref="InvalidOperationException">The callback left an operation active.</exception>
    [MethodImpl(MethodImplOptions.AggressiveInlining)]
    public Task TransactionAsync(Func<RelationalSession, CancellationToken, Task> action, CancellationToken cancellationToken) =>
        TransactionAsync(IsolationLevel.Unspecified, action, cancellationToken);

    /// <summary>Runs a callback at the specified isolation level and commits only after successful completion.</summary>
    /// <param name="isolationLevel">Transaction isolation level supported by the provider.</param>
    /// <param name="action">Callback using a session valid only for this transaction scope.</param>
    /// <param name="cancellationToken">Cancels opening, transaction execution, or commit.</param>
    /// <returns>The transaction completion task.</returns>
    /// <exception cref="ArgumentNullException">The callback is null.</exception>
    /// <exception cref="ArgumentOutOfRangeException">The isolation level is undefined.</exception>
    /// <exception cref="AggregateException">Session cleanup or rollback failed after an operation failed.</exception>
    /// <exception cref="InvalidOperationException">The callback left an operation active.</exception>
    public async Task TransactionAsync(IsolationLevel isolationLevel, Func<RelationalSession, CancellationToken, Task> action, CancellationToken cancellationToken)
    {
        ArgumentNullException.ThrowIfNull(action);
        if (!Enum.IsDefined(isolationLevel))
        {
            throw new ArgumentOutOfRangeException(nameof(isolationLevel));
        }

        cancellationToken.ThrowIfCancellationRequested();
        await using var connection = CreateConnection();
        await OpenConnectionAsync(connection, cancellationToken).ConfigureAwait(false);
        await using var transaction = await connection.BeginTransactionAsync(isolationLevel, cancellationToken).ConfigureAwait(false);
        var session = new RelationalSession(connection, transaction) { SavepointDialect = SavepointDialect };
        ExceptionDispatchInfo? failure = null;
        try
        {
            await action(session, cancellationToken).ConfigureAwait(false);
            cancellationToken.ThrowIfCancellationRequested();
            if (!await session.CloseAsync().ConfigureAwait(false))
            {
                throw new InvalidOperationException("Finish all commands and dispose active readers before returning from a transaction.");
            }

            await transaction.CommitAsync(cancellationToken).ConfigureAwait(false);
        }
        catch (Exception error)
        {
            failure = ExceptionDispatchInfo.Capture(error);
            Exception? closeFailure = null;
            try
            {
                _ = await session.CloseAsync().ConfigureAwait(false);
            }
            catch (Exception closeError)
            {
                closeFailure = closeError;
            }

            try
            {
                await transaction.RollbackAsync(CancellationToken.None).ConfigureAwait(false);
            }
            catch (Exception rollbackFailure)
            {
                if (closeFailure is not null)
                {
                    throw new AggregateException("The transaction, session cleanup and rollback failed.", error, closeFailure, rollbackFailure);
                }

                throw new AggregateException("The transaction failed and rollback also failed.", error, rollbackFailure);
            }

            if (closeFailure is not null)
            {
                throw new AggregateException("The transaction and session cleanup failed.", error, closeFailure);
            }
        }

        failure?.Throw();
    }

    /// <summary>Runs a provider catalog query built by a trusted adapter from quoted identifiers and bound values.</summary>
    /// <param name="sql">Adapter-generated query.</param>
    /// <param name="parameters">Values to bind.</param>
    /// <param name="cancellationToken">Operation cancellation.</param>
    /// <returns>Detached catalog or table rows.</returns>
    internal async IAsyncEnumerable<IReadOnlyDictionary<string, object?>> ReadCatalogAsync(
        string sql,
        IReadOnlyDictionary<string, object?>? parameters,
        [EnumeratorCancellation] CancellationToken cancellationToken)
    {
        cancellationToken.ThrowIfCancellationRequested();
        await using var source = CreateCatalogSource();
        await using var command = source.CreateCommand(sql);
        RelationalSession.AddParameters(command, parameters);
        await foreach (var row in RelationalSession.RowsAsync(command, null, cancellationToken).ConfigureAwait(false))
        {
            yield return row;
        }
    }

    /// <summary>Streams projected rows from a trusted provider catalog query.</summary>
    /// <typeparam name="T">Projected result type.</typeparam>
    /// <param name="sql">Adapter-generated query.</param>
    /// <param name="parameters">Values to bind.</param>
    /// <param name="project">Projects the current record before the reader advances.</param>
    /// <param name="cancellationToken">Operation cancellation.</param>
    /// <returns>Projected catalog results.</returns>
    internal async IAsyncEnumerable<T> ReadCatalogAsync<T>(
        string sql,
        IReadOnlyDictionary<string, object?>? parameters,
        Func<IDataRecord, T> project,
        [EnumeratorCancellation] CancellationToken cancellationToken)
    {
        cancellationToken.ThrowIfCancellationRequested();
        await using var source = CreateCatalogSource();
        await using var command = source.CreateCommand(sql);
        RelationalSession.AddParameters(command, parameters);
        await foreach (var row in RelationalSession.RowsAsync(command, null, project, cancellationToken).ConfigureAwait(false))
        {
            yield return row;
        }
    }

    /// <summary>Creates a caller-owned source for adapter catalog commands.</summary>
    /// <returns>A source using this database's connection factory.</returns>
    internal CatalogSource CreateCatalogSource() => new(CreateConnection);

    /// <summary>Validates the factory contract before opening an owned connection.</summary>
    /// <param name="connection">Owned connection.</param>
    /// <param name="cancellationToken">Opening cancellation.</param>
    /// <returns>The opening task.</returns>
    /// <exception cref="InvalidOperationException">The connection is already open.</exception>
    private static Task OpenConnectionAsync(DbConnection connection, CancellationToken cancellationToken)
    {
        if (connection.State != ConnectionState.Closed)
        {
            throw new InvalidOperationException("The connection factory must return a fresh unopened connection.");
        }

        return connection.OpenAsync(cancellationToken);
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
        await using var connection = CreateConnection();
        await OpenConnectionAsync(connection, cancellationToken).ConfigureAwait(false);
        var session = new RelationalSession(connection, null);
        try
        {
            await foreach (var row in session.QueryAsync(configure, parameters, cancellationToken).ConfigureAwait(false))
            {
                yield return row;
            }
        }
        finally
        {
            _ = await session.CloseAsync().ConfigureAwait(false);
        }
    }

    /// <summary>Enumerates projected results within the connection lifetime.</summary>
    /// <typeparam name="T">Projected result type.</typeparam>
    /// <param name="configure">Configures the command.</param>
    /// <param name="parameters">Optional bound values.</param>
    /// <param name="project">Projects the current record.</param>
    /// <param name="cancellationToken">Enumeration cancellation.</param>
    /// <returns>Projected results.</returns>
    private async IAsyncEnumerable<T> StreamAsync<T>(
        Action<DbCommand> configure,
        IReadOnlyDictionary<string, object?>? parameters,
        Func<IDataRecord, T> project,
        [EnumeratorCancellation] CancellationToken cancellationToken)
    {
        cancellationToken.ThrowIfCancellationRequested();
        await using var connection = CreateConnection();
        await OpenConnectionAsync(connection, cancellationToken).ConfigureAwait(false);
        var session = new RelationalSession(connection, null);
        try
        {
            await foreach (var row in session.QueryAsync(configure, parameters, project, cancellationToken).ConfigureAwait(false))
            {
                yield return row;
            }
        }
        finally
        {
            _ = await session.CloseAsync().ConfigureAwait(false);
        }
    }

    /// <summary>Acquires an owned connection from the configured factory.</summary>
    /// <returns>A closed connection whose caller must asynchronously dispose it.</returns>
    /// <exception cref="InvalidOperationException">The factory returned null.</exception>
    private DbConnection CreateConnection() =>
        _connectionFactory() ?? throw new InvalidOperationException("The connection factory returned null.");

    /// <summary>Adapts the connection factory to provider-managed catalog commands.</summary>
    /// <param name="factory">Connection factory.</param>
    internal sealed class CatalogSource(Func<DbConnection> factory) : DbDataSource
    {
        /// <inheritdoc/>
        public override string ConnectionString => string.Empty;

        /// <inheritdoc/>
        protected override DbConnection CreateDbConnection() => factory();
    }
}
