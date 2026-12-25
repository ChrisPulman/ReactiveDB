// Copyright (c) 2019-2026 Chris Pulman and contributors. All rights reserved.
// Chris Pulman and contributors licenses this file to you under the MIT license.
// See the LICENSE file in the project root for full license information.

using ReactiveDB.UI.Data.Guides;
using ReactiveDB.UI.Data.Schema;
using ReactiveDB.UI.Shell;

namespace ReactiveDB.UI.Features.Guides.Tasks;

/// <summary>Tasks with dates and moments.</summary>
internal static class DateTasks
{
    /// <summary>Value name of the length of a time slot.</summary>
    private const string Slot = "slot";

    /// <summary>Value name of the second table.</summary>
    private const string Other = "other";

    /// <summary>Value name of the moment in the second table.</summary>
    private const string OtherTime = "otherTime";

    /// <summary>Value name of the column that both tables share.</summary>
    private const string Match = "match";

    /// <summary>Value name of its partner in the second table.</summary>
    private const string OtherMatch = "otherMatch";

    /// <summary>Value name of the columns taken from the second table.</summary>
    private const string Taken = "taken";

    /// <summary>Minutes of an hour.</summary>
    private const int Hour = 60;

    /// <summary>Seconds of a minute.</summary>
    private const int Minute = 60;

    /// <summary>Lengths of time slots in minutes.</summary>
    private static readonly int[] Slots = [15, 5, 10, 30, Hour, 2 * Hour, 6 * Hour, 12 * Hour, 1];

    /// <summary>Gets the tasks.</summary>
    internal static IReadOnlyList<GuideTask> All { get; } =
    [
        new("fill-dates", "Totals with every date", "Shows each day, week or month, also those without any rows, so that charts have no hidden gaps.", GuideTopic.Dates, FillFields, Fill)
            { Words = "missing dates calendar generate_series gaps zero" },
        new("time-slots", "Totals for short time slots", "Combines measurements into slots of some minutes or hours.", GuideTopic.Dates, SlotFields, Slice)
            { Words = "time bucket interval downsample minutes" },
        new("nearest-time", "Join by the nearest time", "Adds the latest earlier value of another table, such as the price at a sale.", GuideTopic.Dates, NearestFields, Nearest)
            { Words = "asof join as of latest price time series", Flavors = SqlFlavor.Native | SqlFlavor.PostgreSql | SqlFlavor.SqlServer },
    ];

    /// <summary>Describes the choices of a complete calendar.</summary>
    /// <param name="form">Form.</param>
    /// <returns>The fields.</returns>
    private static FormField[] FillFields(GuideForm form) =>
    [
        form.TableField(ColumnUse.Date),
        form.ColumnField(TaskFields.Order, "Date", ColumnUse.Date),
        TaskFields.PeriodField(TaskFields.Period),
        TaskFields.TotalField(true),
        form.ColumnField(TaskFields.Value, "Of", ColumnUse.Number) with { IsVisible = TaskFields.NeedsValue },
    ];

    /// <summary>Writes a complete calendar.</summary>
    /// <param name="form">Form.</param>
    /// <param name="values">Values.</param>
    /// <returns>The query.</returns>
    private static GuideScript Fill(GuideForm form, FormValues values)
    {
        var period = values.Choice<DatePeriod>(TaskFields.Period);
        var date = form.Value(values, TaskFields.Order);
        var start = form.Parts.Period(date, period);
        var total = values.Choice<TotalKind>(TaskFields.Total);
        var value = form.Parts.Total(total, total is TotalKind.Rows ? string.Empty : form.Value(values, TaskFields.Value));
        var name = TaskFields.TotalName(form, values);
        var found = $"SELECT {start} AS period, {value} AS total FROM {form.From(values)} WHERE {date} IS NOT NULL GROUP BY {form.Parts.Group(1, start)}";
        var answer = total is TotalKind.Rows or TotalKind.Sum ? "coalesce(found.total, 0)" : "found.total";
        var isRecursive = form.Source.Flavor is not (SqlFlavor.Native or SqlFlavor.PostgreSql);
        var sql = $"""
            WITH {(isRecursive && form.Source.Flavor is not SqlFlavor.SqlServer ? "RECURSIVE " : string.Empty)}found AS ({found}),
            span AS (SELECT min(period) AS low, max(period) AS high FROM found),
            {Calendar(form, period)}
            SELECT spine.period{form.As(TaskFields.GroupName(form, values, TaskFields.Order, TaskFields.Period))}, {answer}{form.As(name)}
            FROM spine LEFT JOIN found ON found.period = spine.period
            """;
        return new($"{name} for each {QuestionText.Period(period)} of {form.Name(values, TaskFields.Order)}, also for those without rows.", sql)
        {
            Order = $"ORDER BY 1{(form.Source.Flavor is SqlFlavor.SqlServer ? "\nOPTION (MAXRECURSION 0)" : string.Empty)}",
            CanBeView = form.Source.Flavor is not SqlFlavor.SqlServer,
            Reads = [form.Model(values)],
        };
    }

    /// <summary>Writes the expression that lists every period.</summary>
    /// <param name="form">Form.</param>
    /// <param name="period">Period.</param>
    /// <returns>A common table expression with the name spine.</returns>
    private static string Calendar(GuideForm form, DatePeriod period)
    {
        var unit = SqlParts.Unit(period);
        return form.Source.Flavor switch
        {
            SqlFlavor.Native => $"spine AS (SELECT unnest(generate_series(low, high, INTERVAL '{Step(period)}')) AS period FROM span)",
            SqlFlavor.PostgreSql => $"spine AS (SELECT CAST(generate_series(low, high, INTERVAL '{Step(period)}') AS {(period is DatePeriod.Hour ? "timestamp" : "date")}) AS period FROM span)",
            SqlFlavor.MySql => $"spine AS (SELECT low AS period, high FROM span WHERE low IS NOT NULL UNION ALL SELECT period + INTERVAL 1 {unit}, high FROM spine WHERE period < high)",
            SqlFlavor.SqlServer => $"spine AS (SELECT low AS period, high FROM span WHERE low IS NOT NULL UNION ALL SELECT DATEADD({unit}, 1, period), high FROM spine WHERE period < high)",
            _ => $"spine AS (SELECT low AS period, high FROM span WHERE low IS NOT NULL UNION ALL SELECT {SqliteNext(period)}, high FROM spine WHERE period < high)",
        };
    }

    /// <summary>Writes the length of a period for sources whose intervals know no quarters.</summary>
    /// <param name="period">Period.</param>
    /// <returns>The text of an interval.</returns>
    [System.Runtime.CompilerServices.MethodImpl(System.Runtime.CompilerServices.MethodImplOptions.AggressiveInlining)]
    private static string Step(DatePeriod period) => period is DatePeriod.Quarter ? "3 month" : $"1 {SqlParts.Unit(period)}";

    /// <summary>Writes the period after another one for SQLite.</summary>
    /// <param name="period">Period.</param>
    /// <returns>The SQL expression.</returns>
    private static string SqliteNext(DatePeriod period) => period switch
    {
        DatePeriod.Quarter => "date(period, '+3 months')",
        DatePeriod.Week => "date(period, '+7 days')",
        DatePeriod.Hour => "datetime(period, '+1 hour')",
        _ => $"date(period, '+1 {SqlParts.Unit(period)}')",
    };

    /// <summary>Describes the choices of time slots.</summary>
    /// <param name="form">Form.</param>
    /// <returns>The fields.</returns>
    private static FormField[] SlotFields(GuideForm form) =>
    [
        form.TableField(ColumnUse.Date),
        form.ColumnField(TaskFields.Order, "Time", ColumnUse.Date),
        FormField.Choice(Slot, "Length of a slot", Array.ConvertAll(Slots, static minutes => new FormChoice(SlotText(minutes), minutes))),
        TaskFields.TotalField(true),
        form.ColumnField(TaskFields.Value, "Of", ColumnUse.Number) with { IsVisible = TaskFields.NeedsValue },
        form.ColumnField(TaskFields.Group, "For each", ColumnUse.Group, true),
    ];

    /// <summary>Describes the length of a slot.</summary>
    /// <param name="minutes">Minutes.</param>
    /// <returns>Display text.</returns>
    private static string SlotText(int minutes) => minutes switch
    {
        1 => "1 minute",
        Hour => "1 hour",
        > Hour => $"{minutes / Hour} hours",
        _ => $"{minutes} minutes",
    };

    /// <summary>Writes the totals of time slots.</summary>
    /// <param name="form">Form.</param>
    /// <param name="values">Values.</param>
    /// <returns>The query.</returns>
    private static GuideScript Slice(GuideForm form, FormValues values)
    {
        var minutes = values.Choice<int>(Slot);
        var time = form.Value(values, TaskFields.Order);
        var seconds = SqlParts.Whole(minutes * Minute);
        var start = form.Source.Flavor switch
        {
            SqlFlavor.Native => $"time_bucket(INTERVAL '{SqlParts.Whole(minutes)} minutes', {time})",
            SqlFlavor.PostgreSql => $"to_timestamp(floor(extract(epoch FROM {time}) / {seconds}) * {seconds}) AT TIME ZONE 'UTC'",
            SqlFlavor.MySql => $"{time} - INTERVAL (TIMESTAMPDIFF(SECOND, '2000-01-01', {time}) % {seconds}) SECOND",
            SqlFlavor.SqlServer => $"DATEADD(minute, DATEDIFF(minute, '20000101', {time}) / {SqlParts.Whole(minutes)} * {SqlParts.Whole(minutes)}, CAST('20000101' AS datetime2(0)))",
            _ => $"datetime(CAST(strftime('%s', {time}) AS INTEGER) / {seconds} * {seconds}, 'unixepoch')",
        };
        var total = values.Choice<TotalKind>(TaskFields.Total);
        var value = form.Parts.Total(total, total is TotalKind.Rows ? string.Empty : form.Value(values, TaskFields.Value));
        var group = GuideForm.Has(values, TaskFields.Group) ? form.Value(values, TaskFields.Group) : null;
        var name = TaskFields.TotalName(form, values);
        var sql = $"""
            SELECT {start}{form.As("Start")}{(group is null ? string.Empty : $", {group}{form.As(form.Name(values, TaskFields.Group))}")}, {value}{form.As(name)}
            FROM {form.From(values)}
            WHERE {time} IS NOT NULL
            GROUP BY {form.Parts.Group(1, start)}{(group is null ? string.Empty : $", {group}")}
            """;
        var each = group is null ? string.Empty : $" and {form.Name(values, TaskFields.Group)}";
        return new($"{name} for each {SlotText(minutes)} of {form.Name(values, TaskFields.Order)}{each}.", sql)
        {
            Order = group is null ? "ORDER BY 1" : "ORDER BY 1, 2",
            Reads = [form.Model(values)],
        };
    }

    /// <summary>Describes the choices of a join by time.</summary>
    /// <param name="form">Form.</param>
    /// <returns>The fields.</returns>
    private static FormField[] NearestFields(GuideForm form)
    {
        var table = form.TableField(ColumnUse.Date);
        return
        [
            table,
            form.ColumnField(TaskFields.Order, "Time", ColumnUse.Date),
            form.TableField(Other, "Table with the earlier values", false, table.Default as TableModel, [ColumnUse.Date]),
            form.ColumnField(OtherTime, "Time of the earlier values", ColumnUse.Date, false, Other),
            form.ColumnField(Match, "Only when this column", ColumnUse.Any, true),
            form.ColumnField(OtherMatch, "is equal to this column of the other table", ColumnUse.Any, false, Other) with { IsVisible = static values => GuideForm.Has(values, Match) },
            GuideForm.Checked(form.ColumnsField(Taken, "Columns to add", ColumnUse.Any, 0, Other), static (table, name) => !SqlList.Contains(table.RowKey, name), Other),
        ];
    }

    /// <summary>Writes a join by time. The tables are read through queries that give simple names to their columns.</summary>
    /// <param name="form">Form.</param>
    /// <param name="values">Values.</param>
    /// <returns>The query.</returns>
    private static GuideScript Nearest(GuideForm form, FormValues values)
    {
        var (table, other) = (form.Model(values), form.Model(values, Other));
        var taken = GuideForm.Selected(values, Taken);
        var isMatched = GuideForm.Has(values, Match);
        var left = new List<string>();
        var answer = new List<string>();
        for (var index = 0; index < table.Columns.Count; index++)
        {
            left.Add($"{form.Read(table.Columns[index].Name)} AS a{SqlParts.Whole(index)}");
            answer.Add($"l.a{SqlParts.Whole(index)}{form.As(table.Columns[index].Name)}");
        }

        var right = new List<string>();
        for (var index = 0; index < taken.Count; index++)
        {
            right.Add($"{form.Read(taken[index])} AS b{SqlParts.Whole(index)}");
            answer.Add($"r.b{SqlParts.Whole(index)}{form.As(GuideForm.Free(table, $"{other.Item.Name} {taken[index]}"))}");
        }

        var leftKey = isMatched ? $", {form.Value(values, Match)} AS k" : string.Empty;
        var rightKey = isMatched ? $", {form.Value(values, OtherMatch, Other)} AS k" : string.Empty;
        var leftRows = $"(SELECT {string.Join(SqlList.Comma, left)}, {form.Value(values, TaskFields.Order)} AS t{leftKey} FROM {form.From(values)}) AS l";
        var rightRows = $"SELECT {string.Join(SqlList.Comma, right)}, {form.Value(values, OtherTime, Other)} AS t{rightKey} FROM {form.From(values, Other)}";
        var join = form.Source.Flavor switch
        {
            SqlFlavor.Native => $"ASOF LEFT JOIN ({rightRows}) AS r ON {(isMatched ? "l.k = r.k AND " : string.Empty)}l.t >= r.t",
            SqlFlavor.SqlServer => $"OUTER APPLY (SELECT TOP (1) * FROM ({rightRows}) AS o WHERE {(isMatched ? "o.k = l.k AND " : string.Empty)}o.t <= l.t ORDER BY o.t DESC) AS r",
            _ => $"LEFT JOIN LATERAL (SELECT * FROM ({rightRows}) AS o WHERE {(isMatched ? "o.k = l.k AND " : string.Empty)}o.t <= l.t ORDER BY o.t DESC LIMIT 1) AS r ON true",
        };
        var condition = isMatched ? $" with the same {form.Name(values, Match)}" : string.Empty;
        var meaning = $"Every row of {table.Item.Name} with {QuestionText.List(taken)} from the latest earlier row of {other.Item.Name}{condition}.";
        return new(meaning, $"SELECT {string.Join(SqlList.Comma, answer)}\nFROM {leftRows}\n{join}") { Order = "ORDER BY l.t", Reads = [table, other] };
    }
}
