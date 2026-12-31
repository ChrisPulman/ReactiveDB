// Copyright (c) 2019-2026 Chris Pulman and contributors. All rights reserved.
// Chris Pulman and contributors licenses this file to you under the MIT license.
// See the LICENSE file in the project root for full license information.

using System.Collections.Immutable;
using System.Runtime.CompilerServices;

namespace ReactiveDB;

/// <summary>Publishes atomic, in-memory transactions spanning multiple named tables.</summary>
[System.Diagnostics.DebuggerDisplay("Version = {Current.Version}")]
public sealed partial class Database : ISqlReturningExecutor
{
    /// <summary>All tables and their common commit sequence.</summary>
    private DatabaseSnapshot _current = new(0, ImmutableDictionary.Create<string, ITableState>(StringComparer.OrdinalIgnoreCase)) { Extensions = DatabaseExtensionFactory.Create() };

    /// <summary>Host-granted directory for SQL file transfer.</summary>
    private SqlFileAccess? _files;

    /// <summary>Initializes a new instance of the <see cref="Database"/> class.</summary>
    public Database()
    {
    }

    /// <summary>Initializes a new instance of the <see cref="Database"/> class with application scalar bundles.</summary>
    /// <param name="extensions">Statically rooted bundles; selected once and activated with SQL LOAD.</param>
    /// <exception cref="ArgumentNullException">The sequence or an entry is null.</exception>
    /// <exception cref="InvalidOperationException">An extension identity or exported name collides.</exception>
    public Database(IEnumerable<ApplicationScalarExtension> extensions) =>
        _current = new(0, ImmutableDictionary.Create<string, ITableState>(StringComparer.OrdinalIgnoreCase)) { Extensions = DatabaseExtensionFactory.Create(extensions) };

    /// <summary>Initializes a new instance of the <see cref="Database"/> class with application scalar and table functions.</summary>
    /// <param name="extensions">Statically rooted scalar bundles.</param>
    /// <param name="tables">Table function bundles activated with SQL LOAD.</param>
    public Database(IEnumerable<ApplicationScalarExtension> extensions, IEnumerable<ApplicationTableExtension> tables) =>
        _current = new(0, ImmutableDictionary.Create<string, ITableState>(StringComparer.OrdinalIgnoreCase)) { Extensions = DatabaseExtensionFactory.Create(extensions, tables) };

    /// <summary>Initializes a new instance of the <see cref="Database"/> class with application functions.</summary>
    /// <param name="extensions">Statically rooted scalar bundles.</param>
    /// <param name="tables">Statically rooted table bundles.</param>
    /// <param name="aggregates">Statically rooted aggregate bundles activated with SQL LOAD.</param>
    public Database(IEnumerable<ApplicationScalarExtension> extensions, IEnumerable<ApplicationTableExtension> tables, IEnumerable<ApplicationAggregateExtension> aggregates) =>
        _current = new(0, ImmutableDictionary.Create<string, ITableState>(StringComparer.OrdinalIgnoreCase)) { Extensions = DatabaseExtensionFactory.Create(extensions, tables, aggregates) };

    /// <summary>Initializes a new instance of the <see cref="Database"/> class with a manifest.</summary>
    /// <param name="manifest">Application registrations and host policy.</param>
    private Database(ApplicationExtensionManifest manifest) =>
        _current = new(0, ImmutableDictionary.Create<string, ITableState>(StringComparer.OrdinalIgnoreCase)) { Extensions = DatabaseExtensionFactory.Create(manifest, () => Current) };

    /// <summary>Gets a consistent catalog for repeatable reads.</summary>
    public DatabaseSnapshot Current => Volatile.Read(ref _current);

    /// <summary>Gets or sets the only directory that SQL COPY, EXPORT DATABASE and IMPORT DATABASE may read or write.</summary>
    /// <exception cref="ArgumentException">The directory is a file-system root.</exception>
    /// <exception cref="DirectoryNotFoundException">The directory does not exist.</exception>
    /// <remarks>
    /// Null, the default, disables local SQL file access. Paths resolve relative to this directory and must stay inside it.
    /// COPY FROM accepts ordered input lists and file-name wildcards (* and ?) in one directory per pattern.
    /// The local grant rejects links and remote paths. Use <see cref="RemoteFiles"/> to register a remote object adapter.
    /// </remarks>
    public string? FileTransferRoot
    {
        get => Volatile.Read(ref _files)?.Root;
        set => Volatile.Write(ref _files, SqlFileAccess.Grant(value));
    }

    /// <summary>Gets or sets the host registration for SQL remote object reads and publication.</summary>
    public ISqlRemoteFileAccess? RemoteFiles { get; set; }

    /// <summary>Gets or sets the memory budget that this database shares with others, or null, the default, for separate statement limits.</summary>
    /// <remarks>A change applies to statements that start later. See <see cref="ReactiveDB.MemoryBudget"/> for the order in which statements receive memory.</remarks>
    public MemoryBudget? MemoryBudget
    {
        get => Current.RandomState.MemoryBudget;
        set => Current.RandomState.MemoryBudget = value;
    }

    /// <summary>Gets the current file grant for connection statements.</summary>
    internal SqlFileAccess? Files => Volatile.Read(ref _files);

    /// <summary>Creates an in-memory database with the extensions of a manifest.</summary>
    /// <param name="manifest">Registered extensions and the host policy. SQL LOAD activates an extension.</param>
    /// <returns>An empty database. Call <see cref="ReleaseExtensionsAsync"/> when it is no longer used.</returns>
    /// <exception cref="InvalidOperationException">An identity or export is repeated, a dependency is missing or cyclic, or an engine contract is not supported.</exception>
    public static Database Create(ApplicationExtensionManifest manifest)
    {
        ArgumentNullException.ThrowIfNull(manifest);
        return new(manifest);
    }

    /// <summary>Deactivates all extensions and disposes their resources. Later INSTALL and LOAD statements fail.</summary>
    /// <returns>Completion of the release.</returns>
    /// <exception cref="AggregateException">The resource of an extension failed to dispose.</exception>
    [MethodImpl(MethodImplOptions.AggressiveInlining)]
    public ValueTask ReleaseExtensionsAsync() => Current.Extensions!.Dispatcher.DisposeAsync();

    /// <summary>Opens a SQL-only session after the host authenticates a principal.</summary>
    /// <param name="principal">Authenticated identity corresponding to a catalog role or the local owner.</param>
    /// <returns>Session restricted to the principal's effective privileges.</returns>
    public DatabaseSqlSession OpenSqlSession(string principal) => new(principal, new PooledCatalog(new PooledSession(this, principal)));

    /// <inheritdoc/>
    public async ValueTask<IReadOnlyList<IReadOnlyDictionary<string, object?>>> ExecuteReturningAsync(string sql, CancellationToken cancellationToken)
    {
        var original = sql;
        try
        {
            sql = SqlComments.Prepare(sql, cancellationToken);
            var output = new List<IReadOnlyDictionary<string, object?>>();
            var command = new SqlCommand(sql, output);
            _ = await WriteAsync(command.StageAsync, cancellationToken).ConfigureAwait(false);
            return output;
        }
        catch (Exception error)
        {
            SqlDiagnostic.Attach(error, original, sql);
            throw;
        }
    }

    /// <summary>Executes one SQL mutation or static extension command.</summary>
    /// <param name="sql">SQL statement.</param>
    /// <param name="cancellationToken">Cancels before publication.</param>
    /// <returns>The number of affected rows.</returns>
    public async ValueTask<long> ExecuteSqlAsync(string sql, CancellationToken cancellationToken)
    {
        var original = sql;
        try
        {
            sql = SqlComments.Prepare(sql, cancellationToken);
            ArgumentNullException.ThrowIfNull(sql);
            if (SqlCheckpoint.TryParse(sql, out var catalog))
            {
                cancellationToken.ThrowIfCancellationRequested();
                SqlCheckpoint.ValidateCatalog(catalog);
                return 0;
            }

            if (await Current.Extensions!.Dispatcher.TryExecuteAsync(sql, cancellationToken).ConfigureAwait(false))
            {
                return 0;
            }

            cancellationToken.ThrowIfCancellationRequested();
            if (SqlSession.IsQueryVariable(sql))
            {
                return await new DatabaseTransaction(Current, false) { Files = Volatile.Read(ref _files), RemoteFiles = RemoteFiles }.ExecuteSqlAsync(sql, cancellationToken).ConfigureAwait(false);
            }

            if (Current.TryApplySession(sql) || SqlStatistics.TryAnalyze(sql, Current, cancellationToken))
            {
                return 0;
            }

            if (SqlTransfer.IsReadOnly(sql))
            {
                return await new DatabaseTransaction(Current, false) { Files = Volatile.Read(ref _files), RemoteFiles = RemoteFiles }.ExecuteSqlAsync(sql, cancellationToken).ConfigureAwait(false);
            }

            var command = new SqlCommand(sql);
            _ = await WriteAsync(command.StageAsync, cancellationToken).ConfigureAwait(false);
            return await command.Affected.ConfigureAwait(false);
        }
        catch (Exception error)
        {
            SqlDiagnostic.Attach(error, original, sql);
            throw;
        }
    }

    /// <summary>Executes a callback once. Failure, cancellation or a stale base aborts the entire transaction.</summary>
    /// <param name="write">Operations to stage and await before publication.</param>
    /// <param name="cancellationToken">Cancels before publication.</param>
    /// <returns>The committed version.</returns>
    /// <exception cref="InvalidOperationException">A concurrent transaction committed first.</exception>
    [MethodImpl(MethodImplOptions.AggressiveInlining)]
    public ValueTask<long> WriteAsync(Func<DatabaseTransaction, CancellationToken, ValueTask> write, CancellationToken cancellationToken) =>
        WriteCoreAsync(write, null, cancellationToken);

    /// <summary>Retries transactions that lose publication to a concurrent writer.</summary>
    /// <param name="write">Operations to stage for each attempt. The callback can run more than once.</param>
    /// <param name="options">Retry limits and delay policy.</param>
    /// <param name="cancellationToken">Cancels attempts and retry delays.</param>
    /// <returns>The committed version.</returns>
    [MethodImpl(MethodImplOptions.AggressiveInlining)]
    public ValueTask<long> WriteWithRetryAsync(
        Func<DatabaseTransaction, DatabaseWriteAttempt, CancellationToken, ValueTask> write,
        DatabaseWriteRetryOptions options,
        CancellationToken cancellationToken) =>
        DatabaseWriteRetry.ExecuteAsync(this, ExecuteAttemptAsync, write, options, cancellationToken);

    /// <summary>Yields the latest consistent catalog, coalescing updates for slow consumers.</summary>
    /// <param name="cancellationToken">Cancels observation.</param>
    /// <returns>Initial and subsequent database snapshots.</returns>
    public async IAsyncEnumerable<DatabaseSnapshot> WatchAsync([EnumeratorCancellation] CancellationToken cancellationToken)
    {
        while (true)
        {
            cancellationToken.ThrowIfCancellationRequested();
            var snapshot = Current;
            yield return snapshot;
            await snapshot.Changed.Task.WaitAsync(cancellationToken).ConfigureAwait(false);
        }
    }

    /// <summary>Executes one retry attempt against a fresh catalog snapshot.</summary>
    /// <param name="retry">Current retry state.</param>
    /// <param name="cancellationToken">Attempt cancellation.</param>
    /// <returns>The committed version.</returns>
    [MethodImpl(MethodImplOptions.AggressiveInlining)]
    private ValueTask<long> ExecuteAttemptAsync(DatabaseWriteRetry retry, CancellationToken cancellationToken) =>
        WriteCoreAsync(retry.WriteAsync, retry, cancellationToken);

    /// <summary>Stages and atomically publishes one transaction.</summary>
    /// <param name="write">Operations to stage before publication.</param>
    /// <param name="retry">Optional conflict reporting state.</param>
    /// <param name="cancellationToken">Cancels before publication.</param>
    /// <returns>The committed version.</returns>
    /// <exception cref="InvalidOperationException">A concurrent transaction committed first.</exception>
    private async ValueTask<long> WriteCoreAsync(Func<DatabaseTransaction, CancellationToken, ValueTask> write, DatabaseWriteRetry? retry, CancellationToken cancellationToken)
    {
        ArgumentNullException.ThrowIfNull(write);
        cancellationToken.ThrowIfCancellationRequested();
        var before = Current;
        var transaction = new DatabaseTransaction(before, false) { Files = Volatile.Read(ref _files), RemoteFiles = RemoteFiles };
        retry?.Begin(before.Version);
        var committed = false;
        try
        {
            await write(transaction, cancellationToken).ConfigureAwait(false);
            var after = transaction.Freeze();
            cancellationToken.ThrowIfCancellationRequested();
            var observed = Interlocked.CompareExchange(ref _current, after, before);
            if (!ReferenceEquals(before, observed))
            {
                if (retry is not null)
                {
                    return retry.Conflict(observed.Version);
                }

                throw new InvalidOperationException("Transaction conflict. A newer catalog version has committed.");
            }

            committed = true;
            before.Changed.SetResult();
            return after.Version;
        }
        finally
        {
            transaction.Finish(committed);
        }
    }
}
