// Copyright (c) 2019-2026 Chris Pulman and contributors. All rights reserved.
// Chris Pulman and contributors licenses this file to you under the MIT license.
// See the LICENSE file in the project root for full license information.

using System.Collections.Concurrent;
using System.Collections.Immutable;
using System.Runtime.CompilerServices;
using System.Text.RegularExpressions;

namespace ReactiveDB;

/// <summary>Stores immutable rows keyed by a unique primary key.</summary>
/// <typeparam name="TKey">Primary key type.</typeparam>
/// <typeparam name="TRow">Immutable row type.</typeparam>
[System.Diagnostics.DebuggerDisplay("Version = {Version}")]
public sealed class Table<TKey, TRow> : ITableState
    where TKey : notnull
{
    /// <summary>Columns of a table without a definition.</summary>
    private static readonly OrderedDictionary<string, Func<TRow, object?>> NoColumns = [];

    /// <summary>Extracts each row's identity.</summary>
    private readonly Func<TRow, TKey> _keySelector;

    /// <summary>Column accessors for catalog queries.</summary>
    private readonly OrderedDictionary<string, Func<TRow, object?>> _columns = NoColumns;

    /// <summary>Optional constructor for SQL writes.</summary>
    private readonly Func<IReadOnlyDictionary<string, object?>, TRow>? _factory;

    /// <summary>Explicit conflict target for SQL inserts.</summary>
    private readonly ImmutableHashSet<string> _keyColumns = ImmutableHashSet<string>.Empty;

    /// <summary>Keys changed by a single isolated SQL statement.</summary>
    private readonly HashSet<TKey>? _localKeys;

    /// <summary>Latest atomic state.</summary>
    private Snapshot _current;

    /// <summary>Initializes a new instance of the <see cref="Table{TKey, TRow}"/> class.</summary>
    /// <param name="keySelector">Extracts the primary key.</param>
    public Table(Func<TRow, TKey> keySelector)
    {
        ArgumentNullException.ThrowIfNull(keySelector);
        _keySelector = keySelector;
        _current = new(0, ImmutableDictionary<TKey, TRow>.Empty);
    }

    /// <summary>Initializes a new instance of the <see cref="Table{TKey, TRow}"/> class for the catalog.</summary>
    /// <param name="definition">Table schema.</param>
    internal Table(TableDefinition<TKey, TRow> definition)
        : this(definition.KeySelector)
    {
        _columns = definition.Columns;
        _factory = definition.RowFactory;
        _keyColumns = definition.KeyColumns;
    }

    /// <summary>Initializes a new instance of the <see cref="Table{TKey, TRow}"/> class from a recovered index.</summary>
    /// <param name="definition">Application-provided table schema.</param>
    /// <param name="snapshot">Reconstructed table state.</param>
    internal Table(TableDefinition<TKey, TRow> definition, Snapshot snapshot)
        : this(definition) => _current = snapshot;

    /// <summary>Initializes a new instance of the <see cref="Table{TKey, TRow}"/> class with a private notification channel.</summary>
    /// <param name="source">Table whose immutable index is shared.</param>
    /// <param name="trackChanges">Collect touched keys for incremental commits.</param>
    /// <param name="localKeys">Optional single-writer statement tracker.</param>
    private Table(Table<TKey, TRow> source, bool trackChanges, HashSet<TKey>? localKeys = null)
    {
        _localKeys = localKeys;
        ChangedKeys = trackChanges ? new() : null;
        _keySelector = source._keySelector;
        _columns = source._columns;
        _factory = source._factory;
        _keyColumns = source._keyColumns;
        var state = source.Current;
        _current = new(state.Version, state.Rows);
    }

    /// <summary>Gets the latest committed version.</summary>
    public long Version => Current.Version;

    /// <summary>Gets the index and version from one atomic read.</summary>
    public Snapshot Current => Volatile.Read(ref _current);

    /// <summary>Gets keys touched by a transaction, including both sides of key moves.</summary>
    internal ConcurrentDictionary<TKey, byte>? ChangedKeys { get; }

    /// <summary>Reads a consistent snapshot.</summary>
    /// <returns>Rows in unspecified order.</returns>
    [MethodImpl(MethodImplOptions.AggressiveInlining)]
    public IAsyncEnumerable<TRow> ReadAsync() => ReadAsync(CancellationToken.None);

    /// <summary>Reads a consistent snapshot.</summary>
    /// <param name="cancellationToken">Cancels enumeration.</param>
    /// <returns>Rows in unspecified order.</returns>
    [MethodImpl(MethodImplOptions.AggressiveInlining)]
    public IAsyncEnumerable<TRow> ReadAsync(CancellationToken cancellationToken) => Current.ReadAsync(cancellationToken);

    /// <summary>Observes the initial snapshot and the latest snapshot after each change.</summary>
    /// <returns>Versioned snapshots. Slow consumers skip intermediate versions.</returns>
    [MethodImpl(MethodImplOptions.AggressiveInlining)]
    public IAsyncEnumerable<Snapshot> WatchAsync() => WatchCoreAsync(CancellationToken.None);

    /// <summary>Observes snapshots until cancellation or disposal.</summary>
    /// <param name="cancellationToken">Cancels pending waits.</param>
    /// <returns>The latest committed snapshots.</returns>
    [MethodImpl(MethodImplOptions.AggressiveInlining)]
    public IAsyncEnumerable<Snapshot> WatchAsync(CancellationToken cancellationToken) => WatchCoreAsync(cancellationToken);

    /// <summary>Inserts an atomic batch.</summary>
    /// <param name="rows">Rows with unique keys.</param>
    /// <returns>Committed version.</returns>
    [MethodImpl(MethodImplOptions.AggressiveInlining)]
    public ValueTask<long> InsertAsync(IEnumerable<TRow> rows) => InsertAsync(rows, CancellationToken.None);

    /// <summary>Inserts an atomic batch.</summary>
    /// <param name="rows">Rows with unique keys.</param>
    /// <param name="cancellationToken">Cancels before commit.</param>
    /// <returns>Committed version.</returns>
    [MethodImpl(MethodImplOptions.AggressiveInlining)]
    public ValueTask<long> InsertAsync(IEnumerable<TRow> rows, CancellationToken cancellationToken) =>
        WriteAsync(rows, false, cancellationToken);

    /// <summary>Consumes an asynchronous source and publishes its rows in one atomic insert.</summary>
    /// <param name="source">Finite row stream.</param>
    /// <param name="cancellationToken">Cancels ingestion before publication.</param>
    /// <returns>Committed version.</returns>
    public async ValueTask<long> InsertFromAsync(IAsyncEnumerable<TRow> source, CancellationToken cancellationToken)
    {
        ArgumentNullException.ThrowIfNull(source);
        var batch = new List<TRow>();
        var cursor = source.GetAsyncEnumerator(cancellationToken);
        try
        {
            while (await cursor.MoveNextAsync().ConfigureAwait(false))
            {
                cancellationToken.ThrowIfCancellationRequested();
                batch.Add(cursor.Current);
            }
        }
        finally
        {
            await cursor.DisposeAsync().ConfigureAwait(false);
        }

        return await InsertAsync(batch, cancellationToken).ConfigureAwait(false);
    }

    /// <summary>Inserts or replaces rows in one commit.</summary>
    /// <param name="rows">Rows to write. Last value wins.</param>
    /// <param name="cancellationToken">Cancels before commit.</param>
    /// <returns>Committed version.</returns>
    [MethodImpl(MethodImplOptions.AggressiveInlining)]
    public ValueTask<long> UpsertAsync(IEnumerable<TRow> rows, CancellationToken cancellationToken) =>
        WriteAsync(rows, true, cancellationToken);

    /// <summary>Deletes matching rows atomically.</summary>
    /// <param name="predicate">Pure filter that may run again under contention.</param>
    /// <param name="cancellationToken">Cancels before commit.</param>
    /// <returns>Committed version.</returns>
    public ValueTask<long> DeleteAsync(Func<TRow, bool> predicate, CancellationToken cancellationToken)
    {
        ArgumentNullException.ThrowIfNull(predicate);
        return new(Delete(predicate, cancellationToken));
    }

    /// <summary>Replaces matching rows atomically. Selectors may be repeated after a concurrent commit.</summary>
    /// <param name="predicate">Selects rows from the original snapshot.</param>
    /// <param name="update">Pure transformation, including any primary key change.</param>
    /// <param name="cancellationToken">Cancels before publication.</param>
    /// <returns>The resulting commit version.</returns>
    /// <exception cref="InvalidOperationException">The final state would contain duplicate keys.</exception>
    public ValueTask<long> UpdateAsync(Func<TRow, bool> predicate, Func<TRow, TRow> update, CancellationToken cancellationToken)
    {
        ArgumentNullException.ThrowIfNull(predicate);
        ArgumentNullException.ThrowIfNull(update);
        return new(Update(predicate, update, cancellationToken));
    }

    /// <inheritdoc/>
    IEnumerable<string> ITableState.ColumnNames => _columns.Keys;

    /// <inheritdoc/>
    long? ITableState.RowCount => Current.Rows.Count;

    /// <inheritdoc/>
    bool ITableState.CanInsert => _factory is not null;

    /// <inheritdoc/>
    [System.Runtime.CompilerServices.MethodImpl(System.Runtime.CompilerServices.MethodImplOptions.AggressiveInlining)]
    int ITableState.SerializationWork(bool journal) => journal && ChangedKeys is not null ? ChangedKeys.Count : Current.Rows.Count;

    /// <inheritdoc/>
    [MethodImpl(MethodImplOptions.AggressiveInlining)]
    ITableState ITableState.Fork(bool trackChanges) => new Table<TKey, TRow>(this, trackChanges);

    /// <inheritdoc/>
    ITableState ITableState.ForkStaged()
    {
        var copy = new Table<TKey, TRow>(this, ChangedKeys is not null);
        if (ChangedKeys is { } changes)
        {
            foreach (var pair in changes)
            {
                _ = copy.ChangedKeys!.TryAdd(pair.Key, 0);
            }
        }

        return copy;
    }

    /// <inheritdoc/>
    [MethodImpl(MethodImplOptions.AggressiveInlining)]
    ValueTask<long> ITableState.ExecuteAsync(Match command, SqlWriteContext context, List<IReadOnlyDictionary<string, object?>>? output, CancellationToken token)
    {
        var projection = output is null ? null : new SqlReturning<TRow>(command, _columns, output, context.Transaction.Started);
        return new SqlWriter<TKey, TRow>(this, _columns, _keySelector, _factory, _keyColumns, projection).ExecuteAsync(command, context, token);
    }

    /// <inheritdoc/>
    SqlResult ISqlSource.Query(Match statement, SqlCatalog catalog, CancellationToken cancellationToken)
    {
        if (_columns.Count == 0)
        {
            throw new InvalidOperationException("Register column selectors with WithColumn before creating the table.");
        }

        return SqlExtensions.Bind(ReadAsync(cancellationToken), statement, _columns, cancellationToken);
    }

    /// <summary>Stages one isolated SQL statement with a single writer.</summary>
    /// <param name="keys">Receives affected row identities.</param>
    /// <returns>Private writable table.</returns>
    [MethodImpl(MethodImplOptions.AggressiveInlining)]
    internal Table<TKey, TRow> Stage(HashSet<TKey> keys) => new(this, false, keys);

    /// <summary>Deletes matching rows atomically on the current thread.</summary>
    /// <param name="predicate">Pure filter that may run again under contention.</param>
    /// <param name="cancellationToken">Cancels before commit.</param>
    /// <returns>Committed version.</returns>
    [MethodImpl(MethodImplOptions.NoInlining)]
    internal long Delete(Func<TRow, bool> predicate, CancellationToken cancellationToken)
    {
        while (true)
        {
            var before = Volatile.Read(ref _current);
            var builder = before.Rows.ToBuilder();
            foreach (var pair in before.Rows)
            {
                cancellationToken.ThrowIfCancellationRequested();
                if (!predicate(pair.Value))
                {
                    continue;
                }

                Track(pair.Key);
                _ = builder.Remove(pair.Key);
            }

            if (TryCommit(before, builder.ToImmutable(), cancellationToken, out var version))
            {
                return version;
            }
        }
    }

    /// <summary>Replaces matching rows atomically on the current thread.</summary>
    /// <param name="predicate">Selects rows from the original snapshot.</param>
    /// <param name="update">Pure transformation, including any primary key change.</param>
    /// <param name="cancellationToken">Cancels before publication.</param>
    /// <returns>The resulting commit version.</returns>
    [MethodImpl(MethodImplOptions.NoInlining)]
    internal long Update(Func<TRow, bool> predicate, Func<TRow, TRow> update, CancellationToken cancellationToken)
    {
        while (true)
        {
            var before = Current;
            var rows = Transform(before, predicate, update, cancellationToken);
            if (TryCommit(before, rows, cancellationToken, out var version))
            {
                return version;
            }
        }
    }

    /// <summary>Inserts new keys and conditionally replaces conflicts in one snapshot.</summary>
    /// <param name="batch">Materialized proposed rows.</param>
    /// <param name="lookup">Resolve the target row identity.</param>
    /// <param name="filter">Checks both versions of a conflicting row.</param>
    /// <param name="replace">Constructs the updated row.</param>
    /// <param name="projection">Optional projection of accepted rows.</param>
    /// <param name="token">Cancellation before publication.</param>
    /// <returns>Number of inserted and updated keys.</returns>
    /// <exception cref="InvalidOperationException">A replacement collides with a different key.</exception>
    internal long Merge(
        List<TRow> batch,
        Func<TRow, TKey> lookup,
        Func<(TRow Stored, TRow Proposed), bool> filter,
        Func<(TRow Stored, TRow Proposed), TRow> replace,
        SqlReturning<TRow>? projection,
        CancellationToken token)
    {
        while (true)
        {
            var before = Current;
            var (count, rows) = StageMerge(before, batch, lookup, filter, replace, projection, token);
            if (TryCommit(before, rows, token, out _))
            {
                return count;
            }
        }
    }

    /// <summary>Publishes all staged changes together, allowing swaps of vacated keys.</summary>
    /// <param name="before">Matched snapshot.</param>
    /// <param name="removed">Deleted or replaced identities.</param>
    /// <param name="added">New and replacement rows.</param>
    /// <param name="token">Cancellation before publication.</param>
    /// <exception cref="InvalidOperationException">Duplicate key or concurrent write.</exception>
    internal void ApplyChanges(Snapshot before, List<TKey> removed, List<TRow> added, CancellationToken token)
    {
        var builder = before.Rows.ToBuilder();
        foreach (var key in removed)
        {
            token.ThrowIfCancellationRequested();
            _ = builder.Remove(key);
            Track(key);
        }

        foreach (var row in added)
        {
            token.ThrowIfCancellationRequested();
            var key = _keySelector(row);
            if (!builder.TryAdd(key, row))
            {
                throw SqlDiagnostic.Constraint("Statement would create a duplicate primary key.");
            }

            Track(key);
        }

        if (!TryCommit(before, builder.ToImmutable(), token, out _))
        {
            throw new InvalidOperationException("Statement target changed during execution.");
        }
    }

    /// <summary>Records a touched identity for journaling or constraint checks.</summary>
    /// <param name="key">Row identity.</param>
    [MethodImpl(MethodImplOptions.AggressiveInlining)]
    private void Track(TKey key)
    {
        _ = ChangedKeys?.TryAdd(key, 0);
        _ = _localKeys?.Add(key);
    }

    /// <summary>Applies distinct incoming keys against one index version.</summary>
    /// <param name="before">Original rows.</param>
    /// <param name="batch">Proposed input.</param>
    /// <param name="lookup">Resolve the target row identity.</param>
    /// <param name="filter">Condition for a replacement.</param>
    /// <param name="replace">Replacement selector.</param>
    /// <param name="projection">Optional result set.</param>
    /// <param name="token">Cancellation before publication.</param>
    /// <returns>Accepted row count and proposed index.</returns>
    /// <exception cref="InvalidOperationException">A new key already exists.</exception>
    private (long Count, ImmutableDictionary<TKey, TRow> Rows) StageMerge(
        Snapshot before,
        List<TRow> batch,
        Func<TRow, TKey> lookup,
        Func<(TRow Stored, TRow Proposed), bool> filter,
        Func<(TRow Stored, TRow Proposed), TRow> replace,
        SqlReturning<TRow>? projection,
        CancellationToken token)
    {
        var builder = before.Rows.ToBuilder();
        long affected = 0;
        foreach (var proposed in batch)
        {
            token.ThrowIfCancellationRequested();
            var key = lookup(proposed);
            var row = proposed;
            if (before.Rows.TryGetValue(key, out var stored))
            {
                if (!filter((stored, proposed)))
                {
                    continue;
                }

                row = replace((stored, proposed));
                var updatedKey = _keySelector(row);
                Track(key);
                if (before.Rows.KeyComparer.Equals(key, updatedKey))
                {
                    builder[key] = row;
                    Accepted(row);
                    continue;
                }

                _ = builder.Remove(key);
                key = updatedKey;
            }

            if (!builder.TryAdd(key, row))
            {
                throw SqlDiagnostic.Constraint("Conflict update would create a duplicate primary key.");
            }

            Track(key);
            Accepted(row);
        }

        return (affected, builder.ToImmutable());

        void Accepted(TRow row)
        {
            projection?.Add(row);
            affected++;
        }
    }

    /// <summary>Waits for a new committed snapshot between emissions.</summary>
    /// <param name="cancellationToken">Cancels observation.</param>
    /// <returns>Latest snapshots.</returns>
    private async IAsyncEnumerable<Snapshot> WatchCoreAsync([EnumeratorCancellation] CancellationToken cancellationToken)
    {
        while (true)
        {
            cancellationToken.ThrowIfCancellationRequested();
            var snapshot = Volatile.Read(ref _current);
            yield return snapshot;
            await snapshot.Changed.Task.WaitAsync(cancellationToken).ConfigureAwait(false);
        }
    }

    /// <summary>Applies key moves after removing all vacated keys, allowing swaps.</summary>
    /// <param name="before">Original snapshot.</param>
    /// <param name="predicate">Selection predicate.</param>
    /// <param name="update">Replacement selector.</param>
    /// <param name="cancellationToken">Cancels the scan.</param>
    /// <returns>The proposed index.</returns>
    /// <exception cref="InvalidOperationException">A primary key conflicts.</exception>
    private ImmutableDictionary<TKey, TRow> Transform(Snapshot before, Func<TRow, bool> predicate, Func<TRow, TRow> update, CancellationToken cancellationToken)
    {
        var builder = before.Rows.ToBuilder();
        var moved = new List<KeyValuePair<TKey, TRow>>();
        foreach (var pair in before.Rows)
        {
            cancellationToken.ThrowIfCancellationRequested();
            if (!predicate(pair.Value))
            {
                continue;
            }

            Track(pair.Key);
            var row = update(pair.Value);
            var key = _keySelector(row);
            if (before.Rows.KeyComparer.Equals(pair.Key, key))
            {
                builder[key] = row;
            }
            else
            {
                _ = builder.Remove(pair.Key);
                Track(key);
                moved.Add(new(key, row));
            }
        }

        foreach (var pair in moved)
        {
            cancellationToken.ThrowIfCancellationRequested();
            if (!builder.TryAdd(pair.Key, pair.Value))
            {
                throw SqlDiagnostic.Constraint("Update would create a duplicate primary key.");
            }
        }

        return builder.ToImmutable();
    }

    /// <summary>Rebases a materialized batch after collisions.</summary>
    /// <param name="rows">Incoming rows.</param>
    /// <param name="replace">Whether to replace existing rows.</param>
    /// <param name="cancellationToken">Cancels before publication.</param>
    /// <returns>Committed version.</returns>
    /// <exception cref="InvalidOperationException">A key conflicts on insert.</exception>
    private ValueTask<long> WriteAsync(IEnumerable<TRow> rows, bool replace, CancellationToken cancellationToken)
    {
        ArgumentNullException.ThrowIfNull(rows);
        cancellationToken.ThrowIfCancellationRequested();
        var batch = rows as IReadOnlyList<TRow> ?? Buffer(rows, cancellationToken);

        static List<TRow> Buffer(IEnumerable<TRow> input, CancellationToken token)
        {
            var buffer = new List<TRow>();
            foreach (var row in input)
            {
                token.ThrowIfCancellationRequested();
                buffer.Add(row);
            }

            return buffer;
        }

        while (true)
        {
            var before = Volatile.Read(ref _current);
            var builder = before.Rows.ToBuilder();
            for (var index = 0; index < batch.Count; index++)
            {
                cancellationToken.ThrowIfCancellationRequested();
                var row = batch[index];
                var key = _keySelector(row);
                if (!replace && builder.ContainsKey(key))
                {
                    throw SqlDiagnostic.Constraint("Duplicate primary key.");
                }

                Track(key);
                builder[key] = row;
            }

            if (TryCommit(before, builder.ToImmutable(), cancellationToken, out var version))
            {
                return new(version);
            }
        }
    }

    /// <summary>Publishes the complete index only if its base is still current.</summary>
    /// <param name="before">Original snapshot.</param>
    /// <param name="rows">Proposed index.</param>
    /// <param name="cancellationToken">Cancels before commit.</param>
    /// <param name="version">Committed version on success.</param>
    /// <returns>Whether the operation succeeded.</returns>
    private bool TryCommit(Snapshot before, ImmutableDictionary<TKey, TRow> rows, CancellationToken cancellationToken, out long version)
    {
        cancellationToken.ThrowIfCancellationRequested();
        if (ReferenceEquals(before.Rows, rows))
        {
            version = before.Version;
            return true;
        }

        version = before.Version + 1;
        var after = new Snapshot(version, rows);
        if (!ReferenceEquals(Interlocked.CompareExchange(ref _current, after, before), before))
        {
            return false;
        }

        before.Changed.SetResult();
        return true;
    }

    /// <summary>Represents one committed table state.</summary>
    [System.Diagnostics.DebuggerDisplay("Version = {Version}, Count = {Rows.Count}")]
    public sealed class Snapshot
    {
        /// <summary>Initializes a new instance of the <see cref="Snapshot"/> class.</summary>
        /// <param name="version">Commit number.</param>
        /// <param name="rows">Primary key index.</param>
        internal Snapshot(long version, ImmutableDictionary<TKey, TRow> rows)
        {
            Version = version;
            Rows = rows;
        }

        /// <summary>Gets the commit version.</summary>
        public long Version { get; }

        /// <summary>Gets the immutable primary key index.</summary>
        public ImmutableDictionary<TKey, TRow> Rows { get; }

        /// <summary>Gets the notification for the next commit.</summary>
        internal TaskCompletionSource Changed { get; } = new(TaskCreationOptions.RunContinuationsAsynchronously);

        /// <summary>Streams this snapshot independently of subsequent commits.</summary>
        /// <param name="cancellationToken">Cancels the scan.</param>
        /// <returns>Snapshot rows.</returns>
        internal async IAsyncEnumerable<TRow> ReadAsync([EnumeratorCancellation] CancellationToken cancellationToken)
        {
            cancellationToken.ThrowIfCancellationRequested();
            var scanned = 0;
            foreach (var pair in Rows)
            {
                cancellationToken.ThrowIfCancellationRequested();
                if (AsyncWork.Scanned(ref scanned))
                {
                    await AsyncWork.Yield();
                    cancellationToken.ThrowIfCancellationRequested();
                }

                yield return pair.Value;
            }
        }
    }
}
