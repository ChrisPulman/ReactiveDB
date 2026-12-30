// Copyright (c) 2019-2026 Chris Pulman and contributors. All rights reserved.
// Chris Pulman and contributors licenses this file to you under the MIT license.
// See the LICENSE file in the project root for full license information.

using System.Runtime.CompilerServices;
using Row = System.Collections.Generic.IReadOnlyDictionary<string, object?>;

namespace ReactiveDB;

/// <summary>One exclusive logical session. Disposal cancels work, rolls back and returns the physical connection.</summary>
[System.Diagnostics.DebuggerDisplay("Returned = {_returned}")]
public sealed class PooledDatabaseConnection : ISqlReturningExecutor, IAsyncDisposable
{
    /// <summary>Pool owning the physical resource.</summary>
    private readonly DatabaseConnectionPool _pool;

    /// <summary>Cancellation shared by commands, readers and subscriptions.</summary>
    private readonly CancellationTokenSource _closing = new();

    /// <summary>Token captured before the source can be disposed.</summary>
    private readonly CancellationToken _lifetime;

    /// <summary>One-way transition to returning.</summary>
    private int _returned;

    /// <summary>Initializes a new instance of the <see cref="PooledDatabaseConnection"/> class.</summary>
    /// <param name="pool">Originating pool.</param>
    /// <param name="session">Exclusively reserved resource.</param>
    internal PooledDatabaseConnection(DatabaseConnectionPool pool, PooledSession session)
    {
        _pool = pool;
        Physical = session;
        _lifetime = _closing.Token;
    }

    /// <summary>Gets the fixed host identity.</summary>
    public string Principal => Active.Principal;

    /// <summary>Gets a value indicating whether an explicit transaction is open.</summary>
    public bool InTransaction => Executor is DatabaseConnection { InTransaction: true };

    /// <summary>Gets the local attachment names.</summary>
    public IReadOnlyList<string> AttachedDatabases => Owner.AttachedDatabases;

    /// <summary>Gets the physical resource for this generation.</summary>
    internal PooledSession Physical { get; }

    /// <summary>Gets the cancellation signal for providers owned by this lease.</summary>
    internal CancellationToken Lifetime => _lifetime;

    /// <summary>Gets this lease's private state.</summary>
    internal SqlConnectionRandom SessionState => Active.Catalog.State;

    /// <summary>Gets the session only while this generation owns it.</summary>
    private PooledSession Active
    {
        get
        {
            ObjectDisposedException.ThrowIf(Volatile.Read(ref _returned) != 0, this);
            return Physical;
        }
    }

    /// <summary>Gets the attachment-capable connection only for a trusted local owner.</summary>
    private DatabaseConnection Owner => Executor as DatabaseConnection ?? throw SqlSecurityCatalog.Denied();

    /// <summary>Gets the executor before validating ownership so a concurrent return cannot redirect a call.</summary>
    private ISqlReturningExecutor Executor
    {
        get
        {
            var executor = Physical.Executor;
            _ = Active;
            return executor;
        }
    }

    /// <inheritdoc/>
    [MethodImpl(MethodImplOptions.AggressiveInlining)]
    public ValueTask<long> ExecuteSqlAsync(string sql, CancellationToken cancellationToken) =>
        RunAsync(token => Active.Executor.ExecuteSqlAsync(sql, token), cancellationToken);

    /// <inheritdoc/>
    [MethodImpl(MethodImplOptions.AggressiveInlining)]
    public ValueTask<IReadOnlyList<Row>> ExecuteReturningAsync(string sql, CancellationToken cancellationToken) =>
        RunAsync(token => Active.Executor.ExecuteReturningAsync(sql, token), cancellationToken);

    /// <summary>Grants a live read-only source for the remainder of this lease.</summary>
    /// <param name="name">Attachment capability name.</param>
    /// <param name="database">Borrowed live tables.</param>
    /// <param name="cancellationToken">Registration cancellation.</param>
    /// <returns>Registration completion.</returns>
    [MethodImpl(MethodImplOptions.AggressiveInlining)]
    public ValueTask RegisterLiveDatabaseAsync(string name, SqlLiveDatabase database, CancellationToken cancellationToken) =>
        Owner.RegisterLiveDatabaseAsync(name, database, cancellationToken);

    /// <summary>Grants an encryption profile for this lease only.</summary>
    /// <param name="name">Opaque capability name.</param>
    /// <param name="read">Optional read capability.</param>
    /// <param name="write">Optional write capability.</param>
    public void RegisterParquetEncryption(string name, ParquetEncryptionReadOptions? read, ParquetEncryptionWriteOptions? write)
    {
        var catalog = Physical.Catalog;
        _ = Owner;
        catalog.State.Session.RegisterParquetEncryption(name, read, write);
    }

    /// <summary>Reads a query through a cursor owned by this lease.</summary>
    /// <param name="sql">Query text.</param>
    /// <param name="cancellationToken">Query cancellation.</param>
    /// <returns>Rows valid for this lease.</returns>
    public IAsyncEnumerable<Row> QuerySql(string sql, CancellationToken cancellationToken)
    {
        _ = Active;
        return new PooledRows(Physical, ReadAsync(sql, cancellationToken));
    }

    /// <summary>Yields an initial result and refreshes on shared commits until cancellation or return.</summary>
    /// <param name="sql">Query text.</param>
    /// <param name="cancellationToken">Subscription cancellation.</param>
    /// <returns>Successive result sets.</returns>
    public async IAsyncEnumerable<IReadOnlyList<Row>> WatchQueryAsync(string sql, [EnumeratorCancellation] CancellationToken cancellationToken)
    {
        var linked = CancellationTokenSource.CreateLinkedTokenSource(Lifetime, cancellationToken);
        try
        {
            while (true)
            {
                var changed = Active.Current.Changed.Task;
                yield return await QuerySql(sql, linked.Token).ToListAsync(linked.Token).ConfigureAwait(false);
                await changed.WaitAsync(linked.Token).ConfigureAwait(false);
            }
        }
        finally
        {
            linked.Dispose();
        }
    }

    /// <inheritdoc/>
    [MethodImpl(MethodImplOptions.AggressiveInlining)]
    public ValueTask DisposeAsync() => ReturnAsync();

    /// <summary>Attempts every cleanup even when a provider fails.</summary>
    /// <param name="resource">Owned cursor or connection.</param>
    /// <param name="errors">Failures that prevent reuse.</param>
    /// <returns>Completion of this cleanup.</returns>
    private static async ValueTask CloseAsync(IAsyncDisposable resource, List<Exception> errors)
    {
        try
        {
            await resource.DisposeAsync().ConfigureAwait(false);
        }
        catch (Exception error)
        {
            errors.Add(error);
        }
    }

    /// <summary>Drains the lease and reports any failures after releasing pool capacity.</summary>
    /// <returns>Completion of reset and handoff.</returns>
    /// <exception cref="AggregateException">One or more cleanup operations failed.</exception>
    private async ValueTask ReturnAsync()
    {
        if (Interlocked.Exchange(ref _returned, 1) != 0)
        {
            return;
        }

        List<Exception> errors = [];
        try
        {
            await _closing.CancelAsync().ConfigureAwait(false);
        }
        catch (AggregateException error)
        {
            errors.Add(error);
        }

        _ = await Physical.Gate.Reader.ReadAsync().ConfigureAwait(false);
        try
        {
            foreach (var reader in Physical.Readers)
            {
                await CloseAsync(reader, errors).ConfigureAwait(false);
            }

            if (Physical.Executor is DatabaseConnection connection)
            {
                await CloseAsync(connection, errors).ConfigureAwait(false);
            }

            Physical.Clear();
            _closing.Dispose();
        }
        finally
        {
            _ = Physical.Gate.Writer.TryWrite(0);
            _pool.Return(Physical, errors.Count == 0);
        }

        if (errors.Count != 0)
        {
            throw new AggregateException(errors);
        }
    }

    /// <summary>Serializes one operation with reset and checks ownership after waiting.</summary>
    /// <typeparam name="T">Result type.</typeparam>
    /// <param name="command">Operation on an active session.</param>
    /// <param name="token">Statement cancellation.</param>
    /// <returns>Statement result.</returns>
    private async ValueTask<T> RunAsync<T>(Func<CancellationToken, ValueTask<T>> command, CancellationToken token)
    {
        using var linked = CancellationTokenSource.CreateLinkedTokenSource(_lifetime, token);
        _ = await Active.Gate.Reader.ReadAsync(linked.Token).ConfigureAwait(false);
        try
        {
            _ = Active;
            return await command(linked.Token).ConfigureAwait(false);
        }
        finally
        {
            _ = Physical.Gate.Writer.TryWrite(0);
        }
    }

    /// <summary>Tracks the engine cursor even while the consumer is suspended between rows.</summary>
    /// <param name="sql">Query.</param>
    /// <param name="token">Consumer cancellation.</param>
    /// <returns>Rows from a single statement.</returns>
    private async IAsyncEnumerable<Row> ReadAsync(string sql, [EnumeratorCancellation] CancellationToken token)
    {
        var linked = CancellationTokenSource.CreateLinkedTokenSource(_lifetime, token);
        try
        {
            var cursor = await RunAsync(
                ignored =>
                {
                    var source = Physical.Executor is DatabaseConnection owner
                        ? owner.QuerySql(sql, linked.Token)
                        : ((DatabaseSqlSession)Physical.Executor).QuerySql(sql, linked.Token);
                    var reader = source.GetAsyncEnumerator(linked.Token);
                    _ = Physical.Readers.Add(reader);
                    return ValueTask.FromResult(reader);
                },
                token).ConfigureAwait(false);
            try
            {
                while (await RunAsync(_ => cursor.MoveNextAsync(), linked.Token).ConfigureAwait(false))
                {
                    yield return cursor.Current;
                }
            }
            finally
            {
                _ = await Physical.Gate.Reader.ReadAsync(CancellationToken.None).ConfigureAwait(false);
                try
                {
                    if (Physical.Readers.Remove(cursor))
                    {
                        await cursor.DisposeAsync().ConfigureAwait(false);
                    }
                }
                finally
                {
                    _ = Physical.Gate.Writer.TryWrite(0);
                }
            }
        }
        finally
        {
            linked.Dispose();
        }
    }

    /// <summary>Chooses the budget when reading starts, because the statement binds at its first step.</summary>
    /// <param name="session">Physical resource of the lease.</param>
    /// <param name="rows">Rows of one statement.</param>
    private sealed class PooledRows(PooledSession session, IAsyncEnumerable<Row> rows) : IAsyncEnumerable<Row>
    {
        /// <inheritdoc/>
        public IAsyncEnumerator<Row> GetAsyncEnumerator(CancellationToken cancellationToken = default)
        {
            var budget = session.Executor is DatabaseConnection connection ? connection.SelectedBudget : session.Current.RandomState.MemoryBudget;
            return MemoryFlowRows.Wrap(rows, budget).GetAsyncEnumerator(cancellationToken);
        }
    }
}
