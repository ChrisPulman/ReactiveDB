// Copyright (c) 2019-2026 Chris Pulman and contributors. All rights reserved.
// Chris Pulman and contributors licenses this file to you under the MIT license.
// See the LICENSE file in the project root for full license information.

namespace ReactiveDB.Tests;

/// <summary>Verifies temporal median absolute deviation in microseconds.</summary>
public sealed class TemporalMadTests
{
    /// <summary>Preserves calendar days and rounds only the final elapsed time.</summary>
    /// <param name="sql">Aggregate query.</param>
    /// <param name="days">Whole days.</param>
    /// <param name="micros">Residual microseconds.</param>
    /// <returns>Test completion.</returns>
    [Test]
    [Arguments("SELECT mad(v) AS d FROM (VALUES (DATE '2024-02-28'), (DATE '2024-03-01'), (NULL)) t(v)", 1, 0L)]
    [Arguments("SELECT list_mad([TIME '00:00:00', TIME '23:59:59.999999']) AS d", 0, 43_200_000_000L)]
    [Arguments("SELECT list_mad([DATE '2024-01-01',TIMESTAMP '2024-01-04 00:00:00']) AS d", 1, 43_200_000_000L)]
    [Arguments("SELECT list_aggregate([TIME '12:34:56', NULL], 'mad') AS d", 0, 0L)]
    [Arguments("SELECT list_mad([TIMESTAMP '9999-01-01 00:00:00.000001', TIMESTAMP '9999-01-01 00:00:00.000003']) AS d", 0, 1L)]
    [Arguments("SELECT list_mad([DATE '0001-01-01', DATE '9999-12-31']) AS d", 1_826_029, 0L)]
    [Arguments("SELECT list_mad([TIME '00:00:00',TIME '00:00:00.000001']) AS d", 0, 1L)]
    public async Task Elapsed(string sql, int days, long micros)
    {
        var row = await new Database().Current.QuerySql(sql, CancellationToken.None).SingleAsync();
        var result = (Interval)row["d"]!;
        await Assert.That(result.Months).IsEqualTo(0);
        await Assert.That(result.Days).IsEqualTo(days);
        await Assert.That(result.Microseconds).IsEqualTo(micros);
    }

    /// <summary>Checks moving temporal frames and null-only frames.</summary>
    /// <returns>Test completion.</returns>
    [Test]
    public async Task Frames()
    {
        const string sql = "SELECT mad(v) OVER (ORDER BY i ROWS BETWEEN 1 PRECEDING AND CURRENT ROW) AS d "
            + "FROM (VALUES (1,NULL),(2,DATE '2024-01-01'),(3,DATE '2024-01-03')) t(i,v)";
        await GroupingAssertions.CheckAsync(sql, [[null], [default(Interval)], [new Interval(0, 1, 0)]]);
    }

    /// <summary>Rejects incompatible domains in either input order.</summary>
    /// <param name="values">List elements.</param>
    /// <returns>Test completion.</returns>
    [Test]
    [Arguments("1, TIME '00:00:00'")]
    [Arguments("TIME '00:00:00', 1")]
    [Arguments("DATE '2024-03-01', TIME '00:00:00'")]
    public async Task Mixed(string values)
    {
        var sql = $"SELECT list_mad([{values}])";
        await Assert.That(async () => await new Database().Current.QuerySql(sql, CancellationToken.None).SingleAsync()).Throws<FormatException>();
    }
}
