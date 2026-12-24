// Copyright (c) 2019-2026 Chris Pulman and contributors. All rights reserved.
// Chris Pulman and contributors licenses this file to you under the MIT license.
// See the LICENSE file in the project root for full license information.

using System.Diagnostics;

namespace ReactiveDB;

/// <summary>Projects a physical record through its table schema.</summary>
/// <param name="RowId">Physical row identifier when present.</param>
/// <param name="Values">Stored fields in physical order.</param>
[DebuggerDisplay("RowId = {RowId}, Values = {Values.Count}")]
internal readonly record struct SqliteLogicalRow(long RowId, IReadOnlyList<object?> Values)
{
    /// <summary>Validates the catalog definition against its owning table.</summary>
    /// <param name="entry">Catalog table.</param>
    /// <param name="keys">Optional import constraint collector.</param>
    /// <param name="automatic">Optional automatic constraint collector.</param>
    /// <returns>Parsed declaration.</returns>
    /// <exception cref="InvalidDataException">Missing or inconsistent declaration.</exception>
    internal static SqliteTableInfo Describe(SqliteSchemaEntry entry, SqliteImportKeys? keys = null, SqliteAutoIndex? automatic = null)
    {
        var info = SqliteTableInfo.Parse(entry.Sql ?? throw new InvalidDataException("Missing SQLite table definition."), keys, automatic);
        return SqliteNameComparer.Instance.Equals(info.Name, entry.Name)
            ? info
            : throw new InvalidDataException("SQLite declaration differs from its catalog name.");
    }

    /// <summary>Reads one field with row alias, affinity and trailing default semantics.</summary>
    /// <param name="column">Declared column.</param>
    /// <returns>The logical value.</returns>
    /// <exception cref="InvalidDataException">A primary key or stored generated field is missing.</exception>
    internal object? Read(SqliteColumnInfo column)
    {
        if (column.IsRowIdAlias)
        {
            return RowId;
        }

        if (column.StorageOrdinal >= Values.Count)
        {
            return column.PrimaryKeyOrdinal == 0 && !column.IsStored
                ? SqliteDdlDefault.Read(column.DefaultSql, column.Affinity)
                : throw new InvalidDataException("Missing required SQLite record field.");
        }

        var value = Values[column.StorageOrdinal];
        return column.Affinity == SqliteAffinity.Real && value is long integer ? (double)integer : value;
    }
}
