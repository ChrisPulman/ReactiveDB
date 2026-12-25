// Copyright (c) 2019-2026 Chris Pulman and contributors. All rights reserved.
// Chris Pulman and contributors licenses this file to you under the MIT license.
// See the LICENSE file in the project root for full license information.

namespace ReactiveDB.UI.Data.Schema;

/// <summary>Creates and changes the views and triggers of SQLite, and removes entries of any kind.</summary>
internal static class SqliteObjects
{
    /// <summary>Creates a view.</summary>
    /// <param name="view">Definition.</param>
    /// <returns>Ordered steps.</returns>
    internal static IReadOnlyList<DesignStep> CreateView(TableModel view) =>
        [new($"CREATE VIEW {SqliteTables.Names.Relation(view.Item)}{ViewText.Parse(view.Definition).Body}", $"Create view {view.Item.Name}")];

    /// <summary>Changes a view. SQLite can only remove it and create it again.</summary>
    /// <param name="before">Stored definition.</param>
    /// <param name="after">Requested definition.</param>
    /// <returns>Ordered steps.</returns>
    internal static IReadOnlyList<DesignStep> AlterView(TableModel before, TableModel after)
    {
        var isSame = SqliteTables.Names.Relation(before.Item) == SqliteTables.Names.Relation(after.Item) && before.Definition == after.Definition;
        return isSame ? [] : [Drop(before.Item), .. CreateView(after)];
    }

    /// <summary>Creates a trigger.</summary>
    /// <param name="entry">Definition.</param>
    /// <returns>Ordered steps.</returns>
    internal static IReadOnlyList<DesignStep> Create(SchemaObject entry)
    {
        RequireTrigger(entry.Item);
        return [new(SqlObjects.Statement(entry), $"Create trigger {entry.Item.Name}")];
    }

    /// <summary>Changes a trigger.</summary>
    /// <param name="before">Stored definition.</param>
    /// <param name="after">Requested definition.</param>
    /// <returns>Ordered steps.</returns>
    internal static IReadOnlyList<DesignStep> Alter(SchemaObject before, SchemaObject after)
    {
        RequireTrigger(after.Item);
        return SqlObjects.Replace(before, after, Drop, static statement => statement);
    }

    /// <summary>Removes an entry.</summary>
    /// <param name="item">Entry.</param>
    /// <returns>The step.</returns>
    /// <exception cref="ArgumentException">SQLite cannot remove the entry.</exception>
    internal static DesignStep Drop(CatalogItem item)
    {
        var name = SqliteTables.Names.Relation(item);
        return item.Kind switch
        {
            CatalogKind.Table => new($"DROP TABLE {name}", DesignText.Drop(item), LosesData: true),
            CatalogKind.View => new($"DROP VIEW {name}", DesignText.Drop(item)),
            CatalogKind.Index => new($"DROP INDEX {name}", DesignText.Drop(item)),
            CatalogKind.Trigger => new($"DROP TRIGGER {name}", DesignText.Drop(item)),
            CatalogKind.Column => new($"ALTER TABLE {SqliteTables.Names.Owner(item)} DROP COLUMN {SqliteTables.Names.Name(item.Name)}", DesignText.Drop(item), true, true),
            CatalogKind.Check => new($"ALTER TABLE {SqliteTables.Names.Owner(item)} DROP CONSTRAINT {SqliteTables.Names.Name(item.Name)}", DesignText.Drop(item)),
            CatalogKind.Key or CatalogKind.ForeignKey =>
                throw new ArgumentException($"SQLite removes a {DesignText.Kind(item)} only with a copy of the table. Open the design of {item.Owner} to remove it."),
            CatalogKind.Schema or CatalogKind.Database => throw new ArgumentException("A SQLite database is a file. Delete the file to remove it."),
            _ => throw new ArgumentException($"{item.Name} cannot be removed."),
        };
    }

    /// <summary>Rejects entries that SQLite does not have.</summary>
    /// <param name="item">Entry.</param>
    [System.Runtime.CompilerServices.MethodImpl(System.Runtime.CompilerServices.MethodImplOptions.AggressiveInlining)]
    private static void RequireTrigger(CatalogItem item) => Require.That(item.Kind is CatalogKind.Trigger, $"SQLite has no entries of the kind {DesignText.Kind(item)}.");
}
