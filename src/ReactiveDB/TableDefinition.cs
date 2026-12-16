// Copyright (c) 2019-2026 Chris Pulman and contributors. All rights reserved.
// Chris Pulman and contributors licenses this file to you under the MIT license.
// See the LICENSE file in the project root for full license information.

using System.Collections.Immutable;

namespace ReactiveDB;

/// <summary>Defines a typed table identifier and the primary key used on creation.</summary>
/// <typeparam name="TKey">Primary key type.</typeparam>
/// <typeparam name="TRow">Immutable row type.</typeparam>
[System.Diagnostics.DebuggerDisplay("{Name}")]
public sealed class TableDefinition<TKey, TRow>
    where TKey : notnull
{
    /// <summary>Initializes a new instance of the <see cref="TableDefinition{TKey, TRow}"/> class.</summary>
    /// <param name="name">Case-insensitive catalog name.</param>
    /// <param name="keySelector">Primary key selector.</param>
    public TableDefinition(string name, Func<TRow, TKey> keySelector)
    {
        ArgumentException.ThrowIfNullOrWhiteSpace(name);
        ArgumentNullException.ThrowIfNull(keySelector);
        Name = name;
        KeySelector = keySelector;
        Columns = new OrderedDictionary<string, Func<TRow, object?>>(StringComparer.OrdinalIgnoreCase);
    }

    /// <summary>Initializes a new instance of the <see cref="TableDefinition{TKey, TRow}"/> class with one additional column.</summary>
    /// <param name="original">Base table definition.</param>
    /// <param name="name">New column name.</param>
    /// <param name="read">Column accessor.</param>
    /// <param name="key">Whether the column belongs to the primary key.</param>
    private TableDefinition(TableDefinition<TKey, TRow> original, string name, Func<TRow, object?> read, bool key)
    {
        Name = original.Name;
        KeySelector = original.KeySelector;
        RowFactory = original.RowFactory;
        KeyColumns = key ? original.KeyColumns.Add(name) : original.KeyColumns;
        var columns = new OrderedDictionary<string, Func<TRow, object?>>(original.Columns, StringComparer.OrdinalIgnoreCase);
        columns.Add(name, read);
        Columns = columns;
    }

    /// <summary>Initializes a new instance of the <see cref="TableDefinition{TKey, TRow}"/> class with SQL row construction.</summary>
    /// <param name="original">Base table definition.</param>
    /// <param name="factory">Constructor for immutable rows.</param>
    private TableDefinition(TableDefinition<TKey, TRow> original, Func<IReadOnlyDictionary<string, object?>, TRow> factory)
    {
        Name = original.Name;
        KeySelector = original.KeySelector;
        Columns = original.Columns;
        KeyColumns = original.KeyColumns;
        RowFactory = factory;
    }

    /// <summary>Gets the catalog name.</summary>
    public string Name { get; }

    /// <summary>Gets the key selector used when creating the table.</summary>
    internal Func<TRow, TKey> KeySelector { get; }

    /// <summary>Gets the reflection-free SQL column accessors.</summary>
    internal IReadOnlyDictionary<string, Func<TRow, object?>> Columns { get; }

    /// <summary>Gets the column names representing the typed key in SQL.</summary>
    internal ImmutableHashSet<string> KeyColumns { get; } = ImmutableHashSet.Create<string>(StringComparer.OrdinalIgnoreCase);

    /// <summary>Gets the optional constructor for SQL writes.</summary>
    internal Func<IReadOnlyDictionary<string, object?>, TRow>? RowFactory { get; }

    /// <summary>Creates a definition that supports SQL inserts and updates without reflection.</summary>
    /// <param name="factory">Builds an immutable row from case-insensitive column values. Missing insert columns contain null.</param>
    /// <returns>A new table definition with the same key and columns.</returns>
    public TableDefinition<TKey, TRow> WithRowFactory(Func<IReadOnlyDictionary<string, object?>, TRow> factory)
    {
        ArgumentNullException.ThrowIfNull(factory);
        return new(this, factory);
    }

    /// <summary>Creates a new definition with an additional SQL column.</summary>
    /// <param name="name">Case-insensitive column name.</param>
    /// <param name="read">Maps an immutable row to its SQL value.</param>
    /// <returns>An extended definition.</returns>
    public TableDefinition<TKey, TRow> WithColumn(string name, Func<TRow, object?> read)
    {
        ArgumentException.ThrowIfNullOrWhiteSpace(name);
        ArgumentNullException.ThrowIfNull(read);
        return new(this, name, read, false);
    }

    /// <summary>Maps a SQL column that forms all or part of the primary key selected by the constructor.</summary>
    /// <param name="name">Column name for explicit conflict targets.</param>
    /// <param name="read">Reads the key component.</param>
    /// <returns>An extended definition.</returns>
    public TableDefinition<TKey, TRow> WithKeyColumn(string name, Func<TRow, object?> read)
    {
        ArgumentException.ThrowIfNullOrWhiteSpace(name);
        ArgumentNullException.ThrowIfNull(read);
        return new(this, name, read, true);
    }
}
