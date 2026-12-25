// Copyright (c) 2019-2026 Chris Pulman and contributors. All rights reserved.
// Chris Pulman and contributors licenses this file to you under the MIT license.
// See the LICENSE file in the project root for full license information.

using ReactiveDB.UI.Data.Guides;
using ReactiveDB.UI.Data.Schema;
using ReactiveDB.UI.Shell;

namespace ReactiveDB.UI.Features.Guides.Tasks;

/// <summary>Tasks that describe how values are distributed and related.</summary>
internal static class StatisticTasks
{
    /// <summary>Value name of the number of parts.</summary>
    private const string Parts = "parts";

    /// <summary>Value name of the second column.</summary>
    private const string Other = "other";

    /// <summary>Value name of the number that makes a sample repeatable.</summary>
    private const string Seed = "seed";

    /// <summary>First number of parts of a histogram.</summary>
    private const int FirstParts = 10;

    /// <summary>First size of a sample.</summary>
    private const int FirstSample = 100;

    /// <summary>First number that makes a sample repeatable.</summary>
    private const int FirstSeed = 42;

    /// <summary>Name of a column with a number of rows.</summary>
    private const string Rows = "Number of rows";

    /// <summary>Order of the first column.</summary>
    private const string First = "ORDER BY 1";

    /// <summary>Gets the tasks.</summary>
    internal static IReadOnlyList<GuideTask> All { get; } =
    [
        new("histogram", "Distribution of values", "Counts how many values fall into each of several equal ranges.", GuideTopic.Summaries, HistogramFields, Histogram)
            { Words = "histogram bins frequency spread" },
        new("quantiles", "Typical values and spread", "Shows the smallest, middle and largest values and the average.", GuideTopic.Summaries, QuantileFields, Quantiles)
            { Words = "quantiles median percentile quartile average box plot" },
        new("correlation", "Relation between two numbers", "Measures how strongly two numbers change together and fits a line.", GuideTopic.Summaries, CorrelationFields, Correlate)
            { Words = "correlation regression trend slope" },
        new("sample", "Random sample", "Picks some rows at random to look at a large table quickly.", GuideTopic.Summaries, SampleFields, Sample)
            { Words = "sampling random subset" },
    ];

    /// <summary>Describes the choices of a histogram.</summary>
    /// <param name="form">Form.</param>
    /// <returns>The fields.</returns>
    private static FormField[] HistogramFields(GuideForm form) =>
    [
        form.TableField(ColumnUse.Number),
        form.ColumnField(TaskFields.Value, "Numbers in", ColumnUse.Number),
        TaskFields.WholeField(Parts, "Number of ranges", FirstParts),
    ];

    /// <summary>Writes a histogram.</summary>
    /// <param name="form">Form.</param>
    /// <param name="values">Values.</param>
    /// <returns>The query.</returns>
    private static GuideScript Histogram(GuideForm form, FormValues values)
    {
        var column = form.Value(values, TaskFields.Value);
        var parts = SqlParts.Whole(TaskFields.Whole(values, Parts));
        var last = SqlParts.Whole(TaskFields.Whole(values, Parts) - 1);
        var bin = form.Parts.Truncate($"(source.v - span.low) * {parts} / span.extent");
        var sql = $"""
            WITH source AS (SELECT 1.0 * {column} AS v FROM {form.From(values)} WHERE {column} IS NOT NULL),
            span AS (SELECT min(v) AS low, max(v) AS high, max(v) - min(v) AS extent FROM source),
            ranged AS (
                SELECT span.low AS low, span.extent AS extent, CASE WHEN span.extent = 0 THEN 0 WHEN source.v >= span.high THEN {last} ELSE {bin} END AS bin
                FROM source CROSS JOIN span)
            SELECT low + bin * extent / {parts}{form.As("From")}, low + (bin + 1) * extent / {parts}{form.As("To")}, count(*){form.As(Rows)}
            FROM ranged
            GROUP BY low, extent, bin
            """;
        return new($"Number of rows of {form.Model(values).Item.Name} in {parts} equal ranges of {form.Name(values, TaskFields.Value)}.", sql) { Order = First, Reads = [form.Model(values)] };
    }

    /// <summary>Describes the choices of typical values.</summary>
    /// <param name="form">Form.</param>
    /// <returns>The fields.</returns>
    private static FormField[] QuantileFields(GuideForm form) =>
    [
        form.TableField(ColumnUse.Number),
        form.ColumnField(TaskFields.Value, "Numbers in", ColumnUse.Number),
        form.ColumnField(TaskFields.Group, "For each", ColumnUse.Group, true),
    ];

    /// <summary>Writes typical values. Sources without the function take the value at the position.</summary>
    /// <param name="form">Form.</param>
    /// <param name="values">Values.</param>
    /// <returns>The query.</returns>
    private static GuideScript Quantiles(GuideForm form, FormValues values)
    {
        const string quarter = "0.25";
        const string half = "0.5";
        const string threeQuarters = "0.75";
        var column = form.Value(values, TaskFields.Value);
        var from = $"\nFROM {form.From(values)}\nWHERE {column} IS NOT NULL";
        var group = GuideForm.Has(values, TaskFields.Group) ? form.Value(values, TaskFields.Group) : null;
        var isBuiltIn = form.Source.Flavor is SqlFlavor.Native or SqlFlavor.PostgreSql;
        var value = isBuiltIn ? column : "v";
        var source = isBuiltIn ? from : Placed(column, group, from);
        var (label, grouping, each) = Grouping(form, values, isBuiltIn ? group : "g");
        var sql = $"""
            SELECT {label}count(*){form.As("Number of values")}, min({value}){form.As("Smallest")},
                {At(quarter)}{form.As("Lower quarter")}, {At(half)}{form.As("Middle")}, {At(threeQuarters)}{form.As("Upper quarter")},
                max({value}){form.As("Largest")}, {form.Parts.Total(TotalKind.Average, value)}{form.As("Average")}{source}{grouping}
            """;
        return new($"Typical values of {form.Name(values, TaskFields.Value)}{each}. Half of all values lie between the quarters.", sql)
        {
            Order = group is null ? string.Empty : First,
            Reads = [form.Model(values)],
        };

        string At(string share) => form.Source.Flavor switch
        {
            SqlFlavor.Native => $"quantile_cont({column}, {share})",
            SqlFlavor.PostgreSql => $"percentile_cont({share}) WITHIN GROUP (ORDER BY {column})",
            _ => $"min(CASE WHEN place >= {share} * n THEN v END)",
        };
    }

    /// <summary>Writes the parts of a query with an optional group.</summary>
    /// <param name="form">Form.</param>
    /// <param name="values">Values.</param>
    /// <param name="key">Expression of the group.</param>
    /// <returns>The column of the group, the grouping and the description, which are empty without a group.</returns>
    private static (string Label, string Grouping, string Each) Grouping(GuideForm form, FormValues values, string? key)
    {
        if (!GuideForm.Has(values, TaskFields.Group))
        {
            return (string.Empty, string.Empty, string.Empty);
        }

        var name = form.Name(values, TaskFields.Group);
        return ($"{key}{form.As(name)}, ", $"\nGROUP BY {key}", $" for each {name}");
    }

    /// <summary>Writes the values with their position and number, for sources that cannot calculate quantiles.</summary>
    /// <param name="column">Column with the numbers.</param>
    /// <param name="group">Group, or null.</param>
    /// <param name="from">Table and filter.</param>
    /// <returns>The source of the query.</returns>
    private static string Placed(string column, string? group, string from)
    {
        var (key, partition) = group is null ? (string.Empty, string.Empty) : ($"{group} AS g, ", $"PARTITION BY {group}");
        return $"\nFROM (\n    SELECT {key}{column} AS v, row_number() OVER ({partition} ORDER BY {column}) AS place, count(*) OVER ({partition}) AS n{from}) AS q";
    }

    /// <summary>Describes the choices of a relation.</summary>
    /// <param name="form">Form.</param>
    /// <returns>The fields.</returns>
    private static FormField[] CorrelationFields(GuideForm form) =>
    [
        form.TableField(ColumnUse.Number),
        form.ColumnField(Other, "When this number changes", ColumnUse.Number),
        GuideForm.Other(form.ColumnField(TaskFields.Value, "how does this one change?", ColumnUse.Number), Other, false),
        form.ColumnField(TaskFields.Group, "For each", ColumnUse.Group, true),
    ];

    /// <summary>Writes the correlation and the fitted line. The sums work on every source.</summary>
    /// <param name="form">Form.</param>
    /// <param name="values">Values.</param>
    /// <returns>The query.</returns>
    private static GuideScript Correlate(GuideForm form, FormValues values)
    {
        var (x, y) = (form.Value(values, Other), form.Value(values, TaskFields.Value));
        var isBuiltIn = form.Source.Flavor is SqlFlavor.Native or SqlFlavor.PostgreSql;
        var (label, grouping, each) = Grouping(form, values, "g");
        var (key, group) = each.Length == 0 ? (string.Empty, string.Empty) : ("g, ", $"{form.Value(values, TaskFields.Group)} AS g, ");
        var source = $"SELECT {group}1e0 * {x} AS x, 1e0 * {y} AS y\nFROM {form.From(values)}\nWHERE {x} IS NOT NULL AND {y} IS NOT NULL";
        const string slope = "(n * xy - sx * sy) / nullif(n * xx - sx * sx, 0)";
        var sql = isBuiltIn
            ? $"""
                SELECT {label}count(*){form.As(Rows)}, corr(y, x){form.As("Correlation")}, regr_slope(y, x){form.As("Change per unit")},
                    regr_intercept(y, x){form.As("Value at zero")}, regr_r2(y, x){form.As("Explained share")}
                FROM ({source}) AS q{grouping}
                """
            : $"""
                SELECT {label}n{form.As(Rows)}, (n * xy - sx * sy) / nullif(sqrt((n * xx - sx * sx) * (n * yy - sy * sy)), 0){form.As("Correlation")},
                    {slope}{form.As("Change per unit")}, (sy - {slope} * sx) / n{form.As("Value at zero")},
                    (n * xy - sx * sy) * (n * xy - sx * sy) / nullif((n * xx - sx * sx) * (n * yy - sy * sy), 0){form.As("Explained share")}
                FROM (
                    SELECT {key}count(*) AS n, sum(x) AS sx, sum(y) AS sy, sum(x * x) AS xx, sum(y * y) AS yy, sum(x * y) AS xy
                    FROM ({source}) AS q{grouping}) AS s
                """;
        var (cause, effect) = (form.Name(values, Other), form.Name(values, TaskFields.Value));
        return new($"How {effect} changes with {cause}{each}. A correlation near 1 or -1 is strong, near 0 there is none.", sql)
        {
            Order = each.Length == 0 ? string.Empty : First,
            Reads = [form.Model(values)],
        };
    }

    /// <summary>Describes the choices of a sample.</summary>
    /// <param name="form">Form.</param>
    /// <returns>The fields.</returns>
    private static FormField[] SampleFields(GuideForm form) =>
    [
        form.TableField(),
        TaskFields.WholeField(TaskFields.Count, "Number of rows", FirstSample),
        FormField.Number(Seed, "Number of the sample", FirstSeed) with
        {
            IsWhole = true,
            Minimum = 0,
            Help = "The same number returns the same rows again. Leave it empty for other rows each time.",
            IsVisible = _ => form.Source.Flavor is SqlFlavor.Native,
        },
    ];

    /// <summary>Writes a sample.</summary>
    /// <param name="form">Form.</param>
    /// <param name="values">Values.</param>
    /// <returns>The query.</returns>
    private static GuideScript Sample(GuideForm form, FormValues values)
    {
        var table = form.Model(values);
        var count = TaskFields.Whole(values, TaskFields.Count);
        var from = form.From(values);

        // ReactiveDB cannot repeat every name of a table here, such as "Paid as deposit".
        var columns = new PlainRows(form, table).IsRenamed ? SqlList.Join(table.Columns, column => form.Read(column.Name)) : "*";
        var seed = values.Number(Seed) is { } number ? $", {SqlParts.Whole((long)number)}" : string.Empty;
        var (sql, order) = form.Source.Flavor switch
        {
            SqlFlavor.Native => ($"SELECT {columns} FROM {from} USING SAMPLE {SqlParts.Whole(count)} ROWS (reservoir{seed})", string.Empty),
            SqlFlavor.SqlServer => ($"SELECT TOP ({SqlParts.Whole(count)}) * FROM {from}", "ORDER BY NEWID()"),
            SqlFlavor.MySql => ($"SELECT * FROM {from}", $"ORDER BY rand(){form.Parts.Limit(count)}"),
            _ => ($"SELECT * FROM {from}", $"ORDER BY random(){form.Parts.Limit(count)}"),
        };
        return new($"{count:N0} random rows of {table.Item.Name}.", sql) { Order = order, Reads = [table], CanBeView = form.Source.Flavor is not SqlFlavor.SqlServer };
    }
}
