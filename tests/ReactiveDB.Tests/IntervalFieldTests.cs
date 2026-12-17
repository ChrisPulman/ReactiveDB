// Copyright (c) 2019-2026 Chris Pulman and contributors. All rights reserved.
// Chris Pulman and contributors licenses this file to you under the MIT license.
// See the LICENSE file in the project root for full license information.

namespace ReactiveDB.Tests;

/// <summary>Verifies independent interval components and truncation toward zero.</summary>
public sealed class IntervalFieldTests
{
    /// <summary>Compares named and dynamic field access with component-level truncation.</summary>
    /// <param name="unit">Field name.</param>
    /// <param name="part">Expected field.</param>
    /// <param name="months">Retained months.</param>
    /// <param name="days">Retained days.</param>
    /// <param name="micros">Retained microseconds.</param>
    /// <returns>Test completion.</returns>
    [Test]
    [Arguments("millennium", 1L, 12_000, 0, 0L)]
    [Arguments("century", 12L, 14_400, 0, 0L)]
    [Arguments("decade", 125L, 15_000, 0, 0L)]
    [Arguments("year", 1251L, 15_012, 0, 0L)]
    [Arguments("quarter", 2L, 15_015, 0, 0L)]
    [Arguments("month", 5L, 15_017, 0, 0L)]
    [Arguments("day", 24L, 15_017, 24, 0L)]
    [Arguments("hour", 27L, 15_017, 24, 97_200_000_000L)]
    [Arguments("minute", 4L, 15_017, 24, 97_440_000_000L)]
    [Arguments("second", 5L, 15_017, 24, 97_445_000_000L)]
    [Arguments("millisecond", 5678L, 15_017, 24, 97_445_678_000L)]
    [Arguments("microsecond", 5_678_901L, 15_017, 24, 97_445_678_901L)]
    public async Task Parts(string unit, long part, int months, int days, long micros)
    {
        var sql = $"SELECT date_part('{unit}', v) AS p, {unit}(v) AS direct, date_trunc('{unit}', v) AS cut FROM (VALUES (INTERVAL '15017 months 24 days 27:04:05.678901')) t(v)";
        var row = await new Database().Current.QuerySql(sql, CancellationToken.None).SingleAsync();
        await Assert.That(row["p"]).IsEqualTo(part);
        await Assert.That(row["direct"]).IsEqualTo(part);
        var cut = (Interval)row["cut"]!;
        await Assert.That(cut.Months).IsEqualTo(months);
        await Assert.That(cut.Days).IsEqualTo(days);
        await Assert.That(cut.Microseconds).IsEqualTo(micros);
    }

    /// <summary>Checks aliases, fractional epoch seconds, mixed signs and direct calendar fields.</summary>
    /// <returns>Test completion.</returns>
    [Test]
    public async Task Signed()
    {
        const double seconds = 41_925_600.5;
        const int dateYear = 2024;
        const int weeks = -21;
        const long duration = -5_000_000;
        await GroupingAssertions.CheckAsync("SELECT epoch(INTERVAL '16 months 0.5 seconds'), year(NULL), year(DATE '2024-01-01')", [[seconds, null, dateYear]]);
        const string truncated = "SELECT datetrunc('weeks', INTERVAL '-22 days'), date_trunc('epoch', INTERVAL '-5.1 seconds')";
        await GroupingAssertions.CheckAsync(truncated, [[new Interval(0, weeks, 0), new Interval(0, 0, duration)]]);
        await GroupingAssertions.CheckAsync("SELECT datepart(field, INTERVAL '-1 month -1 hour') FROM (VALUES ('months'),('h')) t(field)", [[-1L], [-1L]]);
    }

    /// <summary>Rejects invalid part names, week numbers and argument counts.</summary>
    /// <param name="sql">Invalid query.</param>
    /// <returns>Test completion.</returns>
    [Test]
    [Arguments("SELECT year(1,2)")]
    [Arguments("SELECT date_part('week', INTERVAL '1 day')")]
    [Arguments("SELECT date_part('dayofweek', INTERVAL '1 day')")]
    public async Task Invalid(string sql) =>
        await Assert.That(async () => await new Database().Current.QuerySql(sql, CancellationToken.None).SingleAsync()).Throws<FormatException>();
}
