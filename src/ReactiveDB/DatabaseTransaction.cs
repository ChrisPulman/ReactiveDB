// Copyright (c) 2019-2026 Chris Pulman and contributors. All rights reserved.
// Chris Pulman and contributors licenses this file to you under the MIT license.
// See the LICENSE file in the project root for full license information.

using System.Collections.Immutable;

namespace ReactiveDB;

/// <summary>Stages catalog and table changes for one transaction. Use from one logical writer.</summary>
[System.Diagnostics.DebuggerDisplay("Base version = {Basis.Version}")]
public sealed class DatabaseTransaction
{
    /// <summary>Locally writable copies indexed by name.</summary>
    private readonly ImmutableDictionary<string, ITableState>.Builder _writes;

    /// <summary>Whether existing tables need a journal change set.</summary>
    private readonly bool _trackChanges;

    /// <summary>Entries that have not been replaced or dropped.</summary>
    private ImmutableDictionary<string, ITableState> _originals;

    /// <summary>Initializes a new instance of the <see cref="DatabaseTransaction"/> class.</summary>
    /// <param name="basis">Consistent base version.</param>
    /// <param name="trackChanges">Whether to collect touched primary keys.</param>
    internal DatabaseTransaction(DatabaseSnapshot basis, bool trackChanges)
    {
        _writes = ImmutableDictionary.CreateBuilder<string, ITableState>(basis.Tables.KeyComparer);
        _trackChanges = trackChanges;
        Basis = basis;
        _originals = basis.Tables;
    }

    /// <summary>Gets the immutable state preceding all staged operations.</summary>
    public DatabaseSnapshot Basis { get; }

    /// <summary>Gets the staging handles with their transaction-local change sets.</summary>
    internal IReadOnlyDictionary<string, ITableState> Writes => _writes;

    /// <summary>Creates a new table in this transaction.</summary>
    /// <typeparam name="TKey">Primary key type.</typeparam>
    /// <typeparam name="TRow">Immutable row type.</typeparam>
    /// <param name="definition">Table name and primary key extractor.</param>
    /// <returns>The writable table.</returns>
    /// <exception cref="InvalidOperationException">The name already exists.</exception>
    public Table<TKey, TRow> Create<TKey, TRow>(TableDefinition<TKey, TRow> definition)
        where TKey : notnull
    {
        ArgumentNullException.ThrowIfNull(definition);
        var name = definition.Name;
        var table = new Table<TKey, TRow>(definition);
        if (_originals.ContainsKey(name) || !_writes.TryAdd(name, table))
        {
            throw new InvalidOperationException("Table already exists.");
        }

        return table;
    }

    /// <summary>Opens the transaction's writable table, including earlier staged changes.</summary>
    /// <typeparam name="TKey">Primary key type.</typeparam>
    /// <typeparam name="TRow">Stored row type.</typeparam>
    /// <param name="definition">Existing table identifier.</param>
    /// <returns>The transaction-local table.</returns>
    public Table<TKey, TRow> Open<TKey, TRow>(TableDefinition<TKey, TRow> definition)
        where TKey : notnull
    {
        ArgumentNullException.ThrowIfNull(definition);
        var name = definition.Name;
        if (_writes.TryGetValue(name, out var existing))
        {
            return (Table<TKey, TRow>)existing;
        }

        var table = (Table<TKey, TRow>)_originals[name].Fork(_trackChanges);
        _writes.Add(name, table);
        return table;
    }

    /// <summary>Removes an existing table from this transaction.</summary>
    /// <param name="name">Table identifier.</param>
    /// <exception cref="KeyNotFoundException">No table has this name.</exception>
    public void Drop(string name)
    {
        if (!_writes.Remove(name) && !_originals.ContainsKey(name))
        {
            throw new KeyNotFoundException(name);
        }

        _originals = _originals.Remove(name);
    }

    /// <summary>Resolves SELECT against the transaction's current staged tables.</summary>
    /// <param name="sql">Query text.</param>
    /// <param name="cancellationToken">Enumeration cancellation.</param>
    /// <returns>Rows at the time this query was created.</returns>
    [System.Runtime.CompilerServices.MethodImpl(System.Runtime.CompilerServices.MethodImplOptions.AggressiveInlining)]
    public IAsyncEnumerable<IReadOnlyDictionary<string, object?>> QuerySql(string sql, CancellationToken cancellationToken) =>
        CatalogQuery.Execute(sql, name => _writes.TryGetValue(name, out var staged) ? staged : _originals[name], cancellationToken);

    /// <summary>Detaches staged tables so escaped handles cannot mutate committed data.</summary>
    /// <returns>A complete candidate snapshot.</returns>
    internal DatabaseSnapshot Freeze()
    {
        var catalog = _originals.ToBuilder();
        foreach (var pair in _writes)
        {
            catalog[pair.Key] = pair.Value.Fork(false);
        }

        return new(Basis.Version + 1, catalog.ToImmutable(), _trackChanges ? Guid.NewGuid() : Guid.Empty);
    }
}
