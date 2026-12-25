// Copyright (c) 2019-2026 Chris Pulman and contributors. All rights reserved.
// Chris Pulman and contributors licenses this file to you under the MIT license.
// See the LICENSE file in the project root for full license information.

using System.Globalization;
using ReactiveDB.UI.Data.Schema;

namespace ReactiveDB.UI.Data.Guides;

/// <summary>Finds the tables that belong to those of a question.</summary>
internal static class RelationHints
{
    /// <summary>Largest number of suggestions.</summary>
    internal const int Maximum = 24;

    /// <summary>Name of a key column.</summary>
    private const string Id = "id";

    /// <summary>End of the name of a column that refers to another table.</summary>
    private const string IdSuffix = "_id";

    /// <summary>Lists suggestions: declared relations first, then columns with matching names.</summary>
    /// <param name="question">Question.</param>
    /// <param name="database">Every table of the source.</param>
    /// <returns>Suggestions without tables that are already connected in the same way.</returns>
    internal static IReadOnlyList<RelationHint> Find(Question question, IReadOnlyList<TableModel> database)
    {
        var result = new List<RelationHint>();
        foreach (var table in question.Tables)
        {
            if (Model(table, database) is { } model)
            {
                AddDeclared(result, question, table, model, database);
            }
        }

        foreach (var table in question.Tables)
        {
            if (Model(table, database) is { } model)
            {
                AddNamed(result, question, table, model, database);
            }
        }

        return result.Count > Maximum ? result[..Maximum] : result;
    }

    /// <summary>Finds the columns that connect one table: those of a declared relation, or those with matching names.</summary>
    /// <param name="question">Question.</param>
    /// <param name="other">Table to add.</param>
    /// <param name="database">Every table of the source.</param>
    /// <returns>The suggestion, or null when nothing speaks for a connection that the question does not have yet.</returns>
    internal static RelationHint? For(Question question, TableModel other, IReadOnlyList<TableModel> database)
    {
        // Only this table can be the other side, and it is meant even when another schema has a table with its name.
        TableModel[] target = [other];
        var result = new List<RelationHint>();
        foreach (var table in question.Tables)
        {
            if (Model(table, database) is { } model)
            {
                AddDeclared(result, question, table, model, target);
            }
        }

        foreach (var table in question.Tables)
        {
            if (Model(table, database) is { } model)
            {
                AddNamed(result, question, table, model, target);
            }
        }

        return result.Find(hint => hint.Table.Is(other.Item));
    }

    /// <summary>Finds the definition of a table.</summary>
    /// <param name="table">Table of a question.</param>
    /// <param name="database">Every table of the source.</param>
    /// <returns>The definition, or null.</returns>
    internal static TableModel? Model(QuestionTable table, IReadOnlyList<TableModel> database)
    {
        foreach (var model in database)
        {
            if (table.Is(model.Item))
            {
                return model;
            }
        }

        return null;
    }

    /// <summary>Finds a name for another table of a question.</summary>
    /// <param name="question">Question.</param>
    /// <param name="name">Table name.</param>
    /// <returns>A simple name that no other table of the question has.</returns>
    internal static string Alias(Question question, string name)
    {
        var simple = SqlName.Simple(name, "rows");
        var candidate = simple;
        for (var suffix = 2; question.Table(candidate) is not null; suffix++)
        {
            candidate = $"{simple}_{suffix.ToString(CultureInfo.InvariantCulture)}";
        }

        return candidate;
    }

    /// <summary>Adds the relations that the database declares, in both directions.</summary>
    /// <param name="result">Destination.</param>
    /// <param name="question">Question.</param>
    /// <param name="table">Table of the question.</param>
    /// <param name="model">Its definition.</param>
    /// <param name="database">Every table of the source.</param>
    private static void AddDeclared(List<RelationHint> result, Question question, QuestionTable table, TableModel model, IReadOnlyList<TableModel> database)
    {
        foreach (var key in model.ForeignKeys)
        {
            Add(result, question, table, key.Target, key.Columns, key.TargetColumns, true);
        }

        foreach (var other in database)
        {
            foreach (var key in other.ForeignKeys)
            {
                if (table.Is(key.Target))
                {
                    Add(result, question, table, other.Item, key.TargetColumns, key.Columns, true);
                }
            }
        }
    }

    /// <summary>Adds tables whose column names match, for databases and files without declared relations.</summary>
    /// <param name="result">Destination.</param>
    /// <param name="question">Question.</param>
    /// <param name="table">Table of the question.</param>
    /// <param name="model">Its definition.</param>
    /// <param name="database">Every table of the source.</param>
    private static void AddNamed(List<RelationHint> result, Question question, QuestionTable table, TableModel model, IReadOnlyList<TableModel> database)
    {
        foreach (var other in database)
        {
            if (table.Is(other.Item) || result.Count >= Maximum)
            {
                continue;
            }

            if (Match(model, other) is { } forward && !IsCopy(table, other.Item, database))
            {
                Add(result, question, table, other.Item, [forward.Column], [forward.Target], false);
            }
            else if (Match(other, model) is { } backward && !IsCopy(table, other.Item, database))
            {
                Add(result, question, table, other.Item, [backward.Target], [backward.Column], false);
            }
        }
    }

    /// <summary>Reports whether another schema or database only repeats a table that is beside the one of the question, such as a test database on the same server.</summary>
    /// <param name="table">Table of the question.</param>
    /// <param name="other">Table that could be meant.</param>
    /// <param name="database">Every table of the source.</param>
    /// <returns>Whether the table beside the known one is meant instead.</returns>
    private static bool IsCopy(QuestionTable table, CatalogItem other, IReadOnlyList<TableModel> database) =>
        (other.Schema != table.Schema || other.Database != table.Database) && Model(table with { Name = other.Name }, database) is not null;

    /// <summary>Finds a column that seems to refer to another table.</summary>
    /// <param name="model">Table with the reference.</param>
    /// <param name="target">Table that is referred to.</param>
    /// <returns>Both columns, or null.</returns>
    private static (string Column, string Target)? Match(TableModel model, TableModel target)
    {
        foreach (var column in model.Columns)
        {
            if (!column.Name.EndsWith(IdSuffix, StringComparison.OrdinalIgnoreCase) || column.Name.Length == IdSuffix.Length)
            {
                continue;
            }

            var subject = column.Name[..^IdSuffix.Length];
            if (!IsNamed(target.Item.Name, subject))
            {
                continue;
            }

            foreach (var candidate in target.Columns)
            {
                if (candidate.Name.Equals(Id, StringComparison.OrdinalIgnoreCase) || candidate.Name.Equals(column.Name, StringComparison.OrdinalIgnoreCase))
                {
                    return (column.Name, candidate.Name);
                }
            }
        }

        return null;
    }

    /// <summary>Reports whether a table holds a kind of thing, whether its name is written as one or several.</summary>
    /// <param name="table">Table name, which can be a file name.</param>
    /// <param name="subject">Thing in the singular.</param>
    /// <returns>Whether the names match.</returns>
    private static bool IsNamed(string table, string subject)
    {
        var name = Path.GetFileNameWithoutExtension(table);
        return name.Equals(subject, StringComparison.OrdinalIgnoreCase)
            || name.Equals($"{subject}s", StringComparison.OrdinalIgnoreCase)
            || name.Equals($"{subject}es", StringComparison.OrdinalIgnoreCase)
            || (subject.EndsWith('y') && name.Equals($"{subject[..^1]}ies", StringComparison.OrdinalIgnoreCase));
    }

    /// <summary>Adds a suggestion unless the question already connects the tables like this.</summary>
    /// <param name="result">Destination.</param>
    /// <param name="question">Question.</param>
    /// <param name="table">Table of the question.</param>
    /// <param name="other">Table to add.</param>
    /// <param name="columns">Columns of the table of the question.</param>
    /// <param name="targets">Columns of the table to add.</param>
    /// <param name="declared">Whether the database declares the relation.</param>
    private static void Add(List<RelationHint> result, Question question, QuestionTable table, CatalogItem other, IReadOnlyList<string> columns, IReadOnlyList<string> targets, bool declared)
    {
        var links = new QuestionLink[Math.Min(columns.Count, targets.Count)];
        for (var index = 0; index < links.Length; index++)
        {
            links[index] = new(new(table.Alias, columns[index]), targets[index]);
        }

        if (links.Length == 0 || IsLinked(question, table, other, links))
        {
            return;
        }

        foreach (var known in result)
        {
            if (known.Table.Is(other) && known.Table.Links[0] == links[0])
            {
                return;
            }
        }

        result.Add(new(new(Alias(question, other.Name), other.Name, other.Schema, other.Database) { Links = links }, declared));
    }

    /// <summary>Reports whether a question already contains a connection, whichever of the tables was added first.</summary>
    /// <param name="question">Question.</param>
    /// <param name="table">Table of the question.</param>
    /// <param name="other">Table to add.</param>
    /// <param name="links">Links to add.</param>
    /// <returns>Whether the connection exists.</returns>
    private static bool IsLinked(Question question, QuestionTable table, CatalogItem other, QuestionLink[] links)
    {
        foreach (var known in question.Tables)
        {
            if (!known.Is(other))
            {
                continue;
            }

            foreach (var link in known.Links)
            {
                if (link == links[0])
                {
                    return true;
                }
            }

            foreach (var link in table.Links)
            {
                if (link.Left.Table == known.Alias && link.Left.Name == links[0].Column && link.Column == links[0].Left.Name)
                {
                    return true;
                }
            }
        }

        return false;
    }
}
