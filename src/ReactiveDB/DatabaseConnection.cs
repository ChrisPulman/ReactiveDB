// Copyright (c) 2019-2026 Chris Pulman and contributors. All rights reserved.
// Chris Pulman and contributors licenses this file to you under the MIT license.
// See the LICENSE file in the project root for full license information.

using System.Threading.Channels;

namespace ReactiveDB;

/// <summary>Provides connection-local catalog bindings and snapshot joins over independent databases.</summary>
[System.Diagnostics.DebuggerDisplay("Attachments = {_state.Bindings.Count}")]
public sealed partial class DatabaseConnection : ISqlReturningExecutor, IAsyncDisposable
{
    /// <summary>Serializes mutations with publication and release of file handles.</summary>
    private readonly Channel<byte> _gate = Channel.CreateBounded<byte>(1);

    /// <summary>Cancels owned commands before disposal waits for the gate.</summary>
    private readonly CancellationTokenSource _closing = new();

    /// <summary>Default catalog.</summary>
    private readonly SqlAttachedDatabase _primary;

    /// <summary>Optional host file capability.</summary>
    private readonly SqlFileAccess? _grant;

    /// <summary>Copy-on-write bindings, cleared on disposal.</summary>
    private volatile CatalogState? _state = new(SqlSession.CreateRegistry<SqlAttachedDatabase>(), null);

    /// <summary>Initializes a new instance of the <see cref="DatabaseConnection"/> class.</summary>
    /// <param name="primary">Caller-owned primary database.</param>
    public DatabaseConnection(Database primary)
        : this(primary, null)
    {
    }

    /// <summary>Initializes a new instance of the <see cref="DatabaseConnection"/> class.</summary>
    /// <param name="primary">Caller-owned primary database.</param>
    /// <param name="attachmentRoot">Trusted directory for local file attachments, or null to disable them.</param>
    public DatabaseConnection(Database primary, string? attachmentRoot)
    {
        ArgumentNullException.ThrowIfNull(primary);
        _primary = new(primary, false);
        _grant = SqlFileAccess.Grant(attachmentRoot);
        _ = _gate.Writer.TryWrite(0);
    }

    /// <summary>Initializes a new instance of the <see cref="DatabaseConnection"/> class.</summary>
    /// <param name="primary">Caller-owned primary database.</param>
    public DatabaseConnection(DatabaseFile primary)
        : this(primary, null)
    {
    }

    /// <summary>Initializes a new instance of the <see cref="DatabaseConnection"/> class.</summary>
    /// <param name="primary">Caller-owned primary database.</param>
    /// <param name="attachmentRoot">Trusted directory for local file attachments, or null to disable them.</param>
    public DatabaseConnection(DatabaseFile primary, string? attachmentRoot)
    {
        ArgumentNullException.ThrowIfNull(primary);
        _primary = new(primary, false, false);
        _grant = SqlFileAccess.Grant(attachmentRoot);
        _ = _gate.Writer.TryWrite(0);
    }

    /// <summary>Initializes a new instance of the <see cref="DatabaseConnection"/> class.</summary>
    /// <param name="catalog">Lease-local catalog without ambient file grants.</param>
    internal DatabaseConnection(PooledCatalog catalog)
    {
        _primary = new(catalog);
        _ = _gate.Writer.TryWrite(0);
    }

    /// <summary>Gets a copy of the attached catalog names, excluding the primary database.</summary>
    public IReadOnlyList<string> AttachedDatabases => [.. State.Bindings.Keys];

    /// <summary>Gets the budget of the database that evaluates queries, or null. It can be an attached database that USE has selected.</summary>
    internal MemoryBudget? SelectedBudget => (State.Selection?.Database ?? _primary).Executor.HostState.MemoryBudget;

    /// <summary>Gets the current immutable binding set.</summary>
    private CatalogState State => _state ?? throw new ObjectDisposedException(nameof(DatabaseConnection));

    /// <summary>Attaches a borrowed database without transferring ownership.</summary>
    /// <param name="alias">Unique connection-local catalog name.</param>
    /// <param name="database">Caller-owned database.</param>
    /// <param name="readOnly">Disallow writes through this binding.</param>
    /// <param name="cancellationToken">Cancellation before publication.</param>
    /// <returns>The attachment operation.</returns>
    public ValueTask AttachAsync(string alias, Database database, bool readOnly, CancellationToken cancellationToken)
    {
        ArgumentNullException.ThrowIfNull(database);
        return AddAsync(alias, new(database, readOnly), null, readOnly, cancellationToken);
    }

    /// <summary>Attaches a borrowed database without transferring ownership.</summary>
    /// <param name="alias">Unique connection-local catalog name.</param>
    /// <param name="database">Caller-owned database.</param>
    /// <param name="readOnly">Disallow writes through this binding.</param>
    /// <param name="cancellationToken">Cancellation before publication.</param>
    /// <returns>The attachment operation.</returns>
    public ValueTask AttachAsync(string alias, DatabaseFile database, bool readOnly, CancellationToken cancellationToken)
    {
        ArgumentNullException.ThrowIfNull(database);
        return AddAsync(alias, new(database, readOnly, false), null, readOnly, cancellationToken);
    }

    /// <summary>Attaches a local database for the lifetime of this binding.</summary>
    /// <param name="alias">Unique connection-local catalog name.</param>
    /// <param name="path">A .dbrx path under the granted directory or :memory:.</param>
    /// <param name="readOnly">Disallow writes through this binding.</param>
    /// <param name="cancellationToken">Cancellation before publication.</param>
    /// <returns>The attachment operation.</returns>
    public ValueTask AttachAsync(string alias, string path, bool readOnly, CancellationToken cancellationToken)
    {
        ArgumentNullException.ThrowIfNull(path);
        return AddAsync(alias, null, path, readOnly, cancellationToken);
    }

    /// <summary>Removes a binding and releases any owned file.</summary>
    /// <param name="alias">Attached catalog name.</param>
    /// <param name="cancellationToken">Cancellation before removal.</param>
    /// <returns>The detach operation.</returns>
    /// <exception cref="InvalidOperationException">The catalog is selected by USE.</exception>
    /// <exception cref="KeyNotFoundException">The alias is not attached.</exception>
    public async ValueTask DetachAsync(string alias, CancellationToken cancellationToken)
    {
        SqlAttachmentCommand.ValidateAlias(alias);
        _ = await _gate.Reader.ReadAsync(cancellationToken).ConfigureAwait(false);
        try
        {
            var state = State;
            RequireIdle();
            var bindings = state.Bindings;
            var database = bindings[alias];
            if (database == state.Selection?.Database)
            {
                throw new InvalidOperationException("Select another catalog before detaching the current database.");
            }

            var copy = new Dictionary<string, SqlAttachedDatabase>(bindings, bindings.Comparer);
            _ = copy.Remove(alias);
            _state = new(copy, state.Selection);
            await database.CloseAsync().ConfigureAwait(false);
        }
        finally
        {
            _ = _gate.Writer.TryWrite(0);
        }
    }

    /// <summary>Captures staged or committed relation snapshots before returning a row stream.</summary>
    /// <param name="sql">Query text.</param>
    /// <param name="cancellationToken">Query cancellation.</param>
    /// <returns>Rows from the captured catalogs.</returns>
    public IAsyncEnumerable<IReadOnlyDictionary<string, object?>> QuerySql(string sql, CancellationToken cancellationToken)
    {
        ArgumentNullException.ThrowIfNull(sql);
        var state = State;
        if (_transaction is { } active)
        {
            Enter();
            try
            {
                return active.Query(sql, cancellationToken);
            }
            finally
            {
                _ = _gate.Writer.TryWrite(0);
            }
        }

        var snapshot = _primary.Current;
        if (state.Bindings.Count == 0 && state.Selection is null)
        {
            return snapshot.QuerySql(sql, cancellationToken);
        }

        var route = new SqlAttachmentRoute(state.Bindings, snapshot, state.Selection);
        return route.Active.QueryAttached(sql, route, cancellationToken);
    }

    /// <inheritdoc/>
    public async ValueTask<long> ExecuteSqlAsync(string sql, CancellationToken cancellationToken)
    {
        var original = sql;
        try
        {
            sql = SqlComments.Prepare(sql, cancellationToken);
            ArgumentNullException.ThrowIfNull(sql);
            cancellationToken.ThrowIfCancellationRequested();
            if (SqlAttachmentCommand.Parse(sql) is { } command)
            {
                if (command.Path is { } path)
                {
                    await AttachAsync(command.Alias, path, command.ReadOnly, cancellationToken).ConfigureAwait(false);
                }
                else
                {
                    await DetachAsync(command.Alias, cancellationToken).ConfigureAwait(false);
                }

                return 0;
            }

            await EnterAsync(cancellationToken).ConfigureAwait(false);
            try
            {
                using var linked = CancellationTokenSource.CreateLinkedTokenSource(cancellationToken, _closing.Token);
                return await ExecuteLockedAsync(sql, linked.Token).ConfigureAwait(false);
            }
            finally
            {
                _ = _gate.Writer.TryWrite(0);
            }
        }
        catch (Exception error)
        {
            SqlDiagnostic.Attach(error, original, sql);
            throw;
        }
    }

    /// <inheritdoc/>
    public async ValueTask<IReadOnlyList<IReadOnlyDictionary<string, object?>>> ExecuteReturningAsync(string sql, CancellationToken cancellationToken)
    {
        var original = sql;
        try
        {
            sql = SqlComments.Prepare(sql, cancellationToken);
            ArgumentNullException.ThrowIfNull(sql);
            cancellationToken.ThrowIfCancellationRequested();
            await EnterAsync(cancellationToken).ConfigureAwait(false);
            try
            {
                using var linked = CancellationTokenSource.CreateLinkedTokenSource(cancellationToken, _closing.Token);
                return await ReturningLockedAsync(sql, linked.Token).ConfigureAwait(false);
            }
            finally
            {
                _ = _gate.Writer.TryWrite(0);
            }
        }
        catch (Exception error)
        {
            SqlDiagnostic.Attach(error, original, sql);
            throw;
        }
    }

    /// <inheritdoc/>
    public async ValueTask DisposeAsync()
    {
        if (!_closing.IsCancellationRequested)
        {
            await _closing.CancelAsync().ConfigureAwait(false);
        }

        _ = await _gate.Reader.ReadAsync().ConfigureAwait(false);
        try
        {
            if (_state is { Bindings: var bindings })
            {
                _transaction = null;
                _state = null;
                _liveDatabases.Clear();
                _closing.Dispose();
                foreach (var database in bindings.Values)
                {
                    await database.CloseAsync().ConfigureAwait(false);
                }
            }
        }
        finally
        {
            _ = _gate.Writer.TryWrite(0);
        }
    }

    /// <summary>Reserves an alias before opening an owned handle.</summary>
    /// <param name="alias">Catalog name.</param>
    /// <param name="borrowed">Optional host handle.</param>
    /// <param name="path">Path for an owned attachment.</param>
    /// <param name="readOnly">Mutation restriction.</param>
    /// <param name="token">Opening cancellation.</param>
    /// <returns>The publication operation.</returns>
    /// <exception cref="InvalidOperationException">The alias is already bound.</exception>
    private async ValueTask AddAsync(string alias, SqlAttachedDatabase? borrowed, string? path, bool readOnly, CancellationToken token)
    {
        SqlAttachmentCommand.ValidateAlias(alias);
        _ = await _gate.Reader.ReadAsync(token).ConfigureAwait(false);
        try
        {
            var state = State;
            RequireIdle();
            var bindings = state.Bindings;
            if (bindings.ContainsKey(alias))
            {
                throw new InvalidOperationException("The catalog alias is already attached.");
            }

            var database = borrowed ?? LiveAttachment(path!, readOnly) ?? (path == ":memory:"
                ? new SqlAttachedDatabase(new Database(), readOnly)
                : new SqlAttachedDatabase(await SqlAttachmentFile.OpenAsync(_grant, path!, readOnly, token).ConfigureAwait(false), readOnly, true));
            if (borrowed is null)
            {
                database.Executor.HostState.MemoryOwner = _primary.Executor.HostState;
            }

            var updated = new Dictionary<string, SqlAttachedDatabase>(bindings, bindings.Comparer) { [alias] = database };
            ProtectTemporary(updated.Values);
            _state = new(updated, state.Selection);
        }
        finally
        {
            _ = _gate.Writer.TryWrite(0);
        }
    }

    /// <summary>Requires encrypted temporary files for every catalog when queries can combine it with an encrypted one.</summary>
    /// <param name="attached">Attached catalogs.</param>
    private void ProtectTemporary(IEnumerable<SqlAttachedDatabase> attached)
    {
        var states = new List<SqlConnectionRandom> { _primary.Current.RandomState, _primary.Executor.HostState };
        foreach (var database in attached)
        {
            states.Add(database.Current.RandomState);
            states.Add(database.Executor.HostState);
        }

        if (states.Exists(static state => state.ProtectTemporary))
        {
            states.ForEach(static state => state.MarkProtected());
        }
    }

    /// <summary>Publishes aliases and the active namespace together for lock-free query binding.</summary>
    /// <param name="Bindings">Immutable after publication.</param>
    /// <param name="Selection">Connection-local USE target, or null for the primary handle defaults.</param>
    private sealed record CatalogState(Dictionary<string, SqlAttachedDatabase> Bindings, SqlCatalogSelection? Selection);
}
