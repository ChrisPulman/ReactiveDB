// Copyright (c) 2019-2026 Chris Pulman and contributors. All rights reserved.
// Chris Pulman and contributors licenses this file to you under the MIT license.
// See the LICENSE file in the project root for full license information.

using System.Runtime.CompilerServices;
using Row = System.Collections.Generic.IReadOnlyDictionary<string, object?>;

namespace ReactiveDB;

/// <summary>A SQL-only handle for one host-authenticated principal.</summary>
[System.Diagnostics.DebuggerDisplay("{Principal,nq}")]
public sealed class DatabaseSqlSession : ISqlReturningExecutor
{
    /// <summary>Retrieves the current committed snapshot.</summary>
    private readonly Func<DatabaseSnapshot> _current;

    /// <summary>Runs a database write transaction.</summary>
    private readonly Func<Func<DatabaseTransaction, CancellationToken, ValueTask>, CancellationToken, ValueTask<long>> _write;

    /// <summary>Prepared statements and schema path for this session.</summary>
    private readonly SqlSession _session = new SqlConnectionRandom().Session;

    /// <summary>Initializes a new instance of the <see cref="DatabaseSqlSession"/> class.</summary>
    /// <param name="principal">Principal.</param>
    /// <param name="current">Current.</param>
    /// <param name="write">Write.</param>
    internal DatabaseSqlSession(string principal, Func<DatabaseSnapshot> current, Func<Func<DatabaseTransaction, CancellationToken, ValueTask>, CancellationToken, ValueTask<long>> write)
    {
        ArgumentException.ThrowIfNullOrWhiteSpace(principal);
        Principal = principal;
        _current = current;
        _write = write;
        Permissions(current())?.Connect();
    }

    /// <summary>Initializes a new instance of the <see cref="DatabaseSqlSession"/> class.</summary>
    /// <param name="principal">Authenticated principal.</param>
    /// <param name="catalog">Session-private catalog and SQL state.</param>
    internal DatabaseSqlSession(string principal, PooledCatalog catalog)
        : this(principal, () => catalog.Current, catalog.WriteAsync)
    {
        catalog.State.Session.InitializeFrom(catalog.HostState.Session);
    }

    /// <summary>Gets the fixed identity of the trusted local owner.</summary>
    public static string LocalOwner => SqlSecurityCatalog.Owner;

    /// <summary>Gets the host-authenticated principal.</summary>
    public string Principal { get; }

    /// <summary>Gets whether statements run under the role catalog.</summary>
    private bool IsRestricted => !SqlSecurityCatalog.IsOwner(Principal);

    /// <summary>Queries the current catalog under this principal.</summary>
    /// <param name="sql">Query or prepared query invocation.</param>
    /// <param name="cancellationToken">Cancellation.</param>
    /// <returns>Authorized rows.</returns>
    public IAsyncEnumerable<Row> QuerySql(string sql, CancellationToken cancellationToken)
    {
        ArgumentNullException.ThrowIfNull(sql);
        var snapshot = _current();
        return MemoryFlowRows.Wrap(QuerySnapshot(sql, snapshot, cancellationToken), snapshot.RandomState.MemoryBudget);
    }

    /// <inheritdoc/>
    [MethodImpl(MethodImplOptions.AggressiveInlining)]
    public ValueTask<long> ExecuteSqlAsync(string sql, CancellationToken cancellationToken) =>
        ExecuteAsync(sql, null, cancellationToken);

    /// <inheritdoc/>
    public async ValueTask<IReadOnlyList<Row>> ExecuteReturningAsync(string sql, CancellationToken cancellationToken)
    {
        var rows = new List<Row>();
        _ = await ExecuteAsync(sql, rows, cancellationToken).ConfigureAwait(false);
        return rows;
    }

    /// <summary>Streams fresh results for observed commits.</summary>
    /// <param name="sql">Query text.</param>
    /// <param name="cancellationToken">Watch cancellation.</param>
    /// <returns>Authorized results at each observed commit.</returns>
    public IAsyncEnumerable<IReadOnlyList<Row>> WatchQueryAsync(string sql, CancellationToken cancellationToken)
    {
        ArgumentNullException.ThrowIfNull(sql);
        return WatchCore(sql, cancellationToken);
    }

    /// <summary>Streams authorized query results after each committed change.</summary>
    /// <param name="sql">Sql.</param>
    /// <param name="cancellationToken">CancellationToken.</param>
    /// <returns>The operation result.</returns>
    private async IAsyncEnumerable<IReadOnlyList<Row>> WatchCore(string sql, [EnumeratorCancellation] CancellationToken cancellationToken)
    {
        var snapshot = _current();
        var permissions = Permissions(snapshot);
        while (true)
        {
            permissions?.Delivery(snapshot);
            var rows = await QuerySnapshot(sql, snapshot, cancellationToken).ToListAsync(cancellationToken).ConfigureAwait(false);
            permissions?.Delivery(_current());
            yield return rows;
            await snapshot.Changed.Task.WaitAsync(cancellationToken).ConfigureAwait(false);
            snapshot = _current();
        }
    }

    /// <summary>Captures authorization for the supplied snapshot.</summary>
    /// <param name="snapshot">Snapshot.</param>
    /// <returns>The operation result.</returns>
    private SqlPermissionContext? Permissions(DatabaseSnapshot snapshot) =>
        IsRestricted ? new(Principal, snapshot, _session.Path) : null;

    /// <summary>Expands prepared statements against a captured snapshot.</summary>
    /// <param name="sql">Sql.</param>
    /// <param name="snapshot">Snapshot.</param>
    /// <param name="token">Token.</param>
    /// <returns>The operation result.</returns>
    private IAsyncEnumerable<Row> QuerySnapshot(string sql, DatabaseSnapshot snapshot, CancellationToken token)
    {
        try
        {
            token.ThrowIfCancellationRequested();
            sql = SqlComments.Prepare(sql, token);
            if (!SqlSession.IsExecute(sql))
            {
                return QueryRows(sql, snapshot, token);
            }

            var permissions = Permissions(snapshot);
            using var authorization = permissions?.Enter() ?? default;
            permissions?.Connect();
            return _session.Execute(sql, token).QueryCore((statement, cancellation) => QueryRows(statement, snapshot, cancellation), token);
        }
        catch (Exception error) when (IsRestricted && error is not OperationCanceledException)
        {
            throw SqlSecurityCatalog.Denied();
        }
    }

    /// <summary>Enumerates rows under statement authorization.</summary>
    /// <param name="sql">Sql.</param>
    /// <param name="snapshot">Snapshot.</param>
    /// <param name="token">Token.</param>
    /// <returns>The operation result.</returns>
    private async IAsyncEnumerable<Row> QueryRows(string sql, DatabaseSnapshot snapshot, [EnumeratorCancellation] CancellationToken token)
    {
        var permissions = Permissions(snapshot);
        await using var cursor = OpenReader(sql, snapshot, permissions, token);
        while (await ReadAsync(cursor, permissions).ConfigureAwait(false))
        {
            token.ThrowIfCancellationRequested();
            yield return cursor.Current;
        }
    }

    /// <summary>Binds an owner or restricted query when the cursor starts reading.</summary>
    /// <param name="sql">Statement text.</param>
    /// <param name="snapshot">Captured catalog.</param>
    /// <param name="permissions">Restricted principal's permissions.</param>
    /// <param name="token">Query cancellation.</param>
    /// <returns>Cursor over the authorized results.</returns>
    private IAsyncEnumerator<Row> OpenReader(string sql, DatabaseSnapshot snapshot, SqlPermissionContext? permissions, CancellationToken token)
    {
        if (permissions is null)
        {
            return snapshot.QuerySql(sql, token).GetAsyncEnumerator(token);
        }

        using var authorization = permissions.Enter();
        try
        {
            permissions.Delivery(_current());
            permissions.Connect();
            return snapshot.QueryAuthorized(sql, permissions, token).GetAsyncEnumerator(token);
        }
        catch (Exception error) when (error is not OperationCanceledException)
        {
            throw SqlSecurityCatalog.Denied();
        }
    }

    /// <summary>Checks authorization around each asynchronous row read.</summary>
    /// <param name="cursor">Cursor.</param>
    /// <param name="permissions">Permissions.</param>
    /// <returns>The operation result.</returns>
    private async ValueTask<bool> ReadAsync(IAsyncEnumerator<Row> cursor, SqlPermissionContext? permissions)
    {
        using var authorization = permissions?.Enter() ?? default;
        try
        {
            permissions?.Delivery(_current());
            var moved = await cursor.MoveNextAsync().ConfigureAwait(false);
            permissions?.Delivery(_current());
            return moved;
        }
        catch (Exception error) when (permissions is not null && error is not OperationCanceledException)
        {
            throw SqlSecurityCatalog.Denied();
        }
    }

    /// <summary>Executes a statement under captured write authorization.</summary>
    /// <param name="sql">Sql.</param>
    /// <param name="rows">Rows.</param>
    /// <param name="token">Token.</param>
    /// <returns>The operation result.</returns>
    private async ValueTask<long> ExecuteAsync(string sql, List<Row>? rows, CancellationToken token)
    {
        ArgumentNullException.ThrowIfNull(sql);
        try
        {
            token.ThrowIfCancellationRequested();
            sql = SqlComments.Prepare(sql, token);
            var current = _current();
            Permissions(current)?.Connect();
            if (rows is null && SqlSecuritySql.Head(sql) is "PREPARE" or "DEALLOCATE")
            {
                _session.ApplyPrepared(sql);
                return 0;
            }

            long affected = 0;
            SqlPermissionContext? permissions = null;
            _ = await _write(
                async (transaction, cancellation) =>
                {
                    permissions = Permissions(transaction.Basis);
                    using var context = permissions?.Enter() ?? default;
                    permissions?.Connect();
                    affected = SqlSession.IsExecute(sql)
                        ? await _session.Execute(sql, cancellation).ExecutePreparedAsync(transaction, rows, cancellation).ConfigureAwait(false)
                        : await transaction.ExecuteCoreAsync(sql, rows, cancellation).ConfigureAwait(false);
                },
                token).ConfigureAwait(false);
            if (rows is { Count: > 0 })
            {
                permissions?.Delivery(_current());
            }

            return affected;
        }
        catch (Exception error) when (IsRestricted && error is not OperationCanceledException)
        {
            throw SqlSecurityCatalog.Denied();
        }
    }
}
