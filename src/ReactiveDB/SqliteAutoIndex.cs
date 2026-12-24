// Copyright (c) 2019-2026 Chris Pulman and contributors. All rights reserved.
// Chris Pulman and contributors licenses this file to you under the MIT license.
// See the LICENSE file in the project root for full license information.

using System.Globalization;
using System.Runtime.CompilerServices;

namespace ReactiveDB;

/// <summary>Collects unique and primary keys in declaration order for an implicit SQLite index.</summary>
internal sealed partial class SqliteAutoIndex
{
    /// <summary>Reserved catalog prefix.</summary>
    private const string Prefix = "sqlite_autoindex_";

    /// <summary>Failure to establish a safe physical order.</summary>
    private const string Unsupported = "Cannot resolve the SQLite constraint index layout.";

    /// <summary>Declared constraints before alias elimination and deduplication.</summary>
    private readonly List<(bool Primary, Term[] Terms)> _keys = [];

    /// <summary>Whether the primary key uses the inline descending exception to rowid aliasing.</summary>
    private bool _inlineDescending;

    /// <summary>Obtains physical ordering for a catalog entry without its own SQL text.</summary>
    /// <param name="entry">Index catalog record.</param>
    /// <param name="tableSql">Owning table declaration.</param>
    /// <returns>Leading index fields excluding the physical locator.</returns>
    /// <exception cref="NotSupportedException">The catalog entry does not describe a seekable automatic index.</exception>
    /// <exception cref="InvalidDataException">The owning table declaration is missing or malformed.</exception>
    internal static (string Collation, bool Descending)[] Resolve(SqliteSchemaEntry entry, string? tableSql)
    {
        ArgumentNullException.ThrowIfNull(entry);
        return ResolveOrder(entry.TableName, tableSql, Slot(entry)).Terms;
    }

    /// <summary>Obtains the physical primary key of a WITHOUT ROWID table.</summary>
    /// <param name="table">Owning catalog record.</param>
    /// <returns>Table schema and primary fields in storage order.</returns>
    internal static (SqliteTableInfo Info, (string Collation, bool Descending)[] Terms) StorageOrder(SqliteSchemaEntry table)
    {
        ArgumentNullException.ThrowIfNull(table);
        return ResolveOrder(table.Name, table.Sql, null);
    }

    /// <summary>Binds secondary fields and the row locator from a single table declaration.</summary>
    /// <param name="entry">Index catalog entry.</param>
    /// <param name="table">Owning table.</param>
    /// <param name="functions">Application functions.</param>
    /// <returns>Physical index and locator metadata.</returns>
    internal static SqliteSecondaryLookup Lookup(SqliteSchemaEntry entry, SqliteSchemaEntry table, SqliteFunctionScope functions = default)
    {
        ArgumentNullException.ThrowIfNull(entry);
        var collector = new SqliteAutoIndex();
        var info = SqliteLogicalRow.Describe(table, automatic: collector);
        var fields = new List<SqliteIndexField>();
        if (entry.Sql is not null && !info.WithoutRowId)
        {
            var order = SqliteSeekLayout.Parse(entry, info, fields, functions);
            return new(info, fields, order, []);
        }

        var directory = collector.Bind(info);
        var terms = entry.Sql is null
            ? directory.Order(Slot(entry), fields)
            : SqliteSeekLayout.Parse(entry, info, fields, functions);
        return new(info, fields, terms, info.WithoutRowId ? directory.Order(null) : []);
    }

    /// <summary>Records a column constraint.</summary>
    /// <param name="name">Column name.</param>
    /// <param name="primary">Whether this is a primary key.</param>
    /// <param name="descending">Explicit descending primary key.</param>
    internal void Inline(string name, bool primary, bool descending)
    {
        _inlineDescending |= descending;
        Add(primary, [new(name, null, descending)]);
    }

    /// <summary>Resolves a constraint after binding all declarations in creation order.</summary>
    /// <param name="name">Expected table name.</param>
    /// <param name="tableSql">Owning table definition.</param>
    /// <param name="slot">One-based catalog slot, or null for the table tree.</param>
    /// <returns>Physical key ordering.</returns>
    /// <exception cref="InvalidDataException">The table definition is missing or malformed.</exception>
    /// <exception cref="NotSupportedException">The table name does not match its catalog record.</exception>
    private static (SqliteTableInfo Info, (string Collation, bool Descending)[] Terms) ResolveOrder(string name, string? tableSql, int? slot)
    {
        var collector = new SqliteAutoIndex();
        var info = SqliteTableInfo.Parse(tableSql ?? throw new InvalidDataException("Missing SQLite table definition."), automatic: collector);
        if (!SqliteNameComparer.Instance.Equals(info.Name, name))
        {
            throw new NotSupportedException(Unsupported);
        }

        return (info, collector.Bind(info).Order(slot));
    }

    /// <summary>Checks the exact generated name including its canonical positive decimal suffix.</summary>
    /// <param name="entry">Catalog entry.</param>
    /// <returns>One-based slot.</returns>
    /// <exception cref="NotSupportedException">The entry is not an automatic index of this table.</exception>
    private static int Slot(SqliteSchemaEntry entry)
    {
        var prefix = $"{Prefix}{entry.TableName}_";
        if (entry.Sql is not null || !entry.Type.Equals("index", StringComparison.OrdinalIgnoreCase)
            || !entry.Name.StartsWith(prefix, StringComparison.Ordinal))
        {
            throw new NotSupportedException(Unsupported);
        }

        var suffix = entry.Name.AsSpan(prefix.Length);
        if (suffix.IsEmpty || suffix[0] == '0' || suffix.ContainsAnyExceptInRange('0', '9')
            || !int.TryParse(suffix, NumberStyles.None, CultureInfo.InvariantCulture, out var slot))
        {
            throw new NotSupportedException(Unsupported);
        }

        return slot;
    }

    /// <summary>Records an index-producing constraint.</summary>
    /// <param name="primary">Primary key flag.</param>
    /// <param name="terms">Declared fields.</param>
    [MethodImpl(MethodImplOptions.AggressiveInlining)]
    private void Add(bool primary, Term[] terms) => _keys.Add((primary, terms));

    /// <summary>One declared field before resolving the inherited collation.</summary>
    /// <param name="Name">Column name.</param>
    /// <param name="Collation">Explicit collation, if any.</param>
    /// <param name="Descending">Descending order.</param>
    private readonly record struct Term(string Name, string? Collation, bool Descending);
}
