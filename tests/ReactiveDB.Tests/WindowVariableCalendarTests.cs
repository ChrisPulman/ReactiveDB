// Copyright (c) 2019-2026 Chris Pulman and contributors. All rights reserved.
// Chris Pulman and contributors licenses this file to you under the MIT license.
// See the LICENSE file in the project root for full license information.

namespace ReactiveDB.Tests;

/// <summary>Verifies frame intervals read from individual calendar rows.</summary>
public sealed class WindowVariableCalendarTests
{
    /// <summary>Expected count of 3.</summary>
    private const long Count3 = 3L;

    /// <summary>Expected row identifier of 2.</summary>
    private const int Id2 = 2;

    /// <summary>Expected count of 2.</summary>
    private const long Count2 = 2L;

    /// <summary>Expected row identifier of 3.</summary>
    private const int Id3 = 3;

    /// <summary>Expected count of 4.</summary>
    private const long Count4 = 4L;

    /// <summary>Expected row identifier of 4.</summary>
    private const int Id4 = 4;

    /// <summary>Line breaks in scalar expressions preserve the interval column name.</summary>
    /// <returns>Assertion completion.</returns>
    [Test]
    public async Task IntervalIdentifier()
    {
        var specification = "ORDER BY d RANGE interval_size +\n 1 PRECEDING";
        var bounds = SqlWindowBounds.Parse(ref specification);
        await Assert.That(bounds.LowerExpression).IsEqualTo("interval_size +\n 1");
    }

    /// <summary>One month clips at month end in both directions.</summary>
    /// <param name="direction">Key order.</param>
    /// <returns>Assertion completion.</returns>
    [Test]
    [Arguments("ASC")]
    [Arguments("DESC")]
    public async Task PerRowIntervals(string direction)
    {
        var sql = $"SELECT id, COUNT(*) OVER (ORDER BY d {direction} RANGE BETWEEN span PRECEDING AND span FOLLOWING) AS n "
            + "FROM (VALUES (1,DATE '2024-01-31',INTERVAL 1 MONTH),(2,DATE '2024-02-29',INTERVAL 0 DAY),"
            + "(3,DATE '2024-02-29',INTERVAL 31 DAY),(4,DATE '2024-03-31',INTERVAL 1 MONTH)) t(id,d,span) ORDER BY id";
        object?[][] expected = [[1, Count3], [Id2, Count2], [Id3, Count4], [Id4, Count3]];
        await GroupingAssertions.CheckAsync(sql, expected);
    }

    /// <summary>Timestamp distances include exactly equal thresholds and exclude null keys.</summary>
    /// <returns>Assertion completion.</returns>
    [Test]
    public async Task MixedIntervalEdges()
    {
        const string sql = "SELECT id, COUNT(*) OVER (ORDER BY d DESC NULLS FIRST RANGE BETWEEN interval_size PRECEDING AND INTERVAL\t1 SECOND FOLLOWING) AS n "
            + "FROM (VALUES (1,TIMESTAMP '2026-01-01 10:00:01',INTERVAL 1 SECOND),(2,TIMESTAMP '2026-01-01 10:00:02',INTERVAL 1 SECOND),"
            + "(3,NULL,INTERVAL 1 SECOND)) t(id,d,interval_size) ORDER BY id";
        object?[][] expected = [[1, Count2], [Id2, Count2], [Id3, 1L]];
        await GroupingAssertions.CheckAsync(sql, expected);
    }

    /// <summary>Invalid key and interval combinations fail before any result is delivered.</summary>
    /// <param name="value">Interval expression.</param>
    /// <returns>Assertion completion.</returns>
    [Test]
    [Arguments("INTERVAL 1 DAY")]
    [Arguments("INTERVAL '-1 day'")]
    [Arguments("2147483648")]
    public async Task InvalidDistance(string value)
    {
        var sql = $"SELECT COUNT(*) OVER (ORDER BY k RANGE span PRECEDING) AS n FROM (VALUES (1,{value})) t(k,span)";
        await Assert.That(async () => await new Database().Current.QuerySql(sql, CancellationToken.None).ToArrayAsync()).Throws<FormatException>();
    }
}
