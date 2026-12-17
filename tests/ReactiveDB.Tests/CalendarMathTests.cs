// Copyright (c) 2019-2026 Chris Pulman and contributors. All rights reserved.
// Chris Pulman and contributors licenses this file to you under the MIT license.
// See the LICENSE file in the project root for full license information.

namespace ReactiveDB.Tests;

/// <summary>Exercises calendar-aware arithmetic through SQL expressions.</summary>
public sealed class CalendarMathTests
{
    /// <summary>One hour in microseconds.</summary>
    private const long MicrosPerHour = 3_600_000_000;

    /// <summary>Checks month ends, direction, mixed components and clock rollover.</summary>
    /// <param name="expression">Temporal arithmetic.</param>
    /// <param name="expected">Invariant temporal representation.</param>
    /// <returns>Test completion.</returns>
    [Test]
    [Arguments("DATE '2024-01-31' + INTERVAL '1 month'", "2024-02-29 00:00:00")]
    [Arguments("INTERVAL '1 month' + DATE '2023-01-31'", "2023-02-28 00:00:00")]
    [Arguments("DATE '2024-03-31' - INTERVAL '1 month'", "2024-02-29 00:00:00")]
    [Arguments("TIMESTAMP '2024-01-31 23:00:00' + INTERVAL '1 month 1 day 2 hours'", "2024-03-02 01:00:00")]
    [Arguments("INTERVAL '1 day' + TIMESTAMP '2024-02-28 12:00:00'", "2024-02-29 12:00:00")]
    [Arguments("TIMESTAMP '2024-03-01 00:00:00' - INTERVAL '1 hour'", "2024-02-29 23:00:00")]
    [Arguments("TIME '23:30:00' + INTERVAL '2 hours'", "01:30:00")]
    [Arguments("INTERVAL '2 hours' + TIME '23:30:00'", "01:30:00")]
    [Arguments("TIME '00:30:00' - INTERVAL '2 hours'", "22:30:00")]
    [Arguments("TIME '12:00:00' + INTERVAL '1 month 1 day'", "12:00:00")]
    [Arguments("DATE '2024-02-28' + 1", "2024-02-29")]
    [Arguments("DATE '2024-02-28' + 1::HUGEINT", "2024-02-29")]
    [Arguments("1 + DATE '2024-02-28'", "2024-02-29")]
    [Arguments("DATE '2024-03-01' - 1", "2024-02-29")]
    public async Task TemporalResults(string expression, string expected)
    {
        var row = await new Database().Current.QuerySql($"SELECT ({expression})::VARCHAR AS value", CancellationToken.None).SingleAsync();
        await Assert.That(row["value"]).IsEqualTo(expected);
    }

    /// <summary>Combines independent interval components and computes signed differences.</summary>
    /// <returns>Test completion.</returns>
    [Test]
    public async Task IntervalComponents()
    {
        const string sql = "SELECT INTERVAL '2 months 3 days 4 hours' + INTERVAL '1 month 1 day 1 hour' AS added, "
            + "INTERVAL '2 months 3 days 4 hours' - INTERVAL '1 month 1 day 1 hour' AS subtracted, "
            + "TIMESTAMP '2024-03-03 01:00:00' - TIMESTAMP '2024-03-01 00:00:00' AS duration, "
            + "TIME '01:00:00' - TIME '02:00:00' AS clock";
        var row = await new Database().Current.QuerySql(sql, CancellationToken.None).SingleAsync();
        var added = (Interval)row["added"]!;
        var subtracted = (Interval)row["subtracted"]!;
        var duration = (Interval)row["duration"]!;
        var clock = (Interval)row["clock"]!;
        const int three = 3;
        const int four = 4;
        const int two = 2;
        const int five = 5;
        await Assert.That(added.Months).IsEqualTo(three);
        await Assert.That(added.Days).IsEqualTo(four);
        await Assert.That(added.Microseconds).IsEqualTo(five * MicrosPerHour);
        await Assert.That(subtracted.Months).IsEqualTo(1);
        await Assert.That(subtracted.Days).IsEqualTo(two);
        await Assert.That(subtracted.Microseconds).IsEqualTo(three * MicrosPerHour);
        await Assert.That(duration.Days).IsEqualTo(two);
        await Assert.That(duration.Microseconds).IsEqualTo(MicrosPerHour);
        await Assert.That(clock.Microseconds).IsEqualTo(-MicrosPerHour);
    }

    /// <summary>Subtracts dates as an integer number of days and mixed date/timestamp as an interval.</summary>
    /// <returns>Test completion.</returns>
    [Test]
    public async Task DateDifferences()
    {
        const string sql = "SELECT DATE '2024-03-01' - DATE '2024-02-28' AS days, "
            + "DATE '2024-03-01' - TIMESTAMP '2024-02-28 12:00:00' AS elapsed, "
            + "TIMESTAMP '2024-02-28 12:00:00' - DATE '2024-03-01' AS reverse";
        var row = await new Database().Current.QuerySql(sql, CancellationToken.None).SingleAsync();
        const int two = 2;
        const int twelve = 12;
        await Assert.That(row["days"]).IsEqualTo(two);
        await Assert.That((Interval)row["elapsed"]!).IsEqualTo(new(0, 1, twelve * MicrosPerHour));
        await Assert.That((Interval)row["reverse"]!).IsEqualTo(new(0, -1, -twelve * MicrosPerHour));
    }

    /// <summary>Propagates nulls through temporal arithmetic.</summary>
    /// <returns>Test completion.</returns>
    [Test]
    public async Task NullOperands()
    {
        const string sql = "SELECT DATE '2024-01-01' + NULL AS a, NULL + INTERVAL '1 day' AS b";
        await GroupingAssertions.CheckAsync(sql, [[null, null]]);
    }

    /// <summary>Rejects unsupported operators and incompatible temporal operands.</summary>
    /// <param name="expression">Invalid arithmetic.</param>
    /// <returns>Test completion.</returns>
    [Test]
    [Arguments("DATE '2024-01-01' + DATE '2024-01-02'")]
    [Arguments("DATE '2024-01-01' * 2")]
    [Arguments("INTERVAL '1 day' - DATE '2024-01-01'")]
    [Arguments("INTERVAL '1 day' + 2")]
    [Arguments("TIME '01:00:00' - DATE '2024-01-01'")]
    [Arguments("1 - DATE '2024-01-01'")]
    [Arguments("DATE '2024-01-01' + 1.5")]
    public async Task InvalidOperands(string expression)
    {
        var sql = $"SELECT {expression} AS value";
        await Assert.That(async () => await new Database().Current.QuerySql(sql, CancellationToken.None).ToArrayAsync()).Throws<FormatException>();
    }
}
