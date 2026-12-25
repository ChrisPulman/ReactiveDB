// Copyright (c) 2019-2026 Chris Pulman and contributors. All rights reserved.
// Chris Pulman and contributors licenses this file to you under the MIT license.
// See the LICENSE file in the project root for full license information.

namespace ReactiveDB.UI.Data.Schema;

/// <summary>Creates MySQL and MariaDB tables, and writes the statements for their parts.</summary>
internal static class MySqlTables
{
    /// <summary>Product name in messages.</summary>
    private const string Source = "MySQL";

    /// <summary>Index over the words of a text.</summary>
    private const string FullText = "FULLTEXT";

    /// <summary>Index over shapes.</summary>
    private const string Spatial = "SPATIAL";

    /// <summary>Gets the name syntax.</summary>
    internal static SqlNames Names { get; } = new('`', '`');

    /// <summary>Gets the comparison rules.</summary>
    internal static DiffRules Rules { get; } = new(Source, StringComparer.OrdinalIgnoreCase, Names.Name, Names.Relation, MySqlTypes.Same)
    {
        MovesColumns = true,
        AddsInPlace = true,
        Refers = MySqlTypes.Refers,
        LocksReferences = true,
        LocksTargets = true,
        LocksIndexes = true,
        LocksNames = true,
        Renames = [TableChangeKind.RenameKey, TableChangeKind.RenameIndex],
    };

    /// <summary>Gets the writer of the common parts of a definition.</summary>
    internal static TableText Text { get; } = new(Names.Name, Names.Relation);

    /// <summary>Changes the descriptions of a table and its columns.</summary>
    /// <param name="before">Stored definition, or null for a new table.</param>
    /// <param name="after">Requested definition.</param>
    /// <returns>Ordered steps.</returns>
    internal static IReadOnlyList<DesignStep> Describe(TableModel? before, TableModel after)
    {
        var renamed = new Dictionary<string, string>(Rules.Names);
        foreach (var column in after.Columns)
        {
            if (column.Original is { } original && original != column.Name)
            {
                renamed.Add(original, column.Name);
            }
        }

        // A new table already has the descriptions of its columns.
        var columns = new MySqlColumns(before?.Definition, new(renamed, Names.Name));
        return TableComments.Write(before, before is null ? after with { Columns = [] } : after, (column, _, text) =>
        {
            var change = column is null ? $"COMMENT = {MySqlLiteral.Comment(text ?? string.Empty)}" : $"MODIFY COLUMN {columns.Write(column with { Comment = text ?? string.Empty }, true)}";
            return $"ALTER TABLE {Names.Relation(after.Item)} {change}";
        });
    }

    /// <summary>Creates a table and its indexes.</summary>
    /// <param name="table">Definition.</param>
    /// <returns>Ordered steps.</returns>
    internal static IReadOnlyList<DesignStep> Create(TableModel table)
    {
        var model = Standard(table);
        TableChecks.Validate(model, Rules.Names);
        RequireSupported(model);
        var columns = new MySqlColumns(table.Definition, null);
        var sql = Text.Create(model.Item, SqlList.Map(model.Columns, column => columns.Write(column, true)), model.Keys, model.Checks, model.ForeignKeys);
        var steps = new List<DesignStep> { new(sql, $"Create table {model.Item.Name}") };
        foreach (var index in model.Indexes)
        {
            steps.Add(new(CreateIndex(model, index), DesignText.Index("Add", index)));
        }

        return steps;
    }

    /// <summary>Removes the name of the primary key, which MySQL ignores.</summary>
    /// <param name="table">Definition.</param>
    /// <returns>The definition as MySQL stores it.</returns>
    internal static TableModel Standard(TableModel table) => table with
    {
        Keys = SqlList.Map(table.Keys, static key => key.IsPrimary ? key with { Name = null } : key),
        ReferencedBy = SqlList.Map(table.ReferencedBy, Standard),
    };

    /// <summary>Rejects what MySQL cannot do.</summary>
    /// <param name="table">Requested definition.</param>
    internal static void RequireSupported(TableModel table)
    {
        foreach (var column in table.Columns)
        {
            Require.That(
                !column.IsIdentity || KeyOf(table, column.Name) is not null,
                $"{Source} numbers rows only in a key. Make {column.Name} the first column of the primary key or of a unique key.");
        }

        foreach (var key in table.ForeignKeys)
        {
            Require.That(
                !SetsDefault(key.OnDelete) && !SetsDefault(key.OnUpdate),
                $"{Source} cannot set the default when a referenced row changes. Choose another action for the reference to {key.Target.Name}.");
        }
    }

    /// <summary>Finds the key that starts with a column.</summary>
    /// <param name="table">Definition.</param>
    /// <param name="column">Column name.</param>
    /// <returns>The key, or null.</returns>
    internal static KeyModel? KeyOf(TableModel table, string column)
    {
        foreach (var key in table.Keys)
        {
            if (Rules.Names.Equals(key.Columns[0], column))
            {
                return key;
            }
        }

        return null;
    }

    /// <summary>Writes the statement that creates an index.</summary>
    /// <param name="table">Table.</param>
    /// <param name="index">Index.</param>
    /// <returns>The statement.</returns>
    internal static string CreateIndex(TableModel table, IndexModel index)
    {
        Require.That(string.IsNullOrWhiteSpace(index.Filter), $"{Source} has no indexes with a condition. Remove the condition of {index.Name}.");
        var method = string.IsNullOrWhiteSpace(index.Method) ? Rules.DefaultMethod : index.Method.Trim().ToUpperInvariant();
        var isSpecial = method is FullText or Spatial;
        var kind = isSpecial ? $"{method} " : string.Empty;
        var parts = SqlList.Join(IndexOrder.Read(index), part => Part(table, index, part, isSpecial));
        var suffix = isSpecial || method == Rules.DefaultMethod ? string.Empty : $" USING {method}";
        return $"CREATE {(index.IsUnique ? "UNIQUE " : kind)}INDEX {Names.Name(index.Name)} ON {Names.Relation(table.Item)} ({parts}){suffix}";
    }

    /// <summary>Recognizes the reference action that MySQL reads but does not carry out.</summary>
    /// <param name="action">Action, or null.</param>
    /// <returns>Whether it sets the default.</returns>
    private static bool SetsDefault(string? action) => action?.Trim().Equals("SET DEFAULT", StringComparison.OrdinalIgnoreCase) == true;

    /// <summary>Writes one part of an index: a column, the start of a column or an expression.</summary>
    /// <param name="table">Table.</param>
    /// <param name="index">Index.</param>
    /// <param name="part">Part.</param>
    /// <param name="isSpecial">Whether the index covers whole values of any length.</param>
    /// <returns>The clause.</returns>
    private static string Part(TableModel table, IndexModel index, string part, bool isSpecial)
    {
        var (expression, direction) = IndexPart.Parse(part);
        if (table.Column(expression) is { } column)
        {
            Require.That(isSpecial || !MySqlTypes.IsLong(column.Type), $"{column.Name} holds long values. Index {index.Name} needs a length, such as {column.Name}(100).");
            return Names.Name(column.Name) + direction;
        }

        var start = expression.LastIndexOf('(');
        var length = start > 0 && expression.EndsWith(')') ? expression.AsSpan(start + 1).TrimEnd(')') : [];
        if (!length.IsEmpty && !length.ContainsAnyExceptInRange('0', '9') && table.Column(expression[..start].Trim(' ', '`')) is { } prefixed)
        {
            return $"{Names.Name(prefixed.Name)}({length}){direction}";
        }

        return (SqlDefault.IsEnclosed(expression) ? expression : $"({expression})") + direction;
    }
}
