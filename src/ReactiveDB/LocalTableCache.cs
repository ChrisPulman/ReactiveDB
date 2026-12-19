// Copyright (c) 2019-2026 Chris Pulman and contributors. All rights reserved.
// Chris Pulman and contributors licenses this file to you under the MIT license.
// See the LICENSE file in the project root for full license information.

using System.Collections.Immutable;
using System.Runtime.CompilerServices;

namespace ReactiveDB;

/// <summary>Retains bounded, immutable typed row arrays for repeated snapshot reads.</summary>
/// <typeparam name="TKey">Primary key type.</typeparam>
/// <typeparam name="TRow">Immutable row type.</typeparam>
[System.Diagnostics.DebuggerDisplay("Table = {_definition.Name}, Capacity = {_capacity}, RowCapacity = {_rowCapacity}")]
public sealed class LocalTableCache<TKey, TRow>
    where TKey : notnull
{
    /// <summary>Captures a database's current snapshot or a pinned snapshot.</summary>
    private readonly Func<DatabaseSnapshot> _capture;

    /// <summary>Typed table identifier.</summary>
    private readonly TableDefinition<TKey, TRow> _definition;

    /// <summary>Maximum retained versions.</summary>
    private readonly int _capacity;

    /// <summary>Maximum total retained row references.</summary>
    private readonly int _rowCapacity;

    /// <summary>Serializes cache publication and eviction.</summary>
    private readonly Lock _gate = new();

    /// <summary>Most recently used immutable indexes first.</summary>
    private readonly LinkedList<(ImmutableDictionary<TKey, TRow> Index, ImmutableArray<TRow> Rows)> _entries = new();

    /// <summary>Total retained row references.</summary>
    private int _retainedRows;

    /// <summary>Initializes a new instance of the <see cref="LocalTableCache{TKey, TRow}"/> class.</summary>
    /// <param name="capture">Snapshot capture.</param>
    /// <param name="definition">Typed table identifier.</param>
    /// <param name="capacity">Maximum retained versions.</param>
    /// <param name="rowCapacity">Maximum retained row references.</param>
    internal LocalTableCache(Func<DatabaseSnapshot> capture, TableDefinition<TKey, TRow> definition, int capacity, int rowCapacity)
    {
        ArgumentNullException.ThrowIfNull(definition);
        ArgumentOutOfRangeException.ThrowIfNegativeOrZero(capacity);
        ArgumentOutOfRangeException.ThrowIfNegativeOrZero(rowCapacity);
        _capture = capture;
        _definition = definition;
        _capacity = capacity;
        _rowCapacity = rowCapacity;
    }

    /// <summary>Materializes the currently captured table.</summary>
    /// <returns>Immutable rows.</returns>
    [MethodImpl(MethodImplOptions.AggressiveInlining)]
    public ValueTask<ImmutableArray<TRow>> ReadAllAsync() => ReadAllAsync(CancellationToken.None);

    /// <summary>Materializes an explicit immutable snapshot.</summary>
    /// <param name="snapshot">Snapshot to read.</param>
    /// <returns>Immutable rows.</returns>
    [MethodImpl(MethodImplOptions.AggressiveInlining)]
    public ValueTask<ImmutableArray<TRow>> ReadAllAsync(DatabaseSnapshot snapshot) => ReadAllAsync(snapshot, CancellationToken.None);

    /// <summary>Materializes the currently captured table, reusing an immutable array on cache hits.</summary>
    /// <param name="cancellationToken">Cancels lookup or materialization.</param>
    /// <returns>Rows in unspecified order.</returns>
    [MethodImpl(MethodImplOptions.AggressiveInlining)]
    public ValueTask<ImmutableArray<TRow>> ReadAllAsync(CancellationToken cancellationToken) =>
        ReadAllAsync(_capture(), cancellationToken);

    /// <summary>Reads an explicit immutable snapshot, including historical or independent databases.</summary>
    /// <param name="snapshot">Snapshot to read.</param>
    /// <param name="cancellationToken">Cancels lookup or materialization.</param>
    /// <returns>Immutable rows. Oversized results are returned without retention.</returns>
    public async ValueTask<ImmutableArray<TRow>> ReadAllAsync(DatabaseSnapshot snapshot, CancellationToken cancellationToken)
    {
        ArgumentNullException.ThrowIfNull(snapshot);
        cancellationToken.ThrowIfCancellationRequested();
        var index = ((Table<TKey, TRow>)snapshot.Tables[_definition.Name]).Current.Rows;
        lock (_gate)
        {
            cancellationToken.ThrowIfCancellationRequested();
            for (var node = _entries.First; node is not null; node = node.Next)
            {
                if (!ReferenceEquals(node.Value.Index, index))
                {
                    continue;
                }

                _entries.Remove(node);
                _entries.AddFirst(node);
                return node.Value.Rows;
            }
        }

        var rows = ImmutableArray.CreateBuilder<TRow>(index.Count);
        var scanned = 0;
        foreach (var pair in index)
        {
            cancellationToken.ThrowIfCancellationRequested();
            if (AsyncWork.Scanned(ref scanned))
            {
                await AsyncWork.Yield();
                cancellationToken.ThrowIfCancellationRequested();
            }

            rows.Add(pair.Value);
        }

        cancellationToken.ThrowIfCancellationRequested();
        return Publish(index, rows.MoveToImmutable(), cancellationToken);
    }

    /// <summary>Streams the currently captured table.</summary>
    /// <returns>Typed rows.</returns>
    [MethodImpl(MethodImplOptions.AggressiveInlining)]
    public IAsyncEnumerable<TRow> ReadAsync() => ReadAsync(CancellationToken.None);

    /// <summary>Captures the current snapshot immediately and streams its rows with enumeration cancellation.</summary>
    /// <param name="cancellationToken">Cancels materialization and enumeration.</param>
    /// <returns>Rows in unspecified order.</returns>
    [MethodImpl(MethodImplOptions.AggressiveInlining)]
    public IAsyncEnumerable<TRow> ReadAsync(CancellationToken cancellationToken) => ReadCoreAsync(_capture(), cancellationToken);

    /// <summary>Releases all retained indexes and arrays.</summary>
    public void Clear()
    {
        lock (_gate)
        {
            _entries.Clear();
            _retainedRows = 0;
        }
    }

    /// <summary>Publishes a completed miss or reuses the array another reader published first.</summary>
    /// <param name="index">Immutable source index.</param>
    /// <param name="result">Rows materialized from this index.</param>
    /// <param name="cancellationToken">Cancellation before publication.</param>
    /// <returns>The winning array, or the original result if it exceeds the retention limit.</returns>
    internal ImmutableArray<TRow> Publish(ImmutableDictionary<TKey, TRow> index, ImmutableArray<TRow> result, CancellationToken cancellationToken)
    {
        if (result.Length <= _rowCapacity)
        {
            lock (_gate)
            {
                cancellationToken.ThrowIfCancellationRequested();

                // Another reader may have completed the same miss while this reader yielded.
                for (var node = _entries.First; node is not null; node = node.Next)
                {
                    if (!ReferenceEquals(node.Value.Index, index))
                    {
                        continue;
                    }

                    _entries.Remove(node);
                    _entries.AddFirst(node);
                    return node.Value.Rows;
                }

                while (_entries.Count >= _capacity || _retainedRows > _rowCapacity - result.Length)
                {
                    _retainedRows -= _entries.Last!.Value.Rows.Length;
                    _entries.RemoveLast();
                }

                _ = _entries.AddFirst((index, result));
                _retainedRows += result.Length;
            }
        }

        return result;
    }

    /// <summary>Enumerates one captured version.</summary>
    /// <param name="snapshot">Captured immutable catalog.</param>
    /// <param name="cancellationToken">Enumeration cancellation.</param>
    /// <returns>Typed rows.</returns>
    private async IAsyncEnumerable<TRow> ReadCoreAsync(DatabaseSnapshot snapshot, [EnumeratorCancellation] CancellationToken cancellationToken)
    {
        cancellationToken.ThrowIfCancellationRequested();
        var table = (Table<TKey, TRow>)snapshot.Tables[_definition.Name];
        if (table.Current.Rows.Count > _rowCapacity)
        {
            var cursor = table.ReadAsync(cancellationToken).GetAsyncEnumerator(cancellationToken);
            try
            {
                while (await cursor.MoveNextAsync().ConfigureAwait(false))
                {
                    yield return cursor.Current;
                }
            }
            finally
            {
                await cursor.DisposeAsync().ConfigureAwait(false);
            }

            yield break;
        }

        var rows = await ReadAllAsync(snapshot, cancellationToken).ConfigureAwait(false);
        var scanned = 0;
        foreach (var row in rows)
        {
            cancellationToken.ThrowIfCancellationRequested();
            if (AsyncWork.Scanned(ref scanned))
            {
                await AsyncWork.Yield();
                cancellationToken.ThrowIfCancellationRequested();
            }

            yield return row;
        }
    }
}
