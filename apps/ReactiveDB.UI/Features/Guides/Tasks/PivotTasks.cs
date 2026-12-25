// Copyright (c) 2019-2026 Chris Pulman and contributors. All rights reserved.
// Chris Pulman and contributors licenses this file to you under the MIT license.
// See the LICENSE file in the project root for full license information.

using ReactiveDB.UI.Data.Guides;
using ReactiveDB.UI.Data.Schema;
using ReactiveDB.UI.Shell;

namespace ReactiveDB.UI.Features.Guides.Tasks;

/// <summary>Tasks that turn rows into columns and columns into rows, and that add subtotals.</summary>
internal static class PivotTasks
{
    /// <summary>Value name of the column whose values become columns.</summary>
    private const string Across = "across";

    /// <summary>Value name of the period of these values.</summary>
    private const string AcrossPeriod = "acrossPeriod";

    /// <summary>Value name of the values that become columns.</summary>
    private const string Heads = "heads";

    /// <summary>Value name of the columns that become rows.</summary>
    private const string Parts = "parts";

    /// <summary>Value name of the columns that stay.</summary>
    private const string Kept = "kept";

    /// <summary>Value name of the kind of subtotals.</summary>
    private const string Levels = "levels";

    /// <summary>Label of a subtotal.</summary>
    private const string Everything = "All";

    /// <summary>Largest number of values that can become columns.</summary>
    private const int MaximumHeads = 200;

    /// <summary>Values that become columns at first.</summary>
    private const int FirstHeads = 12;

    /// <summary>Largest number of columns whose combinations get subtotals.</summary>
    private const int MaximumLevels = 5;

    /// <summary>Groups that are selected at first.</summary>
    private const int FirstLevels = 2;

    /// <summary>Subtotals for every combination of the columns.</summary>
    private const string Cube = "cube";

    /// <summary>Subtotals for each column alone.</summary>
    private const string Single = "single";

    /// <summary>Gets the tasks.</summary>
    internal static IReadOnlyList<GuideTask> All { get; } =
    [
        new("pivot", "Turn values into columns", "Compares groups side by side, for example one column for each status or month.", GuideTopic.Summaries, PivotFields, Pivot)
            { Words = "pivot crosstab cross table matrix wide" },
        new("unpivot", "Turn columns into rows", "Puts the values of several columns below each other, for example of twelve month columns.", GuideTopic.Summaries, UnpivotFields, Unpivot)
            { Words = "unpivot melt long stack" },
        new("subtotals", "Subtotals and grand total", "Adds a row with the total of each group and a grand total.", GuideTopic.Summaries, SubtotalFields, Subtotal)
            { Words = "rollup cube grouping sets sum" },
    ];

    /// <summary>Describes the choices of a pivot.</summary>
    /// <param name="form">Form.</param>
    /// <returns>The fields.</returns>
    private static FormField[] PivotFields(GuideForm form) =>
    [
        form.TableField(ColumnUse.Group, ColumnUse.Group),
        form.ColumnField(Across, "One column for each value of", ColumnUse.Group),
        TaskFields.PeriodField(form, AcrossPeriod, Across),
        FormField.Columns(Heads, "Values that become columns") with
        {
            DependsOn = [GuideForm.Table, Across, AcrossPeriod],
            IsRequired = true,
            Load = (values, token) => HeadsAsync(form, values, token),
        },
        GuideForm.Other(form.ColumnField(TaskFields.Group, "One row for each", ColumnUse.Order), Across, true),
        TaskFields.PeriodField(form, TaskFields.Period, TaskFields.Group),
        TaskFields.TotalField(true),
        form.ColumnField(TaskFields.Value, "Of", ColumnUse.Number) with { IsVisible = TaskFields.NeedsValue },
    ];

    /// <summary>Reads the values that can become columns.</summary>
    /// <param name="form">Form.</param>
    /// <param name="values">Values.</param>
    /// <param name="cancellationToken">Stops the read.</param>
    /// <returns>Choices.</returns>
    private static async Task<IReadOnlyList<FormChoice>> HeadsAsync(GuideForm form, FormValues values, CancellationToken cancellationToken)
    {
        if (values.Choice<object>(GuideForm.Table) is null || form.Find(values, Across) is null)
        {
            return [];
        }

        var value = Head(form, values);
        var sql = $"SELECT DISTINCT {form.Parts.Top(MaximumHeads)}{value} AS v\nFROM {form.From(values)}\nWHERE {form.Value(values, Across)} IS NOT NULL\nORDER BY 1{form.Parts.Limit(MaximumHeads)}";
        var choices = await ColumnValues.ListAsync(form.Source.Session, sql, cancellationToken).ConfigureAwait(false);
        for (var index = 0; index < Math.Min(FirstHeads, choices.Count); index++)
        {
            choices[index] = choices[index] with { IsChecked = true };
        }

        return choices;
    }

    /// <summary>Writes the text that names a column of a pivot.</summary>
    /// <param name="form">Form.</param>
    /// <param name="values">Values.</param>
    /// <returns>The SQL expression.</returns>
    private static string Head(GuideForm form, FormValues values)
    {
        var column = form.Value(values, Across);
        return TaskFields.IsDate(form, values, Across) ? form.Parts.PeriodText(column, values.Choice<DatePeriod>(AcrossPeriod)) : form.Parts.Text(column);
    }

    /// <summary>Writes a pivot.</summary>
    /// <param name="form">Form.</param>
    /// <param name="values">Values.</param>
    /// <returns>The query.</returns>
    private static GuideScript Pivot(GuideForm form, FormValues values)
    {
        var row = TaskFields.GroupValue(form, values, TaskFields.Group, TaskFields.Period);
        var rowName = TaskFields.GroupName(form, values, TaskFields.Group, TaskFields.Period);
        var head = Head(form, values);
        var total = values.Choice<TotalKind>(TaskFields.Total);
        var value = total is TotalKind.Rows ? "1" : form.Value(values, TaskFields.Value);
        var columns = new List<string> { $"{row}{form.As(rowName)}" };
        foreach (var name in GuideForm.Selected(values, Heads))
        {
            var part = $"CASE WHEN {head} = {form.Literal(name)} THEN {value} END";
            var cell = total is TotalKind.Rows ? $"count({part})" : form.Parts.Total(total, part);
            columns.Add($"{cell}{form.As(name.Equals(rowName, StringComparison.OrdinalIgnoreCase) ? $"{name} " : name)}");
        }

        var meaning = $"{TaskFields.TotalName(form, values)} for each {rowName}, with one column for each value of {form.Name(values, Across)}.";
        return new(meaning, $"SELECT {string.Join(",\n    ", columns)}\nFROM {form.From(values)}\nGROUP BY {form.Parts.Group(1, row)}") { Order = "ORDER BY 1", Reads = [form.Model(values)] };
    }

    /// <summary>Describes the choices of an unpivot.</summary>
    /// <param name="form">Form.</param>
    /// <returns>The fields.</returns>
    private static FormField[] UnpivotFields(GuideForm form) =>
    [
        form.TableField(ColumnUse.Number),

        // A value says little without the columns that tell where it belongs, such as its date.
        GuideForm.Checked(form.ColumnsField(Kept, "Columns that stay", ColumnUse.Key, 0), (table, name) => !IsPart(form, table, name)),
        GuideForm.Checked(form.ColumnsField(Parts, "Columns that become rows", ColumnUse.Number, 0), (table, name) => IsPart(form, table, name)),
    ];

    /// <summary>Reports whether the values of a column are measured, so that they can stand below each other.</summary>
    /// <param name="form">Form.</param>
    /// <param name="table">Table.</param>
    /// <param name="name">Column name.</param>
    /// <returns>Whether the column holds numbers that are no keys.</returns>
    private static bool IsPart(GuideForm form, TableModel table, string name) =>
        !ColumnFit.IsReference(name) && !SqlList.Contains(table.RowKey, name) && table.Column(name) is { } column && QuestionColumns.IsNumber(form.Source.Format(column).Kind);

    /// <summary>Writes an unpivot.</summary>
    /// <param name="form">Form.</param>
    /// <param name="values">Values.</param>
    /// <returns>The query.</returns>
    private static GuideScript Unpivot(GuideForm form, FormValues values)
    {
        var table = form.Model(values);
        var kept = GuideForm.Selected(values, Kept);
        var parts = GuideForm.Selected(values, Parts);
        var type = table.Column(parts[0])?.Type;
        var (isSame, isNumber) = (true, true);
        foreach (var part in parts)
        {
            isSame &= table.Column(part)?.Type == type;
            isNumber &= table.Column(part) is { } column && QuestionColumns.IsNumber(form.Source.Format(column).Kind);
        }

        var stays = SqlList.Join(kept, form.Read);
        var (name, value) = (GuideForm.Free(table, "name"), GuideForm.Free(table, "value"));
        var rows = SqlList.Map(
            parts,
            part => $"SELECT {stays}, {form.Literal(part)}{form.As(name)}, {(isSame || isNumber ? form.Read(part) : form.Parts.Text(form.Read(part)))}{form.As(value)} FROM {form.From(values)}");
        return new($"One row of {table.Item.Name} for each of the columns {QuestionText.List(parts)}.", string.Join("\nUNION ALL\n", rows))
        {
            Order = $"ORDER BY {SqlParts.Whole(1)}, {SqlParts.Whole(kept.Count + 1)}",
            Reads = [table],
        };
    }

    /// <summary>Describes the choices of subtotals.</summary>
    /// <param name="form">Form.</param>
    /// <returns>The fields.</returns>
    private static FormField[] SubtotalFields(GuideForm form) =>
    [
        form.TableField(ColumnUse.Group),
        form.ColumnsField(Parts, "Groups, from large to small", ColumnUse.Group, FirstLevels),
        FormField.Choice(Levels, "Subtotals", new("For each group from left to right", string.Empty), new("For every combination of groups", Cube), new("For each column alone", Single)),
        TaskFields.TotalField(true),
        form.ColumnField(TaskFields.Value, "Of", ColumnUse.Number) with { IsVisible = TaskFields.NeedsValue },
    ];

    /// <summary>Lists the combinations of groups that get a total. Bit 0 stands for the first group.</summary>
    /// <param name="count">Number of groups.</param>
    /// <param name="levels">Kind of subtotals.</param>
    /// <returns>Combinations from the finest to the grand total.</returns>
    private static List<int> Combinations(int count, string levels)
    {
        var all = (1 << count) - 1;
        var result = new List<int>();
        for (var set = all; set >= 0; set--)
        {
            // The first groups together have only low bits.
            var isKept = levels switch
            {
                Cube => true,
                Single => (set & (set - 1)) == 0,
                _ => (set & (set + 1)) == 0,
            };
            if (isKept)
            {
                result.Add(set);
            }
        }

        return result;
    }

    /// <summary>Writes subtotals. SQLite, MySQL and MariaDB cannot group by several sets, so each set is a query there.</summary>
    /// <param name="form">Form.</param>
    /// <param name="values">Values.</param>
    /// <returns>The query.</returns>
    /// <exception cref="ArgumentException">Too many groups are selected.</exception>
    private static GuideScript Subtotal(GuideForm form, FormValues values)
    {
        var groups = GuideForm.Selected(values, Parts);
        if (groups.Count > MaximumLevels)
        {
            throw new ArgumentException($"Select at most {MaximumLevels} groups.");
        }

        var total = values.Choice<TotalKind>(TaskFields.Total);
        var isCount = total is TotalKind.Rows;
        var rows = new PlainRows(form, form.Model(values), isCount ? groups : [.. groups, form.Name(values, TaskFields.Value)]);
        var value = form.Parts.Total(total, isCount ? string.Empty : rows.Value(values, TaskFields.Value));
        var sets = Combinations(groups.Count, values.Text(Levels));
        var answer = $"{value}{form.As(TaskFields.TotalName(form, values))}\nFROM {rows.From}{(rows.IsRenamed ? " AS q" : string.Empty)}";
        var sql = form.Source.Flavor is SqlFlavor.Sqlite or SqlFlavor.MySql
            ? string.Join("\nUNION ALL\n", sets.ConvertAll(Separate))
            : $"SELECT {SqlList.Join(Indexes(groups), Labeled)}, {answer}\nGROUP BY GROUPING SETS ({string.Join(SqlList.Comma, sets.ConvertAll(set => $"({Names(set)})"))})";
        return new($"{TaskFields.TotalName(form, values)} for {QuestionText.List(groups)}, with subtotals and a grand total.", sql)
        {
            Order = $"ORDER BY {SqlList.Join(Indexes(groups), static index => SqlParts.Whole(index + 1))}",
            Reads = [form.Model(values)],
        };

        string Separate(int set) => $"SELECT {SqlList.Join(Indexes(groups), index => Fixed(index, set))}, {answer}{(set == 0 ? string.Empty : $"\nGROUP BY {Names(set)}")}";

        string Text(int index) => $"coalesce({form.Parts.Text(rows.Bare(groups[index]))}, '')";

        string Fixed(int index, int set) => $"{((set & (1 << index)) == 0 ? form.Literal(Everything) : Text(index))}{form.As(groups[index])}";

        string Labeled(int index) => $"CASE WHEN grouping({rows.Bare(groups[index])}) = 1 THEN {form.Literal(Everything)} ELSE {Text(index)} END{form.As(groups[index])}";

        string Names(int set)
        {
            var names = new List<string>();
            for (var index = 0; index < groups.Count; index++)
            {
                if ((set & (1 << index)) != 0)
                {
                    names.Add(rows.Bare(groups[index]));
                }
            }

            return string.Join(SqlList.Comma, names);
        }
    }

    /// <summary>Lists positions.</summary>
    /// <param name="items">Items.</param>
    /// <returns>Numbers from zero.</returns>
    private static int[] Indexes(IReadOnlyList<string> items)
    {
        var result = new int[items.Count];
        for (var index = 0; index < result.Length; index++)
        {
            result[index] = index;
        }

        return result;
    }
}
