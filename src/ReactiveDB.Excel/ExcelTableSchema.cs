// Copyright (c) 2019-2026 Chris Pulman and contributors. All rights reserved.
// Chris Pulman and contributors licenses this file to you under the MIT license.
// See the LICENSE file in the project root for full license information.

using System.Collections.ObjectModel;
using System.Xml;

namespace ReactiveDB;

/// <summary>Validates and snapshots structured-table export options.</summary>
internal static class ExcelTableSchema
{
    /// <summary>Maximum worksheet columns.</summary>
    private const int MaximumColumns = 16_384;

    /// <summary>Maximum table column name length.</summary>
    private const int MaximumColumnName = 255;

    /// <summary>Validates one table and copies its column names before writing.</summary>
    /// <param name="table">Requested table options.</param>
    /// <param name="names">Workbook-wide names using ordinal-ignore-case comparison.</param>
    /// <returns>Validated options with independently owned columns.</returns>
    /// <exception cref="ArgumentNullException">The table, its name or its columns are null.</exception>
    /// <exception cref="ArgumentException">The table or its columns are invalid or duplicated.</exception>
    internal static ExcelTableOptions Snapshot(ExcelTableOptions table, HashSet<string> names)
    {
        ArgumentNullException.ThrowIfNull(table);
        ArgumentNullException.ThrowIfNull(table.Name);
        ArgumentNullException.ThrowIfNull(table.Columns);
        if (!ExcelTableName.IsValid(table.Name) || !names.Add(table.Name))
        {
            throw new ArgumentException("The table name is invalid or duplicated.", nameof(table));
        }

        return new(table.Name, SnapshotColumns(table.Columns));
    }

    /// <summary>Validates and copies ordered column names.</summary>
    /// <param name="columns">Requested column names.</param>
    /// <returns>Read-only independent column names.</returns>
    /// <exception cref="ArgumentException">The column list or a name is invalid.</exception>
    private static ReadOnlyCollection<string> SnapshotColumns(IReadOnlyList<string> columns)
    {
        if (columns.Count is 0 or > MaximumColumns)
        {
            throw new ArgumentException("A table must have a supported number of columns.", nameof(columns));
        }

        var result = new string[columns.Count];
        var unique = new HashSet<string>(StringComparer.OrdinalIgnoreCase);
        for (var index = 0; index < result.Length; index++)
        {
            var name = columns[index];
            ArgumentNullException.ThrowIfNull(name);
            if (string.IsNullOrWhiteSpace(name) || name.Length > MaximumColumnName || !unique.Add(name))
            {
                throw new ArgumentException("Table column names must be nonblank, unique and within the length limit.", nameof(columns));
            }

            ValidateXml(name);
            result[index] = name;
        }

        return Array.AsReadOnly(result);
    }

    /// <summary>Checks a column name for valid XML characters.</summary>
    /// <param name="name">Column name.</param>
    /// <exception cref="ArgumentException">The name contains invalid XML characters.</exception>
    private static void ValidateXml(string name)
    {
        try
        {
            _ = XmlConvert.VerifyXmlChars(name);
        }
        catch (XmlException error)
        {
            throw new ArgumentException("A table column name contains invalid XML characters.", nameof(name), error);
        }
    }
}
