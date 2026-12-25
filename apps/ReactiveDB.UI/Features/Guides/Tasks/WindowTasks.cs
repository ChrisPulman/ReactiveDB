// Copyright (c) 2019-2026 Chris Pulman and contributors. All rights reserved.
// Chris Pulman and contributors licenses this file to you under the MIT license.
// See the LICENSE file in the project root for full license information.

using ReactiveDB.UI.Data.Guides;
using ReactiveDB.UI.Shell;

namespace ReactiveDB.UI.Features.Guides.Tasks;

/// <summary>Tasks that compare each row with the others of its group.</summary>
internal static class WindowTasks
{
    /// <summary>Value name of the direction.</summary>
    private const string Direction = "direction";

    /// <summary>Value name of the kind of place.</summary>
    private const string Ties = "ties";

    /// <summary>Places that leave a gap after equal values.</summary>
    private const string Shared = "rank";

    /// <summary>First number of rows of a moving average.</summary>
    private const int FirstWindow = 7;

    /// <summary>First number of rows of each group.</summary>
    private const int FirstPlaces = 3;

    /// <summary>Gets the tasks.</summary>
    internal static IReadOnlyList<GuideTask> All { get; } =
    [
        new("running-total", "Running total", "Adds each value to the ones before it, such as sales since the beginning.", GuideTopic.Comparisons, SeriesFields, Running)
            { Words = "cumulative sum window" },
        new("moving-average", "Moving average", "Smooths a series with the average of the last rows, so that the trend becomes visible.", GuideTopic.Comparisons, MovingFields, Moving)
            { Words = "rolling mean smooth window" },
        new("top-per-group", "Best rows of each group", "Keeps the first rows of each group, such as the three largest orders of every customer.", GuideTopic.Comparisons, TopFields, Top)
            { Words = "top n per group first largest latest" },
        new("rank", "Rank rows", "Numbers rows by their value, for the whole table or within each group.", GuideTopic.Comparisons, RankFields, Rank)
            { Words = "rank dense_rank place position order" },
        new("compare-previous", "Compare with the previous row", "Shows the change since the row before, as a number and in percent.", GuideTopic.Comparisons, SeriesFields, Compare)
            { Words = "lag difference growth change" },
    ];

    /// <summary>Writes a running total.</summary>
    /// <param name="form">Form.</param>
    /// <param name="values">Values.</param>
    /// <returns>The query.</returns>
    private static GuideScript Running(GuideForm form, FormValues values)
    {
        var rows = new PlainRows(form, form.Model(values));
        return Extend(
            form,
            values,
            rows,
            "Running total",
            $"sum({rows.Value(values, TaskFields.Value)}) OVER ({Window(form, values, rows, "ASC")} ROWS BETWEEN UNBOUNDED PRECEDING AND CURRENT ROW)",
            $"Every row with the total of {form.Name(values, TaskFields.Value)} up to this row, in the order of {form.Name(values, TaskFields.Order)}{Each(form, values)}.");
    }

    /// <summary>Describes the choices of a moving average.</summary>
    /// <param name="form">Form.</param>
    /// <returns>The fields.</returns>
    private static FormField[] MovingFields(GuideForm form) => [.. SeriesFields(form), TaskFields.WholeField(TaskFields.Count, "Rows in each average", FirstWindow)];

    /// <summary>Writes a moving average.</summary>
    /// <param name="form">Form.</param>
    /// <param name="values">Values.</param>
    /// <returns>The query.</returns>
    private static GuideScript Moving(GuideForm form, FormValues values)
    {
        var count = TaskFields.Whole(values, TaskFields.Count);
        var rows = new PlainRows(form, form.Model(values));
        var average = form.Parts.Total(TotalKind.Average, rows.Value(values, TaskFields.Value));
        return Extend(
            form,
            values,
            rows,
            "Moving average",
            $"{average} OVER ({Window(form, values, rows, "ASC")} ROWS BETWEEN {SqlParts.Whole(count - 1)} PRECEDING AND CURRENT ROW)",
            $"Every row with the average of {form.Name(values, TaskFields.Value)} in the last {count:N0} rows, in the order of {form.Name(values, TaskFields.Order)}{Each(form, values)}.");
    }

    /// <summary>Describes the choices of the best rows.</summary>
    /// <param name="form">Form.</param>
    /// <returns>The fields.</returns>
    private static FormField[] TopFields(GuideForm form) =>
    [
        form.TableField(ColumnUse.Group, ColumnUse.Order),
        form.ColumnField(TaskFields.Group, "For each", ColumnUse.Group),
        TaskFields.WholeField(TaskFields.Count, "Number of rows", FirstPlaces),
        form.ColumnField(TaskFields.Order, "With the", ColumnUse.Merit),
        DirectionField(),
    ];

    /// <summary>Writes the best rows.</summary>
    /// <param name="form">Form.</param>
    /// <param name="values">Values.</param>
    /// <returns>The query.</returns>
    private static GuideScript Top(GuideForm form, FormValues values)
    {
        var table = form.Model(values);
        var rows = new PlainRows(form, table);
        var place = form.Read(GuideForm.Free(table, "Place"));
        var count = TaskFields.Whole(values, TaskFields.Count);
        var sql = $"""
            SELECT {(rows.IsRenamed ? $"{rows.All("q")}, {place}" : "*")}
            FROM (
                SELECT t.*, row_number() OVER ({Window(form, values, rows, values.Text(Direction))}) AS {place}
                FROM {rows.From} AS t) AS q
            WHERE {place} <= {SqlParts.Whole(count)}
            """;
        var words = values.Text(Direction) == "ASC" ? "smallest or earliest" : "largest or latest";
        return new($"The {count:N0} rows of {table.Item.Name} with the {words} {form.Name(values, TaskFields.Order)}{Each(form, values)}.", sql)
        {
            Order = $"ORDER BY {rows.Value(values, TaskFields.Group)}, {place}",
            Reads = [table],
        };
    }

    /// <summary>Describes the choices of a ranking.</summary>
    /// <param name="form">Form.</param>
    /// <returns>The fields.</returns>
    private static FormField[] RankFields(GuideForm form) =>
    [
        form.TableField(ColumnUse.Number),
        form.ColumnField(TaskFields.Order, "Rank by", ColumnUse.Number),
        DirectionField(),
        FormField.Choice(
            Ties,
            "Equal values",
            new("share a place: 1, 1, 3", Shared),
            new("share a place: 1, 1, 2", "dense_rank"),
            new("get different places: 1, 2, 3", "row_number")),
        form.ColumnField(TaskFields.Group, "Start again for each", ColumnUse.Group, true),
    ];

    /// <summary>Writes a ranking.</summary>
    /// <param name="form">Form.</param>
    /// <param name="values">Values.</param>
    /// <returns>The query.</returns>
    private static GuideScript Rank(GuideForm form, FormValues values)
    {
        var rows = new PlainRows(form, form.Model(values));
        return Extend(
            form,
            values,
            rows,
            "Place",
            $"{values.Text(Ties)}() OVER ({Window(form, values, rows, values.Text(Direction))})",
            $"Every row with its place by {form.Name(values, TaskFields.Order)}{Each(form, values)}.",
            true);
    }

    /// <summary>Writes a comparison.</summary>
    /// <param name="form">Form.</param>
    /// <param name="values">Values.</param>
    /// <returns>The query.</returns>
    private static GuideScript Compare(GuideForm form, FormValues values)
    {
        var table = form.Model(values);
        var rows = new PlainRows(form, table);
        var value = rows.Value(values, TaskFields.Value);
        var before = form.Read(GuideForm.Free(table, "Previous value"));
        var percent = form.Parts.Calculate(CalculationKind.Percent, $"({value} - {before})", before);
        var sql = $"""
            SELECT {rows.All("q")}, {value} - {before}{form.As(GuideForm.Free(table, "Change"))}, {percent}{form.As(GuideForm.Free(table, "Change in percent"))}
            FROM (
                SELECT t.*, lag({value}) OVER ({Window(form, values, rows, "ASC")}) AS {before}
                FROM {rows.From} AS t) AS q
            """;
        var meaning = $"Every row with the change of {form.Name(values, TaskFields.Value)} since the row before, in the order of {form.Name(values, TaskFields.Order)}{Each(form, values)}.";
        return new(meaning, sql) { Order = $"ORDER BY {Keys(form, values, rows)}", Reads = [table] };
    }

    /// <summary>Describes the choices of a series.</summary>
    /// <param name="form">Form.</param>
    /// <returns>The fields.</returns>
    private static FormField[] SeriesFields(GuideForm form) =>
    [
        form.TableField(ColumnUse.Number, ColumnUse.Order),
        form.ColumnField(TaskFields.Value, "Numbers in", ColumnUse.Number),
        form.ColumnField(TaskFields.Order, "In the order of", ColumnUse.Order),
        form.ColumnField(TaskFields.Group, "Start again for each", ColumnUse.Group, true),
    ];

    /// <summary>Offers both directions.</summary>
    /// <returns>The field.</returns>
    [System.Runtime.CompilerServices.MethodImpl(System.Runtime.CompilerServices.MethodImplOptions.AggressiveInlining)]
    private static FormField DirectionField() => FormField.Choice(Direction, "First", new("Largest or latest", "DESC"), new("Smallest or earliest", "ASC"));

    /// <summary>Writes the group and the order of a window. The key makes the order of equal values repeatable.</summary>
    /// <param name="form">Form.</param>
    /// <param name="values">Values.</param>
    /// <param name="rows">Rows of the table.</param>
    /// <param name="direction">Direction of the order.</param>
    /// <returns>The window without its frame.</returns>
    private static string Window(GuideForm form, FormValues values, PlainRows rows, string direction)
    {
        var group = GuideForm.Has(values, TaskFields.Group) ? $"PARTITION BY {rows.Value(values, TaskFields.Group)} " : string.Empty;
        var order = rows.Value(values, TaskFields.Order);
        var isRank = values.Text(Ties) is { Length: > 0 } and not "row_number";
        return $"{group}ORDER BY {(direction == "DESC" ? form.Parts.Descending(order) : order)}{(isRank ? string.Empty : Tie(form, values, rows))}";
    }

    /// <summary>Writes the sort keys of a series.</summary>
    /// <param name="form">Form.</param>
    /// <param name="values">Values.</param>
    /// <param name="rows">Rows of the table.</param>
    /// <returns>The keys.</returns>
    private static string Keys(GuideForm form, FormValues values, PlainRows rows) =>
        $"{(GuideForm.Has(values, TaskFields.Group) ? $"{rows.Value(values, TaskFields.Group)}, " : string.Empty)}{rows.Value(values, TaskFields.Order)}{Tie(form, values, rows)}";

    /// <summary>Writes the keys that follow equal values.</summary>
    /// <param name="form">Form.</param>
    /// <param name="values">Values.</param>
    /// <param name="rows">Rows of the table.</param>
    /// <returns>Further sort keys.</returns>
    private static string Tie(GuideForm form, FormValues values, PlainRows rows)
    {
        var keys = new List<string>();
        foreach (var key in form.Model(values).RowKey)
        {
            if (key != form.Name(values, TaskFields.Order))
            {
                keys.Add($", {rows.Read(key)}");
            }
        }

        return string.Concat(keys);
    }

    /// <summary>Describes the group.</summary>
    /// <param name="form">Form.</param>
    /// <param name="values">Values.</param>
    /// <returns>Text, which is empty without a group.</returns>
    private static string Each(GuideForm form, FormValues values) => GuideForm.Has(values, TaskFields.Group) ? $" for each {form.Name(values, TaskFields.Group)}" : string.Empty;

    /// <summary>Writes every row with one more column.</summary>
    /// <param name="form">Form.</param>
    /// <param name="values">Values.</param>
    /// <param name="rows">Rows of the table.</param>
    /// <param name="name">Name of the column.</param>
    /// <param name="expression">SQL expression.</param>
    /// <param name="meaning">Description.</param>
    /// <param name="sortsByColumn">Whether the rows are sorted by the new column.</param>
    /// <returns>The query.</returns>
    private static GuideScript Extend(GuideForm form, FormValues values, PlainRows rows, string name, string expression, string meaning, bool sortsByColumn = false)
    {
        var table = form.Model(values);
        var group = GuideForm.Has(values, TaskFields.Group) ? $"{rows.Value(values, TaskFields.Group)}, " : string.Empty;
        return new(meaning, $"SELECT {rows.All("t")}, {expression}{form.As(GuideForm.Free(table, name))}\nFROM {rows.From} AS t")
        {
            Order = $"ORDER BY {(sortsByColumn ? $"{group}{SqlParts.Whole(table.Columns.Count + 1)}{Tie(form, values, rows)}" : Keys(form, values, rows))}",
            Reads = [table],
        };
    }
}
