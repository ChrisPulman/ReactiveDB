// Copyright (c) 2019-2026 Chris Pulman and contributors. All rights reserved.
// Chris Pulman and contributors licenses this file to you under the MIT license.
// See the LICENSE file in the project root for full license information.

using ReactiveDB.UI.Data;
using ReactiveDB.UI.Data.Schema;

namespace ReactiveDB.UI.State.Design;

/// <summary>Starts the definitions of new tables.</summary>
internal static class NewTable
{
    /// <summary>Name of the suggested key column.</summary>
    internal const string KeyColumn = "id";

    /// <summary>Starts a table with one key column that numbers itself.</summary>
    /// <param name="dialect">Rules of the source.</param>
    /// <param name="item">Name and schema of the table.</param>
    /// <returns>The definition.</returns>
    internal static TableModel Create(ISqlDialect dialect, CatalogItem item)
    {
        // An attached ReactiveDB database cannot have sequences.
        var isNumbered = (dialect.Features & DialectFeatures.Identity) != 0 || ((dialect.Features & DialectFeatures.Sequences) != 0 && item.Database is null);
        var table = new TableModel(item, [new(KeyColumn, TypeSuggestion.For(KeyColumn, dialect.Types), true, IsIdentity: isNumbered)], [new(null, true, [KeyColumn])], [], [], []);
        return DesignEdits.AddColumn(table, 1, dialect.Types);
    }

    /// <summary>Starts a table with the columns, keys, checks and indexes of another one. References to itself point to the new table.</summary>
    /// <param name="dialect">Rules of the source.</param>
    /// <param name="table">Existing table.</param>
    /// <param name="item">Name and schema of the new table.</param>
    /// <returns>The definition.</returns>
    internal static TableModel Like(ISqlDialect dialect, TableModel table, CatalogItem item)
    {
        var canNumber = (dialect.Features & (DialectFeatures.Identity | DialectFeatures.Sequences)) != 0;
        var copy = new TableModel(
            table.Item,
            SqlList.Map(table.Columns, column => column with
            {
                Original = column.Name,
                IsIdentity = canNumber && DesignEdits.IsNumbered(column),
                Default = DesignEdits.IsNumbered(column) ? null : column.Default,
            }),
            SqlList.Map(table.Keys, static key => key with { Name = null }),
            SqlList.Map(table.ForeignKeys, static key => key with { Name = null }),
            SqlList.Map(table.Checks, static check => check with { Name = null }),
            SqlList.Map(table.Indexes, static entry => entry with { Name = string.Empty, Parts = IndexOrder.Read(entry), Definition = null })) { Comment = table.Comment };
        return Place(copy, item);
    }

    /// <summary>Changes the name or schema of a table that does not exist yet. References to itself and suggested index names follow.</summary>
    /// <param name="table">Requested table.</param>
    /// <param name="item">New name and schema.</param>
    /// <returns>The changed table, or the same one.</returns>
    internal static TableModel Place(TableModel table, CatalogItem item)
    {
        if (item == table.Item)
        {
            return table;
        }

        var used = new List<string>();
        var bare = table with { Indexes = [] };
        return table with
        {
            Item = item,
            ForeignKeys = SqlList.Map(table.ForeignKeys, key => DesignEdits.IsSame(key.Target, table) ? key with { Target = item } : key),
            Indexes = SqlList.Map(table.Indexes, entry =>
            {
                var isSuggested = entry.Name.Length == 0 || entry.Name == DesignNames.Index(bare, entry.Parts);
                var name = isSuggested ? DesignNames.Unique(DesignNames.Index(bare with { Item = item }, entry.Parts), used) : entry.Name;
                used.Add(name);
                return entry with { Name = name };
            }),
        };
    }
}
