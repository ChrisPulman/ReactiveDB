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

    /// <summary>Finds a part again after the table was read again, because the source can list its parts in another order.</summary>
    /// <param name="before">Table when the line was chosen.</param>
    /// <param name="line">Line of the part. A line after the last part stands for a new one.</param>
    /// <param name="table">Table now.</param>
    /// <returns>The line of the same part, or null when the table has it no more.</returns>
    internal static DesignLine? Follow(TableModel before, DesignLine line, TableModel table)
    {
        if (line.IsHeading || ReferenceEquals(before, table))
        {
            return line;
        }

        var index = line.Part switch
        {
            DesignPart.Columns => Same(before.Columns, table.Columns, static column => column.Name),
            DesignPart.Keys => Same(before.Keys, table.Keys, key => CatalogEntries.Key(table, key).Name, DesignMerge.Identify),
            DesignPart.References => Same(before.ForeignKeys, table.ForeignKeys, key => CatalogEntries.ForeignKey(table, key).Name, DesignMerge.Identify),
            DesignPart.Checks => Same(before.Checks, table.Checks, check => CatalogEntries.Check(table, check).Name, DesignMerge.Identify),
            DesignPart.Indexes => Same(before.Indexes, table.Indexes, static entry => entry.Name),
            DesignPart.Triggers => Same(before.Triggers, table.Triggers, static trigger => trigger.Name),
            DesignPart.ReferencedBy => Same(before.ReferencedBy, table.ReferencedBy, static other => PartText.Name(other.Item, null)),
            _ => line.Index,
        };
        return index < 0 ? null : line with { Index = index };

        int Same<T>(IReadOnlyList<T> old, IReadOnlyList<T> parts, params ReadOnlySpan<Func<T, string>> names) => Find(old, line.Index, parts, names);
    }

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

    /// <summary>Finds a part in a newer list. Of several parts with the same text, the one with as many of them before it is the same one.</summary>
    /// <typeparam name="T">Kind of part.</typeparam>
    /// <param name="before">Parts in their old order.</param>
    /// <param name="index">Old position. A position after the last part stands for a new one.</param>
    /// <param name="parts">Parts in their present order.</param>
    /// <param name="names">Creates the texts that identify a part, best one first.</param>
    /// <returns>The present position, or -1.</returns>
    private static int Find<T>(IReadOnlyList<T> before, int index, IReadOnlyList<T> parts, ReadOnlySpan<Func<T, string>> names)
    {
        if (index >= before.Count)
        {
            return parts.Count;
        }

        foreach (var name in names)
        {
            var text = name(before[index]);
            var earlier = 0;
            for (var position = 0; position < index; position++)
            {
                earlier += name(before[position]) == text ? 1 : 0;
            }

            var found = -1;
            for (var position = 0; position < parts.Count && earlier >= 0; position++)
            {
                if (name(parts[position]) != text)
                {
                    continue;
                }

                found = position;
                earlier--;
            }

            if (found >= 0)
            {
                return found;
            }
        }

        return -1;
    }

    /// <summary>Changes the name of a trigger, which is part of its statement.</summary>
    /// <param name="dialect">Rules of the source.</param>
    /// <param name="trigger">Trigger.</param>
    /// <param name="name">New name.</param>
    /// <returns>The changed trigger, or the same one.</returns>
    private static TriggerModel Rename(ISqlDialect dialect, TriggerModel trigger, string name) =>
        name == trigger.Name ? trigger : trigger with { Name = name, Definition = StatementName.Replace(trigger.Definition ?? string.Empty, dialect.Column(name)) };
}
