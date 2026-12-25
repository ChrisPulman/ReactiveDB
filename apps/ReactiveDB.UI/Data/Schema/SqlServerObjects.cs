// Copyright (c) 2019-2026 Chris Pulman and contributors. All rights reserved.
// Chris Pulman and contributors licenses this file to you under the MIT license.
// See the LICENSE file in the project root for full license information.

using System.Text;

namespace ReactiveDB.UI.Data.Schema;

/// <summary>Creates and changes the views, schemas, sequences, routines and triggers of SQL Server, and removes entries of any kind.</summary>
internal static class SqlServerObjects
{
    /// <summary>First word of a new entry.</summary>
    private const string Creating = "CREATE";

    /// <summary>Words that create an entry or change the stored one.</summary>
    private const string Replacing = "CREATE OR ALTER";

    /// <summary>Word before the name of a procedure.</summary>
    private const string Procedure = "PROCEDURE";

    /// <summary>Creates a view.</summary>
    /// <param name="view">Definition.</param>
    /// <returns>Ordered steps.</returns>
    internal static IReadOnlyList<DesignStep> CreateView(TableModel view) => [WriteView(view, Creating, "Create")];

    /// <summary>Changes a view in place, which keeps its rights. A new name also needs the statement again, because the server keeps its text as it was.</summary>
    /// <param name="before">Stored definition.</param>
    /// <param name="after">Requested definition.</param>
    /// <returns>Ordered steps.</returns>
    internal static IReadOnlyList<DesignStep> AlterView(TableModel before, TableModel after)
    {
        if (SqlServerTables.Names.Relation(before.Item) != SqlServerTables.Names.Relation(after.Item))
        {
            return [.. SqlServerTables.Rename(before.Item, after.Item), WriteView(after, Replacing, "Change")];
        }

        return before.Definition == after.Definition ? [] : [WriteView(after, Replacing, "Change")];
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
                return before.Definition is { } stored && Form(stored) is { } form && form == Form(after.Definition ?? string.Empty)
                    ? Replace(before, after)
                    : SqlObjects.Replace(before, after, Drop, SqlServerTables.Alone);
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
            CatalogKind.Routine => new($"DROP {(DesignText.IsProcedure(item) ? Procedure : "FUNCTION")} {relation}", DesignText.Drop(item)),
            CatalogKind.Trigger => new($"DROP TRIGGER {relation}", DesignText.Drop(item)),
            CatalogKind.Schema => new($"DROP SCHEMA {name}", $"Delete the empty schema {item.Name}"),
            CatalogKind.Database => new($"DROP DATABASE {name}", DesignText.Drop(item), LosesData: true) { OutsideTransaction = true },
            CatalogKind.Column => new(
                $"{SqlServerTables.DropDefault(SqlServerTables.Names.Owner(item), item.Name)};\nALTER TABLE {SqlServerTables.Names.Owner(item)} DROP COLUMN {name}",
                DesignText.Drop(item),
                LosesData: true),
            CatalogKind.Key or CatalogKind.ForeignKey or CatalogKind.Check =>
                new($"ALTER TABLE {SqlServerTables.Names.Owner(item)} DROP CONSTRAINT {name}", DesignText.Drop(item)),
            _ => throw new ArgumentException($"{item.Name} cannot be removed."),
        };
    }

    /// <summary>Writes the statement that creates a view, and its indexes, which the server removes when the query changes.</summary>
    /// <param name="view">Definition.</param>
    /// <param name="verb">Start of the statement.</param>
    /// <param name="action">Start of the description.</param>
    /// <returns>The step.</returns>
    private static DesignStep WriteView(TableModel view, string verb, string action)
    {
        var batches = TransactSql.Batches(view.Definition ?? string.Empty);
        var text = ViewText.Parse(batches.Count == 0 ? null : batches[0].Sql);
        var sql = new StringBuilder(SqlServerTables.Alone($"{verb} VIEW {SqlServerTables.Names.Relation(view.Item)}{SqlServerQuery.Unordered(text.Body)}"));
        for (var index = 1; index < batches.Count; index++)
        {
            _ = sql.Append(";\n").Append(SqlServerTables.Alone(batches[index].Sql));
        }

        return new(sql.ToString(), $"{action} view {view.Item.Name}");
    }

    /// <summary>Changes a function or procedure in place, which keeps its rights.</summary>
    /// <param name="before">Stored definition.</param>
    /// <param name="after">Requested definition of the same form.</param>
    /// <returns>Ordered steps.</returns>
    private static IReadOnlyList<DesignStep> Replace(SchemaObject before, SchemaObject after)
    {
        var statement = SqlObjects.Statement(after);
        if (statement == SqlObjects.Statement(before))
        {
            return [];
        }

        var tokens = new SqlTokens(statement) { HasLists = false };
        var isNew = tokens.MoveNext() && tokens.Is(Creating);
        var (start, end) = (tokens.Start, tokens.End);
        var text = isNew && tokens.MoveNext() && !tokens.Is("OR") ? $"{statement[..start]}{Replacing}{statement[end..]}" : statement;
        return [.. SqlServerTables.Rename(before.Item, after.Item), new(SqlServerTables.Alone(text), $"Change {DesignText.Kind(after.Item)} {after.Item.Name}")];
    }

    /// <summary>Finds what a statement creates. The server changes a function or procedure only into one of the same form.</summary>
    /// <param name="statement">Statement.</param>
    /// <returns>The form, or null when the statement creates something else.</returns>
    private static string? Form(string statement)
    {
        var tokens = new SqlTokens(statement) { HasLists = false };
        while (tokens.MoveNext())
        {
            switch (tokens.Current.ToString().ToUpperInvariant())
            {
                case Procedure or "PROC":
                    return Procedure;
                case "RETURNS":
                    return tokens.MoveNext() && (tokens.Is("TABLE") || tokens.Is("@")) ? tokens.Current.ToString().ToUpperInvariant() : "VALUE";
                case "TRIGGER":
                    return null;
                case "@":
                {
                    // The name of a parameter can be one of these words.
                    _ = tokens.MoveNext();
                    break;
                }
            }
        }

        return null;
    }
}
