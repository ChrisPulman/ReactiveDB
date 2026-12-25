// Copyright (c) 2019-2026 Chris Pulman and contributors. All rights reserved.
// Chris Pulman and contributors licenses this file to you under the MIT license.
// See the LICENSE file in the project root for full license information.

namespace ReactiveDB.UI.Data.Schema;

/// <summary>Creates and changes the views, schemas, sequences, routines and triggers of PostgreSQL, and removes entries of any kind.</summary>
internal static class PostgreSqlObjects
{
    /// <summary>View whose rows are stored.</summary>
    private const string Materialized = "MATERIALIZED";

    /// <summary>Kind of a sequence in statements.</summary>
    private const string SequenceKind = "SEQUENCE";

    /// <summary>Creates a view.</summary>
    /// <param name="view">Definition.</param>
    /// <returns>Ordered steps.</returns>
    internal static IReadOnlyList<DesignStep> CreateView(TableModel view) => [WriteView(view, "CREATE", "Create")];

    /// <summary>Changes a view. PostgreSQL replaces a view only when its columns stay.</summary>
    /// <param name="before">Stored definition.</param>
    /// <param name="after">Requested definition.</param>
    /// <returns>Ordered steps.</returns>
    internal static IReadOnlyList<DesignStep> AlterView(TableModel before, TableModel after)
    {
        if (before.Definition == after.Definition)
        {
            return PostgreSqlTables.Rename(ViewKind(before), before.Item, after.Item);
        }

        var hasSameColumns = after.Columns.Count == 0 || SqlList.Same(
            SqlList.Map(before.Columns, static column => $"{column.Name} {column.Type}"),
            SqlList.Map(after.Columns, static column => $"{column.Name} {column.Type}"),
            StringComparer.Ordinal);
        var isStored = ViewKind(before) != ViewKind(after) || ViewKind(after).StartsWith(Materialized, StringComparison.Ordinal);
        return hasSameColumns && !isStored
            ? [.. PostgreSqlTables.Rename(ViewKind(before), before.Item, after.Item), WriteView(after, "CREATE OR REPLACE", "Change")]
            : [Drop(before.Item with { Detail = ViewKind(before) }), WriteView(after, "CREATE", "Create")];
    }

    /// <summary>Creates a schema, sequence, routine or trigger.</summary>
    /// <param name="entry">Definition.</param>
    /// <returns>Ordered steps.</returns>
    internal static IReadOnlyList<DesignStep> Create(SchemaObject entry)
    {
        var item = entry.Item;
        var sql = item.Kind switch
        {
            CatalogKind.Schema => $"CREATE SCHEMA {PostgreSqlTables.Names.Name(item.Name)}",
            CatalogKind.Sequence => $"CREATE SEQUENCE {PostgreSqlTables.Names.Relation(item)}{SqlObjects.Sequence(entry.Sequence, "START WITH", false)}",
            _ => SqlObjects.Statement(entry),
        };
        return [new(sql, $"Create {DesignText.Kind(item)} {item.Name}")];
    }

    /// <summary>Changes a schema, sequence, routine or trigger.</summary>
    /// <param name="before">Stored definition.</param>
    /// <param name="after">Requested definition.</param>
    /// <returns>Ordered steps.</returns>
    internal static IReadOnlyList<DesignStep> Alter(SchemaObject before, SchemaObject after)
    {
        if (after.Item.Kind is CatalogKind.Schema)
        {
            var (stored, requested) = (before.Item.Name, after.Item.Name);
            var sql = $"ALTER SCHEMA {PostgreSqlTables.Names.Name(stored)} RENAME TO {PostgreSqlTables.Names.Name(requested)}";
            return stored == requested ? [] : [new(sql, DesignText.Rename("schema", stored, requested))];
        }

        if (after.Item.Kind is not CatalogKind.Sequence)
        {
            return SqlObjects.Replace(before, after, Drop, static statement => statement);
        }

        var steps = new List<DesignStep>(PostgreSqlTables.Rename(SequenceKind, before.Item, after.Item));
        if (before.Sequence != after.Sequence)
        {
            steps.Add(new(
                $"ALTER SEQUENCE {PostgreSqlTables.Names.Relation(after.Item)}{SqlObjects.Sequence(after.Sequence, "START WITH", true)}",
                $"Change sequence {after.Item.Name}"));
        }

        return steps;
    }

    /// <summary>Removes an entry.</summary>
    /// <param name="item">Entry.</param>
    /// <returns>The step.</returns>
    /// <exception cref="ArgumentException">PostgreSQL cannot remove the entry.</exception>
    internal static DesignStep Drop(CatalogItem item)
    {
        var name = PostgreSqlTables.Names.Relation(item);
        return item.Kind switch
        {
            CatalogKind.Table => new($"DROP {(IsKind(item, "FOREIGN") ? "FOREIGN TABLE" : "TABLE")} {name}", DesignText.Drop(item), LosesData: true),
            CatalogKind.View => new($"DROP {(IsKind(item, Materialized) ? "MATERIALIZED VIEW" : "VIEW")} {name}", DesignText.Drop(item)),
            CatalogKind.Index => new($"DROP INDEX {name}", DesignText.Drop(item)),
            CatalogKind.Sequence => new($"DROP SEQUENCE {name}", DesignText.Drop(item), LosesData: true),
            CatalogKind.Routine => new($"DROP ROUTINE {name}{(item.Arguments is { } arguments ? $"({arguments})" : null)}", DesignText.Drop(item)),
            CatalogKind.Trigger => new($"DROP TRIGGER {PostgreSqlTables.Names.Name(item.Name)} ON {PostgreSqlTables.Names.Owner(item)}", DesignText.Drop(item)),
            CatalogKind.Schema => new($"DROP SCHEMA {PostgreSqlTables.Names.Name(item.Name)} CASCADE", DesignText.Drop(item), LosesData: true),
            CatalogKind.Database => new($"DROP DATABASE {PostgreSqlTables.Names.Name(item.Name)}", DesignText.Drop(item), LosesData: true) { OutsideTransaction = true },
            CatalogKind.Column => new($"ALTER TABLE {PostgreSqlTables.Names.Owner(item)} DROP COLUMN {PostgreSqlTables.Names.Name(item.Name)}", DesignText.Drop(item), LosesData: true),
            CatalogKind.Key or CatalogKind.ForeignKey or CatalogKind.Check =>
                new($"ALTER TABLE {PostgreSqlTables.Names.Owner(item)} DROP CONSTRAINT {PostgreSqlTables.Names.Name(item.Name)}", DesignText.Drop(item)),
            _ => throw new ArgumentException($"{item.Name} cannot be removed."),
        };
    }

    /// <summary>Reports whether the catalog describes an entry with a word.</summary>
    /// <param name="item">Entry.</param>
    /// <param name="word">Word.</param>
    /// <returns>Whether its detail contains the word.</returns>
    private static bool IsKind(CatalogItem item, string word) => item.Detail?.Contains(word, StringComparison.OrdinalIgnoreCase) == true;

    /// <summary>Names the kind of a view.</summary>
    /// <param name="view">Definition.</param>
    /// <returns>The words in statements.</returns>
    private static string ViewKind(TableModel view) => IsKind(view.Item, Materialized) || ViewText.Parse(view.Definition).Options.StartsWith(Materialized, StringComparison.OrdinalIgnoreCase)
        ? "MATERIALIZED VIEW"
        : "VIEW";

    /// <summary>Writes the statement that creates a view.</summary>
    /// <param name="view">Definition.</param>
    /// <param name="verb">Start of the statement.</param>
    /// <param name="action">Start of the description.</param>
    /// <returns>The step.</returns>
    private static DesignStep WriteView(TableModel view, string verb, string action) =>
        new($"{verb} {ViewKind(view)} {PostgreSqlTables.Names.Relation(view.Item)}{ViewText.Parse(view.Definition).Body}", $"{action} view {view.Item.Name}");
}
