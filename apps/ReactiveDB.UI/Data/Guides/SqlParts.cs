// Copyright (c) 2019-2026 Chris Pulman and contributors. All rights reserved.
// Chris Pulman and contributors licenses this file to you under the MIT license.
// See the LICENSE file in the project root for full license information.

using System.Globalization;
using ReactiveDB.UI.Data.Schema;

namespace ReactiveDB.UI.Data.Guides;

/// <summary>Writes the expressions that differ between sources.</summary>
/// <param name="flavor">Language of the source.</param>
/// <param name="dialect">SQL writer of the source.</param>
internal sealed class SqlParts(SqlFlavor flavor, ISqlDialect dialect)
{
    /// <summary>Characters of a year.</summary>
    private const int YearLength = 4;

    /// <summary>Characters of a year and a month.</summary>
    private const int MonthLength = 7;

    /// <summary>Characters of a date.</summary>
    private const int DayLength = 10;

    /// <summary>Characters of a date with hours and minutes.</summary>
    private const int HourLength = 16;

    /// <summary>Gets the language of the source.</summary>
    internal SqlFlavor Flavor { get; } = flavor;

    /// <summary>Gets the SQL writer of the source.</summary>
    internal ISqlDialect Dialect { get; } = dialect;

    /// <summary>Gets the function that makes text shorter or longer, given a start and a length.</summary>
    internal string Substring => Flavor is SqlFlavor.SqlServer or SqlFlavor.MySql ? "SUBSTRING" : "substr";

    /// <summary>Formats a whole number.</summary>
    /// <param name="value">Number.</param>
    /// <returns>The SQL literal.</returns>
    [System.Runtime.CompilerServices.MethodImpl(System.Runtime.CompilerServices.MethodImplOptions.AggressiveInlining)]
    internal static string Whole(long value) => value.ToString(CultureInfo.InvariantCulture);

    /// <summary>Formats a number.</summary>
    /// <param name="value">Number.</param>
    /// <returns>The SQL literal.</returns>
    [System.Runtime.CompilerServices.MethodImpl(System.Runtime.CompilerServices.MethodImplOptions.AggressiveInlining)]
    internal static string Number(decimal value) => value.ToString(CultureInfo.InvariantCulture);

    /// <summary>Names a period as the functions of ReactiveDB and PostgreSQL do.</summary>
    /// <param name="period">Period that does not repeat.</param>
    /// <returns>The unit.</returns>
    /// <exception cref="ArgumentOutOfRangeException">The period is not a part of the calendar.</exception>
    internal static string Unit(DatePeriod period) => period switch
    {
        DatePeriod.Year => "year",
        DatePeriod.Quarter => "quarter",
        DatePeriod.Month => "month",
        DatePeriod.Week => "week",
        DatePeriod.Day => "day",
        DatePeriod.Hour => "hour",
        _ => throw new ArgumentOutOfRangeException(nameof(period)),
    };

    /// <summary>Writes a group key. Every source but SQL Server accepts the position of the column.</summary>
    /// <param name="position">Position in the answer, starting with 1.</param>
    /// <param name="expression">SQL expression of the column.</param>
    /// <returns>The group key.</returns>
    [System.Runtime.CompilerServices.MethodImpl(System.Runtime.CompilerServices.MethodImplOptions.AggressiveInlining)]
    internal string Group(int position, string expression) => Flavor is SqlFlavor.SqlServer ? expression : Whole(position);

    /// <summary>Writes the whole part of a number that is not negative.</summary>
    /// <param name="value">SQL expression.</param>
    /// <returns>The SQL expression with a whole number.</returns>
    internal string Truncate(string value) => Flavor switch
    {
        SqlFlavor.Sqlite => $"CAST({value} AS INTEGER)",
        SqlFlavor.MySql => $"CAST(floor({value}) AS SIGNED)",
        SqlFlavor.SqlServer => $"CAST(floor({value}) AS bigint)",
        _ => $"CAST(floor({value}) AS BIGINT)",
    };

    /// <summary>Writes the text of a period, without the parts that are the same in every period.</summary>
    /// <param name="value">SQL expression with a date.</param>
    /// <param name="period">Period.</param>
    /// <returns>The SQL expression.</returns>
    internal string PeriodText(string value, DatePeriod period)
    {
        var length = period switch
        {
            DatePeriod.Year => YearLength,
            DatePeriod.Quarter or DatePeriod.Month => MonthLength,
            DatePeriod.Week or DatePeriod.Day => DayLength,
            DatePeriod.Hour => HourLength,
            _ => 0,
        };
        var text = Text(Period(value, period));
        return length == 0 ? text : $"{Substring}({text}, 1, {Whole(length)})";
    }

    /// <summary>Writes the name of a table within a statement.</summary>
    /// <param name="name">Name chosen by the writer.</param>
    /// <returns>The SQL name.</returns>
    [System.Runtime.CompilerServices.MethodImpl(System.Runtime.CompilerServices.MethodImplOptions.AggressiveInlining)]
    internal string Alias(string name) => Flavor is SqlFlavor.Native ? name : Dialect.Column(name);

    /// <summary>Writes a column of a named table.</summary>
    /// <param name="table">Name of the table within the statement.</param>
    /// <param name="column">Exact column name, which must be a plain word for ReactiveDB.</param>
    /// <returns>The SQL expression.</returns>
    [System.Runtime.CompilerServices.MethodImpl(System.Runtime.CompilerServices.MethodImplOptions.AggressiveInlining)]
    internal string Member(string table, string column) => Flavor is SqlFlavor.Native ? $"{table}.{column}" : $"{Alias(table)}.{Dialect.Column(column)}";

    /// <summary>Writes the text of a value.</summary>
    /// <param name="value">SQL expression.</param>
    /// <returns>The SQL expression.</returns>
    internal string Text(string value) => Flavor switch
    {
        SqlFlavor.MySql => $"CAST({value} AS CHAR)",
        SqlFlavor.Sqlite or SqlFlavor.PostgreSql => $"CAST({value} AS TEXT)",
        SqlFlavor.SqlServer => $"CAST({value} AS nvarchar(4000))",
        _ => $"CAST({value} AS VARCHAR)",
    };

    /// <summary>Writes one text after another.</summary>
    /// <param name="values">SQL expressions with text.</param>
    /// <returns>The SQL expression.</returns>
    internal string Concat(params ReadOnlySpan<string> values) => Flavor is SqlFlavor.MySql or SqlFlavor.SqlServer
        ? $"CONCAT({string.Join(SqlList.Comma, values!)})"
        : string.Join(" || ", values!);

    /// <summary>Writes the start of the period that contains a date, or the number of a repeating period.</summary>
    /// <param name="value">SQL expression with a date.</param>
    /// <param name="period">Period.</param>
    /// <returns>The SQL expression.</returns>
    internal string Period(string value, DatePeriod period) => period switch
    {
        DatePeriod.None => value,
        DatePeriod.MonthOfYear => Repeating(value, "month", "%m"),
        DatePeriod.HourOfDay => Repeating(value, "hour", "%H"),
        DatePeriod.DayOfWeek => Weekday(value),
        _ => Flavor switch
        {
            SqlFlavor.Sqlite => SqlitePeriod(value, period),
            SqlFlavor.PostgreSql => PostgreSqlPeriod(value, period),
            SqlFlavor.MySql => MySqlPeriod(value, period),
            SqlFlavor.SqlServer => SqlServerPeriod(value, period),
            _ => $"date_trunc('{Unit(period)}', {value})",
        },
    };

    /// <summary>Writes a total.</summary>
    /// <param name="total">Kind.</param>
    /// <param name="value">SQL expression of each row, which a number of rows does not need.</param>
    /// <returns>The SQL expression.</returns>
    /// <exception cref="ArgumentOutOfRangeException">The kind is not a total.</exception>
    internal string Total(TotalKind total, string value) => total switch
    {
        TotalKind.Rows => "count(*)",
        TotalKind.Distinct => $"count(DISTINCT {value})",
        TotalKind.Sum => $"sum({value})",
        TotalKind.Average when Flavor is SqlFlavor.SqlServer => $"avg(1.0 * {value})",
        TotalKind.Average => $"avg({value})",
        TotalKind.Minimum => $"min({value})",
        TotalKind.Maximum => $"max({value})",
        _ => throw new ArgumentOutOfRangeException(nameof(total)),
    };

    /// <summary>Writes a calculation.</summary>
    /// <param name="kind">Calculation.</param>
    /// <param name="left">First SQL expression.</param>
    /// <param name="right">Second SQL expression.</param>
    /// <returns>The SQL expression.</returns>
    /// <exception cref="ArgumentOutOfRangeException">The calculation is not known.</exception>
    internal string Calculate(CalculationKind kind, string left, string right) => kind switch
    {
        CalculationKind.Multiply => $"{left} * {right}",
        CalculationKind.Divide => Ratio(left, right),
        CalculationKind.Add => $"{left} + {right}",
        CalculationKind.Subtract => $"{left} - {right}",
        CalculationKind.Percent => $"100.0 * {left} / nullif({right}, 0)",
        CalculationKind.Join => Concat($"coalesce({Text(left)}, '')", "' '", $"coalesce({Text(right)}, '')"),
        CalculationKind.Days => Days(left, right),
        _ => throw new ArgumentOutOfRangeException(nameof(kind)),
    };

    /// <summary>Divides two numbers with decimals. A division by zero gives no value.</summary>
    /// <param name="left">Dividend.</param>
    /// <param name="right">Divisor.</param>
    /// <returns>The SQL expression.</returns>
    [System.Runtime.CompilerServices.MethodImpl(System.Runtime.CompilerServices.MethodImplOptions.AggressiveInlining)]
    internal string Ratio(string left, string right) => $"{(Flavor is SqlFlavor.Native or SqlFlavor.MySql ? string.Empty : "1.0 * ")}{left} / nullif({right}, 0)";

    /// <summary>Counts the days between two dates.</summary>
    /// <param name="from">Earlier date.</param>
    /// <param name="to">Later date.</param>
    /// <returns>The SQL expression.</returns>
    internal string Days(string from, string to) => Flavor switch
    {
        SqlFlavor.Sqlite => $"CAST(julianday(date({to})) - julianday(date({from})) AS INTEGER)",
        SqlFlavor.PostgreSql => $"CAST({to} AS date) - CAST({from} AS date)",
        SqlFlavor.MySql => $"DATEDIFF({to}, {from})",
        SqlFlavor.SqlServer => $"DATEDIFF(day, {from}, {to})",
        _ => $"date_diff('day', {from}, {to})",
    };

    /// <summary>Writes a sort key with the largest values first and missing values last.</summary>
    /// <param name="key">SQL expression or position.</param>
    /// <returns>The sort key.</returns>
    [System.Runtime.CompilerServices.MethodImpl(System.Runtime.CompilerServices.MethodImplOptions.AggressiveInlining)]
    internal string Descending(string key) => Flavor is SqlFlavor.MySql or SqlFlavor.SqlServer ? $"{key} DESC" : $"{key} DESC NULLS LAST";

    /// <summary>Starts a query that returns a limited number of rows.</summary>
    /// <param name="limit">Rows, or zero for all.</param>
    /// <returns>Text after SELECT, ending with a space unless it is empty.</returns>
    [System.Runtime.CompilerServices.MethodImpl(System.Runtime.CompilerServices.MethodImplOptions.AggressiveInlining)]
    internal string Top(int limit) => limit != 0 && Flavor is SqlFlavor.SqlServer ? $"TOP ({Whole(limit)}) " : string.Empty;

    /// <summary>Ends a query that returns a limited number of rows.</summary>
    /// <param name="limit">Rows, or zero for all.</param>
    /// <returns>Text after the sort keys, starting with a new line unless it is empty.</returns>
    [System.Runtime.CompilerServices.MethodImpl(System.Runtime.CompilerServices.MethodImplOptions.AggressiveInlining)]
    internal string Limit(int limit) => limit != 0 && Flavor is not SqlFlavor.SqlServer ? $"\nLIMIT {Whole(limit)}" : string.Empty;

    /// <summary>Writes the start of a period for SQLite, which stores dates as text.</summary>
    /// <param name="value">SQL expression with a date.</param>
    /// <param name="period">Period.</param>
    /// <returns>The SQL expression.</returns>
    private static string SqlitePeriod(string value, DatePeriod period) => period switch
    {
        DatePeriod.Year => $"strftime('%Y-01-01', {value})",
        DatePeriod.Quarter => $"strftime('%Y-', {value}) || printf('%02d-01', (CAST(strftime('%m', {value}) AS INTEGER) - 1) / 3 * 3 + 1)",
        DatePeriod.Month => $"strftime('%Y-%m-01', {value})",
        DatePeriod.Week => $"date({value}, 'weekday 0', '-6 days')",
        DatePeriod.Hour => $"strftime('%Y-%m-%d %H:00:00', {value})",
        _ => $"date({value})",
    };

    /// <summary>Writes the start of a period for PostgreSQL.</summary>
    /// <param name="value">SQL expression with a date.</param>
    /// <param name="period">Period.</param>
    /// <returns>The SQL expression.</returns>
    private static string PostgreSqlPeriod(string value, DatePeriod period)
    {
        var start = $"date_trunc('{Unit(period)}', {value})";
        return period is DatePeriod.Hour ? start : $"CAST({start} AS date)";
    }

    /// <summary>Writes the start of a period for MySQL and MariaDB.</summary>
    /// <param name="value">SQL expression with a date.</param>
    /// <param name="period">Period.</param>
    /// <returns>The SQL expression.</returns>
    private static string MySqlPeriod(string value, DatePeriod period) => period switch
    {
        DatePeriod.Year => $"MAKEDATE(YEAR({value}), 1)",
        DatePeriod.Quarter => $"MAKEDATE(YEAR({value}), 1) + INTERVAL (QUARTER({value}) - 1) QUARTER",
        DatePeriod.Month => $"CAST(DATE_FORMAT({value}, '%Y-%m-01') AS DATE)",
        DatePeriod.Week => $"SUBDATE(DATE({value}), WEEKDAY({value}))",
        DatePeriod.Hour => $"CAST(DATE_FORMAT({value}, '%Y-%m-%d %H:00:00') AS DATETIME)",
        _ => $"DATE({value})",
    };

    /// <summary>Writes the start of a period for SQL Server versions without DATETRUNC.</summary>
    /// <param name="value">SQL expression with a date.</param>
    /// <param name="period">Period.</param>
    /// <returns>The SQL expression.</returns>
    private static string SqlServerPeriod(string value, DatePeriod period) => period switch
    {
        DatePeriod.Year => $"DATEFROMPARTS(YEAR({value}), 1, 1)",
        DatePeriod.Quarter => $"DATEFROMPARTS(YEAR({value}), (DATEPART(quarter, {value}) - 1) * 3 + 1, 1)",
        DatePeriod.Month => $"DATEFROMPARTS(YEAR({value}), MONTH({value}), 1)",
        DatePeriod.Week => $"DATEADD(day, -(DATEDIFF(day, '19000101', {value}) % 7), CAST({value} AS date))",
        DatePeriod.Hour => $"DATEADD(hour, DATEPART(hour, {value}), CAST(CAST({value} AS date) AS datetime2(0)))",
        _ => $"CAST({value} AS date)",
    };

    /// <summary>Writes the number of a repeating period.</summary>
    /// <param name="value">SQL expression with a date.</param>
    /// <param name="unit">Unit in the functions of servers.</param>
    /// <param name="format">Format of SQLite.</param>
    /// <returns>The SQL expression.</returns>
    private string Repeating(string value, string unit, string format) => Flavor switch
    {
        SqlFlavor.Sqlite => $"CAST(strftime('{format}', {value}) AS INTEGER)",
        SqlFlavor.PostgreSql => $"CAST(EXTRACT({unit} FROM {value}) AS integer)",
        SqlFlavor.SqlServer => $"DATEPART({unit}, {value})",
        _ => $"{unit}({value})",
    };

    /// <summary>Writes the weekday from 1 for Monday to 7 for Sunday.</summary>
    /// <param name="value">SQL expression with a date.</param>
    /// <returns>The SQL expression.</returns>
    private string Weekday(string value) => Flavor switch
    {
        SqlFlavor.Sqlite => $"(CAST(strftime('%w', {value}) AS INTEGER) + 6) % 7 + 1",
        SqlFlavor.PostgreSql => $"CAST(EXTRACT(isodow FROM {value}) AS integer)",
        SqlFlavor.MySql => $"WEEKDAY({value}) + 1",
        SqlFlavor.SqlServer => $"DATEDIFF(day, '19000101', {value}) % 7 + 1",
        _ => $"isodow({value})",
    };
}
