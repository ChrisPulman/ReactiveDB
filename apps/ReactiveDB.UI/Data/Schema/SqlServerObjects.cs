// Copyright (c) 2019-2026 Chris Pulman and contributors. All rights reserved.
// Chris Pulman and contributors licenses this file to you under the MIT license.
// See the LICENSE file in the project root for full license information.

namespace ReactiveDB.UI.Data.Schema;

/// <summary>Creates and changes the views, schemas, sequences, routines and triggers of SQL Server, and removes entries of any kind.</summary>
internal static class SqlServerObjects
{
    /// <summary>Creates a view.</summary>
    /// <param name="view">Definition.</param>
    /// <returns>Ordered steps.</returns>
    internal static IReadOnlyList<DesignStep> CreateView(TableModel view) => [WriteView(view, "CREATE", "Create")];

    /// <summary>Changes a view. A new name needs a new view, because the stored statement would keep the old name.</summary>
    /// <param name="before">Stored definition.</param>
    /// <param name="after">Requested definition.</param>
    /// <returns>Ordered steps.</returns>
    internal static IReadOnlyList<DesignStep> AlterView(TableModel before, TableModel after)
    {
        if (SqlServerTables.Names.Relation(before.Item) != SqlServerTables.Names.Relation(after.Item))
        {
            return [Drop(before.Item), .. CreateView(after)];
        }

        return before.Definition == after.Definition ? [] : [WriteView(after, "CREATE OR ALTER", "Change")];
    }

    /// <summary>Creates a schema, sequence, routine or trigger.</summary>
    /// <param name="entry">Definition.</param>
    /// <returns>Ordered steps.</returns>
    internal static IReadOnlyList<DesignStep> Create(SchemaObject entry)
    {
        var item = entry.Item;
        var sql = item.Kind switch
        {
            CatalogKind.Schema => SqlServerTables.Alone($"CREATE SCHEMA {SqlServerTables.Names.Name(item.Name)}"),
            CatalogKind.Sequence => $"CREATE SEQUENCE {SqlServerTables.Names.Relation(item)}{SqlObjects.Sequence(entry.Sequence, "START WITH", false)}",
            _ => SqlServerTables.Alone(SqlObjects.Statement(entry)),
        };
        return [new(sql, $"Create {DesignText.Kind(item)} {item.Name}")];
    }

    /// <summary>Changes a schema, sequence, routine or trigger.</summary>
    /// <param name="before">Stored definition.</param>
    /// <param name="after">Requested definition.</param>
    /// <returns>Ordered steps.</returns>
    /// <exception cref="ArgumentException">SQL Server cannot make the change.</exception>
    internal static IReadOnlyList<DesignStep> Alter(SchemaObject before, SchemaObject after)
    {
        switch (after.Item.Kind)
        {
            case CatalogKind.Schema:
            {
                Require.That(before.Item.Name == after.Item.Name, "SQL Server cannot rename a schema. Create another one and move the tables into it.");
                return [];
            }

            case CatalogKind.Sequence:
            {
                var steps = new List<DesignStep>(SqlServerTables.Rename(before.Item, after.Item));
                if (before.Sequence != after.Sequence)
                {
                    var start = before.Sequence?.Start == after.Sequence?.Start ? string.Empty : "RESTART WITH";
                    steps.Add(new($"ALTER SEQUENCE {SqlServerTables.Names.Relation(after.Item)}{SqlObjects.Sequence(after.Sequence, start, true)}", $"Change sequence {after.Item.Name}"));
                }

                return steps;
            }

            default:
            {
                return SqlObjects.Replace(before, after, Drop, SqlServerTables.Alone);
            }
        }
    }

    /// <summary>Removes an entry.</summary>
    /// <param name="item">Entry.</param>
    /// <returns>The step.</returns>
    /// <exception cref="ArgumentException">SQL Server cannot remove the entry.</exception>
    internal static DesignStep Drop(CatalogItem item)
    {
        var name = SqlServerTables.Names.Name(item.Name);
        var relation = SqlServerTables.Names.Relation(item);
        return item.Kind switch
        {
            CatalogKind.Table => new($"DROP TABLE {relation}", DesignText.Drop(item), LosesData: true),
            CatalogKind.View => new($"DROP VIEW {relation}", DesignText.Drop(item)),
            CatalogKind.Index => new($"DROP INDEX {name} ON {SqlServerTables.Names.Owner(item)}", DesignText.Drop(item)),
            CatalogKind.Sequence => new($"DROP SEQUENCE {relation}", DesignText.Drop(item), LosesData: true),
            CatalogKind.Routine => new($"DROP {(DesignText.IsProcedure(item) ? "PROCEDURE" : "FUNCTION")} {relation}", DesignText.Drop(item)),
            CatalogKind.Trigger => new($"DROP TRIGGER {relation}", DesignText.Drop(item)),
            CatalogKind.Schema => new($"DROP SCHEMA {name}", $"Delete the empty schema {item.Name}"),
            CatalogKind.Database => new($"DROP DATABASE {name}", DesignText.Drop(item), LosesData: true) { OutsideTransaction = true },
            CatalogKind.Column => new($"ALTER TABLE {SqlServerTables.Names.Owner(item)} DROP COLUMN {name}", DesignText.Drop(item), LosesData: true),
            CatalogKind.Key or CatalogKind.ForeignKey or CatalogKind.Check =>
                new($"ALTER TABLE {SqlServerTables.Names.Owner(item)} DROP CONSTRAINT {name}", DesignText.Drop(item)),
            _ => throw new ArgumentException($"{item.Name} cannot be removed."),
        };
    }

    /// <summary>Writes the statement that creates a view.</summary>
    /// <param name="view">Definition.</param>
    /// <param name="verb">Start of the statement.</param>
    /// <param name="action">Start of the description.</param>
    /// <returns>The step.</returns>
    private static DesignStep WriteView(TableModel view, string verb, string action) => new(
        SqlServerTables.Alone($"{verb} VIEW {SqlServerTables.Names.Relation(view.Item)}{ViewText.Parse(view.Definition).Body}"),
        $"{action} view {view.Item.Name}");
}
