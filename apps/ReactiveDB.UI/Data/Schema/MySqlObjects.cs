// Copyright (c) 2019-2026 Chris Pulman and contributors. All rights reserved.
// Chris Pulman and contributors licenses this file to you under the MIT license.
// See the LICENSE file in the project root for full license information.

namespace ReactiveDB.UI.Data.Schema;

/// <summary>Creates and changes the views, databases, routines and triggers of MySQL and MariaDB, and removes entries of any kind.</summary>
internal static class MySqlObjects
{
    /// <summary>Name of every primary key.</summary>
    private const string Primary = "PRIMARY";

    /// <summary>Creates a view.</summary>
    /// <param name="view">Definition.</param>
    /// <returns>Ordered steps.</returns>
    internal static IReadOnlyList<DesignStep> CreateView(TableModel view) => [WriteView(view, "CREATE", "Create")];

    /// <summary>Changes a view.</summary>
    /// <param name="before">Stored definition.</param>
    /// <param name="after">Requested definition.</param>
    /// <returns>Ordered steps.</returns>
    internal static IReadOnlyList<DesignStep> AlterView(TableModel before, TableModel after)
    {
        var steps = new List<DesignStep>(Rename(before.Item, after.Item));
        if (before.Definition != after.Definition)
        {
            steps.Add(WriteView(after, "CREATE OR REPLACE", "Change"));
        }

        return steps;
    }

    /// <summary>Creates a database, sequence, routine or trigger.</summary>
    /// <param name="entry">Definition.</param>
    /// <returns>Ordered steps.</returns>
    internal static IReadOnlyList<DesignStep> Create(SchemaObject entry)
    {
        var item = entry.Item;
        var sql = item.Kind switch
        {
            CatalogKind.Schema or CatalogKind.Database => $"CREATE DATABASE {MySqlTables.Names.Name(item.Name)}",
            CatalogKind.Sequence => $"CREATE SEQUENCE {MySqlTables.Names.Relation(item)}{SqlObjects.Sequence(entry.Sequence, "START WITH", false)}",
            _ => SqlObjects.Statement(entry),
        };
        return [new(sql, $"Create {DesignText.Kind(item)} {item.Name}")];
    }

    /// <summary>Changes a database, sequence, routine or trigger.</summary>
    /// <param name="before">Stored definition.</param>
    /// <param name="after">Requested definition.</param>
    /// <returns>Ordered steps.</returns>
    /// <exception cref="ArgumentException">MySQL cannot make the change.</exception>
    internal static IReadOnlyList<DesignStep> Alter(SchemaObject before, SchemaObject after)
    {
        switch (after.Item.Kind)
        {
            case CatalogKind.Schema or CatalogKind.Database:
            {
                Require.That(before.Item.Name == after.Item.Name, "MySQL cannot rename a database. Create another one and move the tables into it.");
                return [];
            }

            case CatalogKind.Sequence:
            {
                var steps = new List<DesignStep>(Rename(before.Item, after.Item));
                if (before.Sequence != after.Sequence)
                {
                    var options = SqlObjects.Sequence(after.Sequence, "START WITH", true, "NOCYCLE");
                    steps.Add(new($"ALTER SEQUENCE {MySqlTables.Names.Relation(after.Item)}{options}", $"Change sequence {after.Item.Name}"));
                }

                return steps;
            }

            default:
            {
                return SqlObjects.Replace(before, after, Drop, static statement => statement);
            }
        }
    }

    /// <summary>Removes an entry.</summary>
    /// <param name="item">Entry.</param>
    /// <returns>The step.</returns>
    /// <exception cref="ArgumentException">MySQL cannot remove the entry.</exception>
    internal static DesignStep Drop(CatalogItem item)
    {
        var name = MySqlTables.Names.Name(item.Name);
        var relation = MySqlTables.Names.Relation(item);
        return item.Kind switch
        {
            CatalogKind.Table => new($"DROP TABLE {relation}", DesignText.Drop(item), LosesData: true),
            CatalogKind.View => new($"DROP VIEW {relation}", DesignText.Drop(item)),
            CatalogKind.Sequence => new($"DROP SEQUENCE {relation}", DesignText.Drop(item), LosesData: true),
            CatalogKind.Routine => new($"DROP {(DesignText.IsProcedure(item) ? "PROCEDURE" : "FUNCTION")} {relation}", DesignText.Drop(item)),
            CatalogKind.Trigger => new($"DROP TRIGGER {relation}", DesignText.Drop(item)),
            CatalogKind.Schema or CatalogKind.Database => new($"DROP DATABASE {name}", DesignText.Drop(item), LosesData: true),
            CatalogKind.Column => new($"{Alter(item)} DROP COLUMN {name}", DesignText.Drop(item), true, true),
            CatalogKind.Key when item.Name.Equals(Primary, StringComparison.OrdinalIgnoreCase) => new($"{Alter(item)} DROP PRIMARY KEY", DesignText.Drop(item), true),
            CatalogKind.Key or CatalogKind.Index => new($"{Alter(item)} DROP INDEX {name}", DesignText.Drop(item)),
            CatalogKind.ForeignKey => new($"{Alter(item)} DROP FOREIGN KEY {name}", DesignText.Drop(item)),
            CatalogKind.Check => new($"{Alter(item)} DROP CONSTRAINT {name}", DesignText.Drop(item)),
            _ => throw new ArgumentException($"{item.Name} cannot be removed."),
        };
    }

    /// <summary>Starts a statement that changes the table of an entry.</summary>
    /// <param name="item">Entry.</param>
    /// <returns>The start of the statement.</returns>
    private static string Alter(CatalogItem item) => $"ALTER TABLE {MySqlTables.Names.Owner(item)}";

    /// <summary>Renames a view or sequence.</summary>
    /// <param name="before">Stored entry.</param>
    /// <param name="after">Requested entry.</param>
    /// <returns>Ordered steps.</returns>
    private static IReadOnlyList<DesignStep> Rename(CatalogItem before, CatalogItem after)
    {
        var (stored, requested) = (MySqlTables.Names.Relation(before), MySqlTables.Names.Relation(after));
        return stored == requested ? [] : [new($"RENAME TABLE {stored} TO {requested}", DesignText.Rename(before, after))];
    }

    /// <summary>Writes the statement that creates a view, with its stored options.</summary>
    /// <param name="view">Definition.</param>
    /// <param name="verb">Start of the statement.</param>
    /// <param name="action">Start of the description.</param>
    /// <returns>The step.</returns>
    private static DesignStep WriteView(TableModel view, string verb, string action)
    {
        var (options, body) = ViewText.Parse(view.Definition);
        return new($"{verb} {options}VIEW {MySqlTables.Names.Relation(view.Item)}{body}", $"{action} view {view.Item.Name}");
    }
}
