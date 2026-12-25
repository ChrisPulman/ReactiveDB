// Copyright (c) 2019-2026 Chris Pulman and contributors. All rights reserved.
// Chris Pulman and contributors licenses this file to you under the MIT license.
// See the LICENSE file in the project root for full license information.

using ReactiveDB.UI.Data;
using ReactiveDB.UI.Data.Schema;

namespace ReactiveDB.UI.State.Design;

/// <summary>Finds, renames and removes the parts of a table that the explorer lists.</summary>
internal static class PartEdits
{
    /// <summary>Finds the line of a part in the designer.</summary>
    /// <param name="table">Table.</param>
    /// <param name="item">Column, key, reference, check, index or trigger.</param>
    /// <returns>The line, or null when the table has no such part.</returns>
    internal static DesignLine? Find(TableModel table, CatalogItem item)
    {
        var (part, index) = item.Kind switch
        {
            CatalogKind.Column => (DesignPart.Columns, Position(table.Columns, column => CatalogEntries.Column(table, column))),
            CatalogKind.Key => (DesignPart.Keys, Position(table.Keys, key => CatalogEntries.Key(table, key))),
            CatalogKind.ForeignKey => (DesignPart.References, Position(table.ForeignKeys, key => CatalogEntries.ForeignKey(table, key))),
            CatalogKind.Check => (DesignPart.Checks, Position(table.Checks, check => CatalogEntries.Check(table, check))),
            CatalogKind.Index => (DesignPart.Indexes, Position(table.Indexes, entry => CatalogEntries.Index(table, entry))),
            CatalogKind.Trigger => (DesignPart.Triggers, DesignEdits.IndexOf(table.Triggers, trigger => trigger.Name == item.Name)),
            _ => (DesignPart.Table, -1),
        };
        return index < 0 ? null : new(part, index);

        int Position<T>(IReadOnlyList<T> parts, Func<T, CatalogItem> describe) => DesignEdits.IndexOf(parts, entry => describe(entry).Name == item.Name);
    }

    /// <summary>Finds the line of a part that is going to change.</summary>
    /// <param name="table">Table.</param>
    /// <param name="item">Column, key, reference, check, index or trigger.</param>
    /// <returns>The line.</returns>
    /// <exception cref="ArgumentException">The part no longer exists, or follows from a query.</exception>
    internal static DesignLine Locate(TableModel table, CatalogItem item) => table.Item.Kind is CatalogKind.View && item.Kind is CatalogKind.Column
        ? throw new ArgumentException("A view gets its columns from its query. Change the query of the view.")
        : Find(table, item) ?? throw new ArgumentException($"{item.Name} no longer exists. Refresh the explorer.");

    /// <summary>Removes a part.</summary>
    /// <param name="table">Table.</param>
    /// <param name="line">Line of the part.</param>
    /// <param name="dialect">Rules of the source.</param>
    /// <returns>The changed table.</returns>
    internal static TableModel Remove(TableModel table, DesignLine line, ISqlDialect dialect) => line.Part switch
    {
        DesignPart.Columns => DesignEdits.RemoveColumn(table, line.Index),
        DesignPart.Keys => DesignEdits.RemoveKey(table, line.Index, dialect),
        DesignPart.References => table with { ForeignKeys = DesignEdits.With(table.ForeignKeys, line.Index, null) },
        DesignPart.Checks => table with { Checks = DesignEdits.With(table.Checks, line.Index, null) },
        DesignPart.Indexes => table with { Indexes = DesignEdits.With(table.Indexes, line.Index, null) },
        DesignPart.Triggers => table with { Triggers = DesignEdits.With(table.Triggers, line.Index, null) },
        _ => table,
    };

    /// <summary>Changes the name of a part.</summary>
    /// <param name="dialect">Rules of the source.</param>
    /// <param name="table">Table.</param>
    /// <param name="line">Line of the part.</param>
    /// <param name="name">New name.</param>
    /// <returns>The changed table.</returns>
    internal static TableModel Rename(ISqlDialect dialect, TableModel table, DesignLine line, string name)
    {
        var index = line.Index;
        return line.Part switch
        {
            DesignPart.Columns => DesignEdits.Rename(table, index, name, dialect),
            DesignPart.Keys => table with { Keys = DesignEdits.With(table.Keys, index, table.Keys[index] with { Name = name }) },
            DesignPart.References => table with { ForeignKeys = DesignEdits.With(table.ForeignKeys, index, table.ForeignKeys[index] with { Name = name }) },
            DesignPart.Checks => table with { Checks = DesignEdits.With(table.Checks, index, table.Checks[index] with { Name = name }) },
            DesignPart.Indexes => table with { Indexes = DesignEdits.With(table.Indexes, index, table.Indexes[index] with { Name = name }) },
            DesignPart.Triggers => table with { Triggers = DesignEdits.With(table.Triggers, index, Rename(dialect, table.Triggers[index], name)) },
            _ => table,
        };
    }

    /// <summary>Changes the name of a trigger, which is part of its statement.</summary>
    /// <param name="dialect">Rules of the source.</param>
    /// <param name="trigger">Trigger.</param>
    /// <param name="name">New name.</param>
    /// <returns>The changed trigger, or the same one.</returns>
    private static TriggerModel Rename(ISqlDialect dialect, TriggerModel trigger, string name) =>
        name == trigger.Name ? trigger : trigger with { Name = name, Definition = StatementName.Replace(trigger.Definition ?? string.Empty, dialect.Column(name)) };
}
