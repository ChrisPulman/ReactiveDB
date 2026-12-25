// Copyright (c) 2019-2026 Chris Pulman and contributors. All rights reserved.
// Chris Pulman and contributors licenses this file to you under the MIT license.
// See the LICENSE file in the project root for full license information.

using System.Globalization;

namespace ReactiveDB.UI.Data.Schema;

/// <summary>Creates explorer entries from table definitions and catalog names.</summary>
internal static class CatalogEntries
{
    /// <summary>Subtype of a table that a .NET application created without SQL.</summary>
    internal const string ApplicationTable = "APPLICATION TABLE";

    /// <summary>Subtype of a PostgreSQL view that keeps its rows until the next refresh.</summary>
    internal const string StoredView = "MATERIALIZED VIEW";

    /// <summary>Explains why a view has no columns or types.</summary>
    internal const string BrokenView = "This view cannot be read. It may refer to a table or column that no longer exists.";

    /// <summary>Name of the primary key folder entry when the source did not name the key.</summary>
    private const string PrimaryKey = "Primary key";

    /// <summary>Ordinary table type.</summary>
    private const string TableType = "TABLE";

    /// <summary>Ordinary view type, also contained in the names of special views.</summary>
    private const string ViewType = "VIEW";

    /// <summary>Creates a table or view.</summary>
    /// <param name="name">Exact name.</param>
    /// <param name="schema">Schema, or null.</param>
    /// <param name="database">Attached database, or null.</param>
    /// <param name="type">Catalog type in capitals, such as <c>TABLE</c> or <c>MATERIALIZED VIEW</c>.</param>
    /// <returns>The entry.</returns>
    internal static CatalogItem Relation(string name, string? schema, string? database, string type)
    {
        var subtype = type is TableType or ViewType ? null : type;
        var kind = type.EndsWith(ViewType, StringComparison.Ordinal) ? CatalogKind.View : CatalogKind.Table;
        return new(kind, name, schema, Sentence(subtype), database) { Subtype = subtype, IsReadOnly = type is ApplicationTable };
    }

    /// <summary>Explains why the rows of a relation cannot be edited.</summary>
    /// <param name="item">Table or view.</param>
    /// <returns>The reason, or null.</returns>
    internal static string? ReadOnlyReason(CatalogItem item) => item switch
    {
        { Kind: CatalogKind.View } => "A view shows rows of other tables. Change the rows in those tables.",
        { Subtype: ApplicationTable } => "A .NET application created this table. Change its rows in that application.",
        { IsReadOnly: true } => "This database was opened for reading only.",
        _ => null,
    };

    /// <summary>Creates a folder.</summary>
    /// <param name="parent">Table or schema that contains it, or null for the source.</param>
    /// <param name="name">Folder name.</param>
    /// <param name="contents">Kind of its entries.</param>
    /// <param name="count">Number of entries.</param>
    /// <returns>The folder.</returns>
    internal static CatalogItem Folder(CatalogItem? parent, string name, CatalogKind contents, long count) =>
        new(CatalogKind.Folder, name, parent is { Kind: CatalogKind.Schema } ? parent.Name : parent?.Schema, count.ToString("N0", CultureInfo.CurrentCulture), Database(parent))
        {
            Contents = contents,
            Owner = parent is { IsRelation: true } ? parent.Name : null,
        };

    /// <summary>Lists the columns of a table, then the folders that contain something.</summary>
    /// <param name="table">Definition.</param>
    /// <returns>Explorer entries.</returns>
    internal static IEnumerable<CatalogItem> Below(TableModel table)
    {
        foreach (var column in table.Columns)
        {
            yield return Column(table, column);
        }

        (string Name, CatalogKind Kind, int Count)[] folders =
        [
            ("Keys and checks", CatalogKind.Key, table.Keys.Count + table.Checks.Count),
            ("Foreign keys", CatalogKind.ForeignKey, table.ForeignKeys.Count),
            ("Indexes", CatalogKind.Index, table.Indexes.Count),
            ("Triggers", CatalogKind.Trigger, table.Triggers.Count),
        ];
        foreach (var (name, kind, count) in folders)
        {
            if (count != 0)
            {
                yield return Folder(table.Item, name, kind, count);
            }
        }
    }

    /// <summary>Lists the entries of a folder below a table.</summary>
    /// <param name="table">Definition.</param>
    /// <param name="contents">Kind of entries.</param>
    /// <returns>Explorer entries.</returns>
    internal static List<CatalogItem> Inside(TableModel table, CatalogKind contents)
    {
        var items = new List<CatalogItem>();
        switch (contents)
        {
            case CatalogKind.Key:
            {
                AddAll(items, table, table.Keys, Key);
                AddAll(items, table, table.Checks, Check);
                break;
            }

            case CatalogKind.ForeignKey:
            {
                AddAll(items, table, table.ForeignKeys, ForeignKey);
                break;
            }

            case CatalogKind.Index:
            {
                AddAll(items, table, table.Indexes, Index);
                break;
            }

            case CatalogKind.Trigger:
            {
                AddAll(items, table, table.Triggers, static (owner, trigger) => Entry(owner, CatalogKind.Trigger, trigger.Name, Sentence(trigger.Detail)));
                break;
            }

            default:
            {
                // Other kinds have no folder below a table.
                break;
            }
        }

        return items;
    }

    /// <summary>Creates a column entry with its badges.</summary>
    /// <param name="table">Definition.</param>
    /// <param name="column">Column.</param>
    /// <returns>The entry.</returns>
    internal static CatalogItem Column(TableModel table, ColumnModel column)
    {
        var traits = column.Required ? ColumnTraits.Required : ColumnTraits.None;
        foreach (var key in table.Keys)
        {
            if (NameList.Contains(key.Columns, column.Name))
            {
                traits |= key.IsPrimary ? ColumnTraits.PrimaryKey : ColumnTraits.Unique;
            }
        }

        foreach (var key in table.ForeignKeys)
        {
            if (NameList.Contains(key.Columns, column.Name))
            {
                traits |= ColumnTraits.ForeignKey;
            }
        }

        return Entry(table, CatalogKind.Column, column.Name, column.Type.Length == 0 ? null : column.Type) with { Traits = traits };
    }

    /// <summary>Creates a key entry.</summary>
    /// <param name="table">Definition.</param>
    /// <param name="key">Primary key or unique constraint.</param>
    /// <returns>The entry.</returns>
    internal static CatalogItem Key(TableModel table, KeyModel key)
    {
        var columns = string.Join(", ", key.Columns);
        if (key.Name is { } name)
        {
            return Entry(table, CatalogKind.Key, name, $"{(key.IsPrimary ? PrimaryKey : "Unique")}: {columns}");
        }

        return Entry(table, CatalogKind.Key, key.IsPrimary ? PrimaryKey : $"Unique {columns}", key.IsPrimary ? columns : null) with { IsUnnamed = true };
    }

    /// <summary>Creates a check entry.</summary>
    /// <param name="table">Definition.</param>
    /// <param name="check">Row condition.</param>
    /// <returns>The entry.</returns>
    internal static CatalogItem Check(TableModel table, CheckModel check) => check.Name is { } name
        ? Entry(table, CatalogKind.Check, name, check.Expression)
        : Entry(table, CatalogKind.Check, check.Expression, "Check") with { IsUnnamed = true };

    /// <summary>Creates a foreign key entry.</summary>
    /// <param name="table">Definition.</param>
    /// <param name="key">Reference.</param>
    /// <returns>The entry.</returns>
    internal static CatalogItem ForeignKey(TableModel table, ForeignKeyModel key)
    {
        var target = key.Target.Schema is { } schema && schema != table.Item.Schema ? $"{schema}.{key.Target.Name}" : key.Target.Name;
        var path = $"{string.Join(", ", key.Columns)} → {target} ({string.Join(", ", key.TargetColumns)})";
        return key.Name is { } name
            ? Entry(table, CatalogKind.ForeignKey, name, path)
            : Entry(table, CatalogKind.ForeignKey, path, null) with { IsUnnamed = true };
    }

    /// <summary>Creates an index entry.</summary>
    /// <param name="table">Definition.</param>
    /// <param name="index">Index.</param>
    /// <returns>The entry.</returns>
    internal static CatalogItem Index(TableModel table, IndexModel index)
    {
        var columns = string.Join(", ", index.Parts);
        var filter = index.Filter is null ? null : $" where {index.Filter}";
        return Entry(table, CatalogKind.Index, index.Name, $"{(index.IsUnique ? "Unique: " : null)}{columns}{filter}");
    }

    /// <summary>Writes a catalog word in sentence case.</summary>
    /// <param name="text">Text in capitals, or null.</param>
    /// <returns>Text such as <c>Materialized view</c>, or null.</returns>
    internal static string? Sentence(string? text) => text is null or [] ? null : $"{char.ToUpperInvariant(text[0])}{text[1..].ToLowerInvariant()}";

    /// <summary>Finds the database that contains an entry.</summary>
    /// <param name="parent">Entry, or null.</param>
    /// <returns>The attached database, or null.</returns>
    private static string? Database(CatalogItem? parent) => parent is { Kind: CatalogKind.Database } ? parent.Database ?? parent.Name : parent?.Database;

    /// <summary>Creates an entry for every fact in a list.</summary>
    /// <typeparam name="T">Kind of fact.</typeparam>
    /// <param name="items">Destination.</param>
    /// <param name="table">Definition.</param>
    /// <param name="facts">Facts in order.</param>
    /// <param name="create">Creates one entry.</param>
    private static void AddAll<T>(List<CatalogItem> items, TableModel table, IReadOnlyList<T> facts, Func<TableModel, T, CatalogItem> create)
    {
        foreach (var fact in facts)
        {
            items.Add(create(table, fact));
        }
    }

    /// <summary>Creates an entry below a table.</summary>
    /// <param name="table">Definition.</param>
    /// <param name="kind">Entry kind.</param>
    /// <param name="name">Entry name.</param>
    /// <param name="detail">Description, or null.</param>
    /// <returns>The entry.</returns>
    private static CatalogItem Entry(TableModel table, CatalogKind kind, string name, string? detail) =>
        new(kind, name, table.Item.Schema, detail, table.Item.Database) { Owner = table.Item.Name, IsReadOnly = table.Item.IsReadOnly };
}
