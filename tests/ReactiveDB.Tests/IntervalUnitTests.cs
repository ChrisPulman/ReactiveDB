// Copyright (c) 2019-2026 Chris Pulman and contributors. All rights reserved.
// Chris Pulman and contributors licenses this file to you under the MIT license.
// See the LICENSE file in the project root for full license information.

namespace ReactiveDB.Tests;

/// <summary>Checks keyword interval quantity expressions.</summary>
public sealed class IntervalUnitTests
{
    /// <summary>Checks calendar, elapsed, signed and quoted forms.</summary>
    /// <param name="sql">Query.</param>
    /// <param name="months">Expected months.</param>
    /// <param name="days">Expected days.</param>
    /// <param name="micros">Expected elapsed microseconds.</param>
    /// <returns>Completion.</returns>
    [Test]
    [Arguments("SELECT INTERVAL 1 DAY AS v", 0, 1, 0L)]
    [Arguments("SELECT INTERVAL '2' MONTHS AS v", 2, 0, 0L)]
    [Arguments("SELECT INTERVAL -1 WEEK AS v", 0, -7, 0L)]
    [Arguments("SELECT INTERVAL (1+1) HOUR AS v", 0, 0, 7_200_000_000L)]
    [Arguments("SELECT INTERVAL '1.5' SECOND AS v", 0, 0, 1_500_000L)]
    [Arguments("SELECT INTERVAL '1.5' DAY AS v", 0, 1, 0L)]
    [Arguments("SELECT INTERVAL +1 YEAR AS v", 12, 0, 0L)]
    [Arguments("SELECT INTERVAL '1 day' AS v", 0, 1, 0L)]
    [Arguments("SELECT INTERVAL (i+1) MINUTE AS v FROM range(2) t(i) WHERE i=1", 0, 0, 120_000_000L)]
    [Arguments("SELECT INTERVAL 1 MICROSECOND AS v", 0, 0, 1L)]
    [Arguments("SELECT INTERVAL '1.5' MILLISECOND AS v", 0, 0, 1500L)]
    [Arguments("SELECT INTERVAL (CAST(1 AS HUGEINT)) DAY AS v", 0, 1, 0L)]
    [Arguments("SELECT INTERVAL '1 day' AS v FROM range(1) t(interval)", 0, 1, 0L)]
    public async Task Units(string sql, int months, int days, long micros)
    {
        var row = await new Database().Current.QuerySql(sql, CancellationToken.None).SingleAsync();
        await Assert.That(row["v"]).IsEqualTo(new Interval(months, days, micros));
    }

    /// <summary>Preserves null quantities and a source column named interval.</summary>
    /// <returns>Completion.</returns>
    [Test]
    public async Task NullAndColumn()
    {
        await GroupingAssertions.CheckAsync("SELECT INTERVAL NULL SECOND", [[null]]);
        await GroupingAssertions.CheckAsync("SELECT interval AS v FROM range(1) t(interval)", [[0L]]);
        await GroupingAssertions.CheckAsync("SELECT interval + 1 AS v FROM range(1) t(interval)", [[1L]]);
    }

    /// <summary>Rejects unknown units and out-of-range components.</summary>
    /// <returns>Completion.</returns>
    [Test]
    public async Task Invalid()
    {
        foreach (var sql in new[] { "SELECT INTERVAL 1", "SELECT INTERVAL 1 UNKNOWN", "SELECT INTERVAL 'bad'", "SELECT INTERVAL (1+) DAY" })
        {
            await Assert.That(async () => await new Database().Current.QuerySql(sql, CancellationToken.None).SingleAsync()).Throws<FormatException>();
        }

        foreach (var sql in new[] { "SELECT INTERVAL 2147483648 DAY", "SELECT INTERVAL 9223372036854775807 HOUR" })
        {
            await Assert.That(async () => await new Database().Current.QuerySql(sql, CancellationToken.None).SingleAsync()).Throws<OverflowException>();
        }
    }
}
