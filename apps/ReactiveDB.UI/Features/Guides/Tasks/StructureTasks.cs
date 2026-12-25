// Copyright (c) 2019-2026 Chris Pulman and contributors. All rights reserved.
// Chris Pulman and contributors licenses this file to you under the MIT license.
// See the LICENSE file in the project root for full license information.

using ReactiveDB.UI.Data.Editing;
using ReactiveDB.UI.Data.Guides;
using ReactiveDB.UI.Data.Schema;
using ReactiveDB.UI.Shell;

namespace ReactiveDB.UI.Features.Guides.Tasks;

/// <summary>Tasks that find relations between the rows of one table.</summary>
internal static class StructureTasks
{
    /// <summary>Value name of a column with whole numbers.</summary>
    private const string Number = "number";

    /// <summary>Value name of the kind of answer.</summary>
    private const string Kind = "kind";

    /// <summary>Kind that lists unbroken ranges.</summary>
    private const string Ranges = "ranges";

    /// <summary>Value name of the column that identifies a row.</summary>
    private const string Key = "key";

    /// <summary>Value name of the column with the superior row.</summary>
    private const string Parent = "parent";

    /// <summary>Value name of the column with the shown name.</summary>
    private const string Label = "label";

    /// <summary>Value name of the compared columns.</summary>
    private const string Same = "same";

    /// <summary>Deepest level of a hierarchy, so that a circle ends.</summary>
    private const int Deepest = 100;

    /// <summary>Rank of the column with a declared relation, the best one.</summary>
    private const int Declared = 3;

    /// <summary>Rank of a column whose name tells what it is.</summary>
    private const int Named = 2;

    /// <summary>Gets the tasks.</summary>
    internal static IReadOnlyList<GuideTask> All { get; } =
    [
        new("number-gaps", "Missing numbers and ranges", "Finds missing numbers, such as lost invoices, or lists the unbroken ranges.", GuideTopic.Structure, GapFields, Gaps)
            { Words = "gaps islands sequence missing consecutive" },
        new("hierarchy", "Hierarchy", "Shows the rows below each other, such as managers with their teams or folders with their contents.", GuideTopic.Structure, TreeFields, Tree)
            { Words = "recursive tree parent child levels organization" },
        new("find-duplicates", "Find duplicates", "Lists values that appear in more than one row.", GuideTopic.Structure, DuplicateFields, Duplicates)
            { Words = "double repeated same unique" },
    ];

    /// <summary>Describes the choices of a search for gaps.</summary>
    /// <param name="form">Form.</param>
    /// <returns>The fields.</returns>
    private static FormField[] GapFields(GuideForm form) =>
    [
        form.TableField(ColumnUse.Whole),
        form.ColumnField(Number, "Numbers in", ColumnUse.Whole),
        FormField.Choice(Kind, "Show", new("missing numbers", string.Empty), new("unbroken ranges", Ranges)),
        form.ColumnField(TaskFields.Group, "Separately for each", ColumnUse.Group, true),
    ];

    /// <summary>Writes a search for gaps or ranges.</summary>
    /// <param name="form">Form.</param>
    /// <param name="values">Values.</param>
    /// <returns>The query.</returns>
    private static GuideScript Gaps(GuideForm form, FormValues values)
    {
        var number = form.Value(values, Number);
        var isGrouped = GuideForm.Has(values, TaskFields.Group);
        var group = isGrouped ? $"{form.Value(values, TaskFields.Group)} AS g, " : string.Empty;
        var label = isGrouped ? $"g{form.As(form.Name(values, TaskFields.Group))}, " : string.Empty;
        var (partition, key) = isGrouped ? ("PARTITION BY g ", "g, ") : (string.Empty, string.Empty);
        var different = $"SELECT DISTINCT {group}{number} AS n FROM {form.From(values)} WHERE {number} IS NOT NULL";
        var name = form.Name(values, Number);
        var order = isGrouped ? "ORDER BY 1, 2" : "ORDER BY 1";
        if (values.Text(Kind) == Ranges)
        {
            // The difference between a number and its position is the same within an unbroken range.
            var ranges = $"""
                SELECT {label}min(n){form.As("From")}, max(n){form.As("To")}, count(*){form.As("Count")}
                FROM (
                    SELECT {key}n, n - row_number() OVER ({partition}ORDER BY n) AS shift
                    FROM ({different}) AS d) AS q
                GROUP BY {key}shift
                """;
            return new($"Unbroken ranges of {name}.", ranges) { Order = order, Reads = [form.Model(values)] };
        }

        var sql = $"""
            SELECT {label}n + 1{form.As("Missing from")}, following - 1{form.As("Missing to")}, following - n - 1{form.As("Count")}
            FROM (
                SELECT {key}n, lead(n) OVER ({partition}ORDER BY n) AS following
                FROM ({different}) AS d) AS q
            WHERE following - n > 1
            """;
        return new($"Numbers that are missing between the values of {name}.", sql) { Order = order, Reads = [form.Model(values)] };
    }

    /// <summary>Describes the choices of a hierarchy. Tables that refer to themselves come first.</summary>
    /// <param name="form">Form.</param>
    /// <returns>The fields.</returns>
    private static FormField[] TreeFields(GuideForm form)
    {
        var table = form.TableField(ColumnUse.Key, ColumnUse.Key);
        foreach (var choice in table.Choices)
        {
            if (choice.Result is not TableModel model || Superior(model) is null)
            {
                continue;
            }

            table = table with { Default = model };
            break;
        }

        return
        [
            table,
            form.ColumnField(Key, "Each row has the key", ColumnUse.Key),
            FormField.Choice(Parent, "and the key of its superior row in") with
            {
                DependsOn = [GuideForm.Table, Key],
                IsRequired = true,
                Load = (values, _) => Task.FromResult<IReadOnlyList<FormChoice>>(Parents(form, values)),
            },
            form.ColumnField(Label, "Show the name in", ColumnUse.Text, true),
        ];
    }

    /// <summary>Finds the column that refers to another row of the same table.</summary>
    /// <param name="table">Table.</param>
    /// <returns>The column name, or null.</returns>
    private static string? Superior(TableModel table)
    {
        foreach (var relation in table.ForeignKeys)
        {
            if (relation is { Columns: [var column] } && relation.Target.Name == table.Item.Name && relation.Target.Schema == table.Item.Schema)
            {
                return column;
            }
        }

        return null;
    }

    /// <summary>Offers the columns that can hold the key of another row.</summary>
    /// <param name="form">Form.</param>
    /// <param name="values">Values.</param>
    /// <returns>Choices, the declared relation first.</returns>
    private static List<FormChoice> Parents(GuideForm form, FormValues values)
    {
        var choices = new List<FormChoice>();
        if (values.Choice<TableModel>(GuideForm.Table) is not { } table)
        {
            return choices;
        }

        var superior = Superior(table);
        var key = table.Column(values.Text(Key));
        for (var rank = Declared; rank >= 0; rank--)
        {
            foreach (var column in table.Columns)
            {
                if (Rank(column.Name, superior) == rank && CanBeParent(form, table, key, column))
                {
                    choices.Add(new(column.Name, column.Name, column.Type.ToLowerInvariant()));
                }
            }
        }

        return choices;
    }

    /// <summary>Rates a column by its name.</summary>
    /// <param name="name">Column name.</param>
    /// <param name="superior">Column with a declared relation, or null.</param>
    /// <returns>A higher number for a better choice.</returns>
    private static int Rank(string name, string? superior)
    {
        if (name == superior)
        {
            return Declared;
        }

        if (ColumnFit.IsSuperior(name))
        {
            return Named;
        }

        return ColumnFit.IsReference(name) ? 1 : 0;
    }

    /// <summary>Reports whether a column can hold the key of another row.</summary>
    /// <param name="form">Form.</param>
    /// <param name="table">Table.</param>
    /// <param name="key">Column with the keys, or null.</param>
    /// <param name="column">Column.</param>
    /// <returns>Whether it is another column with the same kind of values, because servers refuse to compare others.</returns>
    private static bool CanBeParent(GuideForm form, TableModel table, ColumnModel? key, ColumnModel column)
    {
        if (column.Name == key?.Name || SqlList.Contains(table.RowKey, column.Name) || ColumnFit.Score(form.Source, table, column, ColumnUse.Key) == ColumnFit.None)
        {
            return false;
        }

        var (kind, wanted) = (form.Source.Format(column).Kind, key is null ? null : (ValueKind?)form.Source.Format(key).Kind);
        return wanted is null || kind == wanted || (QuestionColumns.IsNumber(kind) && QuestionColumns.IsNumber(wanted.Value));
    }

    /// <summary>Writes a hierarchy.</summary>
    /// <param name="form">Form.</param>
    /// <param name="values">Values.</param>
    /// <returns>The query.</returns>
    /// <exception cref="ArgumentException">No column can hold the key of a superior row.</exception>
    private static GuideScript Tree(GuideForm form, FormValues values)
    {
        if (!GuideForm.Has(values, Parent))
        {
            throw new ArgumentException($"{form.Model(values).Item.Name} has no second column with keys, so none of its rows is below another one.");
        }

        var (key, parent) = (form.Value(values, Key), form.Value(values, Parent));
        var label = GuideForm.Has(values, Label) ? form.Value(values, Label) : key;
        var from = form.From(values);
        var source = $"SELECT {key} AS k, {parent} AS p, {form.Parts.Text(label)} AS label FROM {from}";
        var path = form.Source.Flavor switch
        {
            // The first part of the query decides how long the path can become.
            SqlFlavor.MySql => "CAST(label AS CHAR(2000))",
            SqlFlavor.SqlServer => "CAST(label AS nvarchar(4000))",
            _ => "label",
        };
        var longer = form.Parts.Concat("t.path", "' > '", "c.label");
        longer = form.Source.Flavor is SqlFlavor.SqlServer ? $"CAST({longer} AS nvarchar(4000))" : longer;
        var sql = $"""
            WITH {(form.Source.Flavor is SqlFlavor.SqlServer ? string.Empty : "RECURSIVE ")}levels_found AS (
                SELECT k, p, label, 1 AS level, {path} AS path FROM ({source}) AS s
                WHERE p IS NULL OR p = k OR p NOT IN (SELECT {key} FROM {from} WHERE {key} IS NOT NULL)
                UNION ALL
                SELECT c.k, c.p, c.label, t.level + 1, {longer}
                FROM ({source}) AS c JOIN levels_found AS t ON c.p = t.k
                WHERE c.p <> c.k AND t.level < {SqlParts.Whole(Deepest)})
            SELECT path{form.As("Full path")}, level{form.As("Level")}, label{form.As("Name")}, k{form.As(form.Name(values, Key))}, p{form.As(form.Name(values, Parent))}
            FROM levels_found
            """;
        return new($"Rows of {form.Model(values).Item.Name} below the row that {form.Name(values, Parent)} names. Rows without such a row are at the top.", sql)
        {
            Order = "ORDER BY 1",
            Reads = [form.Model(values)],
        };
    }

    /// <summary>Describes the choices of a search for duplicates.</summary>
    /// <param name="form">Form.</param>
    /// <returns>The fields.</returns>
    private static FormField[] DuplicateFields(GuideForm form) => [form.TableField(ColumnUse.Group), form.ColumnsField(Same, "Rows are duplicates when these are equal", ColumnUse.Group, 1)];

    /// <summary>Writes a search for duplicates.</summary>
    /// <param name="form">Form.</param>
    /// <param name="values">Values.</param>
    /// <returns>The query.</returns>
    private static GuideScript Duplicates(GuideForm form, FormValues values)
    {
        var table = form.Model(values);
        var same = GuideForm.Selected(values, Same);
        var columns = SqlList.Join(same, form.Read);
        var range = table.RowKey is [var key]
            ? $", min({form.Read(key)}){form.As($"First {key}")}, max({form.Read(key)}){form.As($"Last {key}")}"
            : string.Empty;
        var sql = $"SELECT {columns}, count(*){form.As("Number of rows")}{range}\nFROM {form.From(values)}\nGROUP BY {columns}\nHAVING count(*) > 1";
        return new($"Values of {QuestionText.List(same)} that appear in more than one row of {table.Item.Name}.", sql)
        {
            Order = $"ORDER BY {SqlParts.Whole(same.Count + 1)} DESC, 1",
            Reads = [table],
        };
    }
}
