// Copyright (c) 2019-2026 Chris Pulman and contributors. All rights reserved.
// Chris Pulman and contributors licenses this file to you under the MIT license.
// See the LICENSE file in the project root for full license information.

using ReactiveDB.UI.Data.Schema;

namespace ReactiveDB.UI.Tests.Data.Schema;

/// <summary>Describes tables so that equal definitions give equal text.</summary>
internal static class DialectDescription
{
    /// <summary>Text that catalogs add to expressions.</summary>
    private static readonly string[] Additions = ["::numeric", "::character varying", "::text", "_utf8mb4", "(", ")", "[", "]", "`", "\"", " "];

    /// <summary>Describes a table.</summary>
    /// <param name="source">Source.</param>
    /// <param name="table">Definition.</param>
    /// <returns>One line for each part. The order of columns matters, that of the other parts does not.</returns>
    internal static string Describe(DialectSource source, TableModel table)
    {
        var primary = new HashSet<string>();
        var parts = new List<string>();
        foreach (var key in table.Keys)
        {
            parts.Add($"{(key.IsPrimary ? "primary" : "unique")} {KeyName(source, key)} ({string.Join(',', key.Columns)})");
            primary.UnionWith(key.IsPrimary ? key.Columns : []);
        }

        foreach (var key in table.ForeignKeys)
        {
            parts.Add(Reference(source, key));
        }

        foreach (var check in table.Checks)
        {
            parts.Add($"check {(source.HasCheckNames ? check.Name : string.Empty)} {Plain(check.Expression)}");
        }

        foreach (var index in table.Indexes)
        {
            parts.Add($"index {index.Name} {index.IsUnique} ({Plain(string.Join(',', index.Parts))}) {Plain(index.Filter)}");
        }

        parts.Sort(StringComparer.Ordinal);
        parts.InsertRange(0, SqlList.Map(table.Columns, column => Column(column, primary.Contains(column.Name))));
        return $"{source.Dialect.Relation(table.Item)}\n{string.Join('\n', parts)}";
    }

    /// <summary>Describes the references of a table.</summary>
    /// <param name="source">Source.</param>
    /// <param name="table">Definition.</param>
    /// <returns>One line for each reference.</returns>
    [System.Runtime.CompilerServices.MethodImpl(System.Runtime.CompilerServices.MethodImplOptions.AggressiveInlining)]
    internal static string References(DialectSource source, TableModel table) => string.Join('\n', SqlList.Map(table.ForeignKeys, key => Reference(source, key)));

    /// <summary>Applies a change of a referenced table to the references of another table.</summary>
    /// <param name="table">Table that refers to it.</param>
    /// <param name="change">Change.</param>
    /// <param name="after">Requested definition of the changed table.</param>
    /// <returns>The definition to expect.</returns>
    internal static TableModel Follow(TableModel table, DialectCase change, TableModel after) => table with
    {
        ForeignKeys = SqlList.Map(table.ForeignKeys, key => key.Target.Name == change.Table
            ? key with { Target = after.Item, TargetColumns = SqlList.Map(key.TargetColumns, name => Current(after, name)) }
            : key),
    };

    /// <summary>Selects the name of a key when the source keeps it.</summary>
    /// <param name="source">Source.</param>
    /// <param name="key">Key.</param>
    /// <returns>The name, or an empty string.</returns>
    private static string? KeyName(DialectSource source, KeyModel key) => source.HasKeyNames && (source.HasPrimaryNames || !key.IsPrimary) ? key.Name : string.Empty;

    /// <summary>Finds the new name of a column.</summary>
    /// <param name="table">Requested definition.</param>
    /// <param name="name">Stored name.</param>
    /// <returns>The new name.</returns>
    private static string Current(TableModel table, string name)
    {
        foreach (var column in table.Columns)
        {
            if (column.Original == name)
            {
                return column.Name;
            }
        }

        return name;
    }

    /// <summary>Describes a column.</summary>
    /// <param name="column">Definition.</param>
    /// <param name="isKey">Whether it belongs to the primary key, which requires a value.</param>
    /// <returns>The description.</returns>
    private static string Column(ColumnModel column, bool isKey)
    {
        var required = column.Required || isKey ? "required" : "optional";
        return $"{column.Name} {column.Type.ToLowerInvariant()} {required} default {Plain(column.Default)} computed {Plain(column.Computed)} identity {column.IsIdentity}";
    }

    /// <summary>Describes a reference.</summary>
    /// <param name="source">Source.</param>
    /// <param name="key">Reference.</param>
    /// <returns>The description.</returns>
    private static string Reference(DialectSource source, ForeignKeyModel key)
    {
        var action = key.OnDelete is "NO ACTION" or "RESTRICT" ? string.Empty : key.OnDelete;
        var name = source.HasCheckNames ? key.Name : string.Empty;
        return $"reference {name} ({string.Join(',', key.Columns)}) {source.Dialect.Relation(key.Target)} ({string.Join(',', key.TargetColumns)}) {action}";
    }

    /// <summary>Removes the parentheses, quotes and casts that a catalog adds to an expression.</summary>
    /// <param name="expression">Expression, or null.</param>
    /// <returns>Comparable text.</returns>
    private static string Plain(string? expression)
    {
        var text = expression ?? string.Empty;
        foreach (var addition in Additions)
        {
            text = text.Replace(addition, string.Empty, StringComparison.Ordinal);
        }

        return text.ToLowerInvariant();
    }
}
