// Copyright (c) 2019-2026 Chris Pulman and contributors. All rights reserved.
// Chris Pulman and contributors licenses this file to you under the MIT license.
// See the LICENSE file in the project root for full license information.

using System.Collections.Generic;
using System.Diagnostics;
using System.IO;

namespace ReactiveDB;

/// <summary>Immutable metadata for a SQLite table.</summary>
[DebuggerDisplay("{Name}: {Columns.Count} columns")]
public sealed class SqliteTableInfo
{
    /// <summary>Initializes a new instance of the <see cref="SqliteTableInfo"/> class.</summary>
    /// <param name="name">Table name.</param>
    /// <param name="columns">Column metadata.</param>
    /// <param name="withoutRowId">Whether row identifier storage is omitted.</param>
    /// <param name="strict">Whether strict typing applies.</param>
    private SqliteTableInfo(string name, SqliteColumnInfo[] columns, bool withoutRowId, bool strict)
    {
        Name = name;
        Columns = Array.AsReadOnly(columns);
        WithoutRowId = withoutRowId;
        Strict = strict;
    }

    /// <summary>Gets the table name.</summary>
    public string Name { get; }

    /// <summary>Gets columns in declaration order.</summary>
    public IReadOnlyList<SqliteColumnInfo> Columns { get; }

    /// <summary>Gets whether the table omits row identifier storage.</summary>
    public bool WithoutRowId { get; }

    /// <summary>Gets whether strict typing is enabled.</summary>
    public bool Strict { get; }

    /// <summary>Parses a table definition.</summary>
    /// <param name="sql">Table definition SQL.</param>
    /// <param name="keys">Optional import constraint collector.</param>
    /// <param name="automatic">Optional automatic-index constraint collector.</param>
    /// <returns>The table metadata.</returns>
    internal static SqliteTableInfo Parse(string sql, SqliteImportKeys? keys = null, SqliteAutoIndex? automatic = null)
    {
        var table = SqliteDdlTable.Parse(sql, keys, automatic);
        ValidateGenerated(table);
        var keyPositions = ParseKeys(table);
        return new(table.Name, CreateColumns(table, keyPositions), table.WithoutRowId, table.Strict);
    }

    /// <summary>Requires at least one ordinary column in a generated-column table.</summary>
    /// <param name="table">Parsed definition.</param>
    /// <exception cref="InvalidDataException">Every column is generated.</exception>
    private static void ValidateGenerated(SqliteDdlTable table)
    {
        foreach (var column in table.Columns)
        {
            if (column.GeneratedSql is null)
            {
                return;
            }
        }

        throw new InvalidDataException("SQLite tables require at least one ordinary column.");
    }

    /// <summary>Validates and resolves primary key positions.</summary>
    /// <param name="table">The table value.</param>
    /// <returns>Primary key positions.</returns>
    /// <exception cref="InvalidDataException">Invalid column or primary key declaration.</exception>
    private static Dictionary<string, int> ParseKeys(SqliteDdlTable table)
    {
        var positions = new Dictionary<string, int>(SqliteNameComparer.Instance);
        var keys = new List<string>();
        for (var i = 0; i < table.Columns.Length; i++)
        {
            var column = table.Columns[i];
            if (!positions.TryAdd(column.Name, i))
            {
                throw new InvalidDataException("Duplicate SQLite column name.");
            }

            if (column.PrimaryKey)
            {
                keys.Add(column.Name);
            }
        }

        if (keys.Count > 1 || (keys.Count != 0 && table.Key.Length != 0))
        {
            throw new InvalidDataException("Invalid SQLite columns or primary key declarations.");
        }

        keys.AddRange(table.Key);
        return ResolveKeys(table, positions, keys);
    }

    /// <summary>Maps validated key columns to their one-based positions.</summary>
    /// <param name="table">Parsed table declaration.</param>
    /// <param name="positions">Column names and declaration ordinals.</param>
    /// <param name="keys">Ordered key names.</param>
    /// <returns>Primary key ordinals.</returns>
    /// <exception cref="InvalidDataException">An unknown, duplicate or required key is invalid.</exception>
    private static Dictionary<string, int> ResolveKeys(SqliteDdlTable table, Dictionary<string, int> positions, List<string> keys)
    {
        var keyPositions = new Dictionary<string, int>(SqliteNameComparer.Instance);
        for (var i = 0; i < keys.Count; i++)
        {
            if (!positions.ContainsKey(keys[i]) || !keyPositions.TryAdd(keys[i], i + 1))
            {
                throw new InvalidDataException("Missing or duplicate SQLite primary key column.");
            }
        }

        foreach (var key in keys)
        {
            if (table.Columns[positions[key]].GeneratedSql is not null)
            {
                throw new InvalidDataException("Generated SQLite columns cannot be primary keys.");
            }
        }

        if (table.WithoutRowId && keys.Count == 0)
        {
            throw new InvalidDataException("WITHOUT ROWID requires a primary key.");
        }

        return keyPositions;
    }

    /// <summary>Creates column metadata in declaration order.</summary>
    /// <param name="table">The table value.</param>
    /// <param name="keyPositions">The keyPositions value.</param>
    /// <returns>Column metadata.</returns>
    private static SqliteColumnInfo[] CreateColumns(SqliteDdlTable table, Dictionary<string, int> keyPositions)
    {
        var columns = new SqliteColumnInfo[table.Columns.Length];
        var nextStorageOrdinal = table.WithoutRowId ? keyPositions.Count : 0;
        for (var i = 0; i < columns.Length; i++)
        {
            var column = table.Columns[i];
            _ = keyPositions.TryGetValue(column.Name, out var keyOrdinal);
            var alias = IsRowIdAlias(table, column, keyPositions.Count, keyOrdinal);
            var storageOrdinal = -1;
            if (column.GeneratedSql is null || column.IsStored)
            {
                if (table.WithoutRowId && keyOrdinal != 0)
                {
                    storageOrdinal = keyOrdinal - 1;
                }
                else
                {
                    storageOrdinal = nextStorageOrdinal;
                    nextStorageOrdinal++;
                }
            }

            var notNull = IsNotNull(table, column, keyOrdinal, alias);
            columns[i] = new(column.Name, column.DeclaredType, SqliteAffinityRules.Resolve(column.DeclaredType, table.Strict), i, storageOrdinal, keyOrdinal, alias, notNull, column.DefaultSql)
            {
                GeneratedSql = column.GeneratedSql,
                IsStored = column.IsStored,
                Collation = column.Collation,
            };
        }

        return columns;
    }

    /// <summary>Resolves implicit and explicit nullability.</summary>
    /// <param name="table">The table value.</param>
    /// <param name="column">The column value.</param>
    /// <param name="keyOrdinal">The keyOrdinal value.</param>
    /// <param name="alias">The alias value.</param>
    /// <returns>Whether null values are prohibited.</returns>
    private static bool IsNotNull(SqliteDdlTable table, SqliteDdlColumn column, int keyOrdinal, bool alias) =>
        column.NotNull || alias || (keyOrdinal != 0 && (table.Strict || table.WithoutRowId));

    /// <summary>Recognizes the SQLite integer primary key alias.</summary>
    /// <param name="table">The table value.</param>
    /// <param name="column">The column value.</param>
    /// <param name="keyCount">The keyCount value.</param>
    /// <param name="keyOrdinal">The keyOrdinal value.</param>
    /// <returns>Whether the column aliases the row identifier.</returns>
    private static bool IsRowIdAlias(SqliteDdlTable table, SqliteDdlColumn column, int keyCount, int keyOrdinal) =>
        !table.WithoutRowId && keyCount == 1 && keyOrdinal != 0
        && column.DeclaredType.Equals("INTEGER", StringComparison.OrdinalIgnoreCase)
        && !(column.PrimaryKey && column.Descending);
}
