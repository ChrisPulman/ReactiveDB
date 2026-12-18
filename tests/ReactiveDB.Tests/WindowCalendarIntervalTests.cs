// Copyright (c) 2019-2026 Chris Pulman and contributors. All rights reserved.
// Chris Pulman and contributors licenses this file to you under the MIT license.
// See the LICENSE file in the project root for full license information.

namespace ReactiveDB.Tests;

/// <summary>Calendar RANGE frames preserve month boundaries, peers and null ordering.</summary>
public sealed class WindowCalendarIntervalTests
{
    /// <summary>Output label for peer counts.</summary>
    private const string PeerColumn = "peers";

    /// <summary>Output label for following counts.</summary>
    private const string AfterColumn = "after_count";

    /// <summary>Checks month-end clipping and inclusive bounds in either ordering direction.</summary>
    /// <param name="direction">Ordering direction.</param>
    /// <returns>Test operation.</returns>
    [Test]
    [Arguments("ASC")]
    [Arguments("DESC")]
    public async Task MonthEnds(string direction)
    {
        var sql = $"SELECT id, COUNT(*) OVER (ORDER BY d {direction} RANGE BETWEEN INTERVAL 1 MONTH PRECEDING AND INTERVAL '1 month' FOLLOWING) AS n"
            + " FROM (VALUES (1, DATE '2024-01-31'), (2, DATE '2024-02-29'), (3, DATE '2024-02-29'), (4, DATE '2024-03-31')) t(id,d) ORDER BY id";
        long[] expected = [3, 3, 3, 3];
        var rows = await new Database().Current.QuerySql(sql, CancellationToken.None).ToArrayAsync();
        await Assert.That(rows.Length).IsEqualTo(expected.Length);
        for (var index = 0; index < rows.Length; index++)
        {
            await Assert.That(rows[index]["n"]).IsEqualTo(expected[index]);
        }
    }

    /// <summary>Descending PRECEDING reverses calendar direction for a one-sided frame.</summary>
    /// <returns>Test operation.</returns>
    [Test]
    public async Task DescendingPreceding()
    {
        const string sql = "SELECT id, COUNT(*) OVER (ORDER BY d DESC RANGE INTERVAL 1 MONTH PRECEDING) AS n"
            + " FROM (VALUES (1, DATE '2024-01-31'), (2, DATE '2024-02-29'), (3, DATE '2024-02-29'), (4, DATE '2024-03-31')) t(id,d) ORDER BY id";
        long[] expected = [3, 2, 2, 1];
        var rows = await new Database().Current.QuerySql(sql, CancellationToken.None).ToArrayAsync();
        for (var index = 0; index < rows.Length; index++)
        {
            await Assert.That(rows[index]["n"]).IsEqualTo(expected[index]);
        }
    }

    /// <summary>Checks sub-day offsets and all exclusion modes with duplicate timestamps.</summary>
    /// <param name="exclusion">Exclusion syntax.</param>
    /// <param name="middle">Expected count at each middle peer.</param>
    /// <returns>Test operation.</returns>
    [Test]
    [Arguments("NO OTHERS", 4L)]
    [Arguments("CURRENT ROW", 3L)]
    [Arguments("GROUP", 2L)]
    [Arguments("TIES", 3L)]
    public async Task TimestampPeers(string exclusion, long middle)
    {
        var sql = $"SELECT id, COUNT(*) OVER (ORDER BY d RANGE BETWEEN INTERVAL '1 hour' PRECEDING AND INTERVAL '1' HOUR FOLLOWING EXCLUDE {exclusion}) AS n"
            + " FROM (VALUES (1, TIMESTAMP '2024-02-29 11:00:00'), (2, TIMESTAMP '2024-02-29 12:00:00'),"
            + " (3, TIMESTAMP '2024-02-29 12:00:00'), (4, TIMESTAMP '2024-02-29 13:00:00')) t(id,d) ORDER BY id";
        var rows = await new Database().Current.QuerySql(sql, CancellationToken.None).ToArrayAsync();
        await Assert.That(rows[1]["n"]).IsEqualTo(middle);
        await Assert.That(rows[2]["n"]).IsEqualTo(middle);
    }

    /// <summary>Null keys form their own peers and never enter a non-null finite frame.</summary>
    /// <param name="ordering">Direction and null placement.</param>
    /// <returns>Test operation.</returns>
    [Test]
    [Arguments("ASC NULLS FIRST")]
    [Arguments("ASC NULLS LAST")]
    [Arguments("DESC NULLS FIRST")]
    [Arguments("DESC NULLS LAST")]
    public async Task NullPeers(string ordering)
    {
        var sql = $"SELECT id, COUNT(*) OVER (ORDER BY d {ordering} RANGE BETWEEN INTERVAL '1 day' PRECEDING AND INTERVAL '1 day' FOLLOWING) AS n"
            + " FROM (VALUES (1, NULL), (2, DATE '2024-01-01'), (3, NULL), (4, DATE '2024-01-02'), (5, DATE '2024-01-04')) t(id,d) ORDER BY id";
        long[] expected = [2, 2, 2, 2, 1];
        var rows = await new Database().Current.QuerySql(sql, CancellationToken.None).ToArrayAsync();
        for (var index = 0; index < rows.Length; index++)
        {
            await Assert.That(rows[index]["n"]).IsEqualTo(expected[index]);
        }
    }

    /// <summary>Shorthand, zero intervals and mixed calendar units use inclusive date arithmetic.</summary>
    /// <returns>Test operation.</returns>
    [Test]
    public async Task ShorthandAndZero()
    {
        const string sql = "SELECT id, COUNT(*) OVER (ORDER BY d RANGE INTERVAL 0 DAYS PRECEDING) AS peers,"
            + " COUNT(*) OVER (ORDER BY d RANGE INTERVAL '1 month 1 day' PRECEDING) AS n"
            + " FROM (VALUES (1, DATE '2024-01-31'), (2, DATE '2024-03-01'), (3, DATE '2024-03-01')) t(id,d) ORDER BY id";
        var rows = await new Database().Current.QuerySql(sql, CancellationToken.None).ToArrayAsync();
        const long threeRows = 3;
        const long twoPeers = 2;
        await Assert.That(rows[1]["n"]).IsEqualTo(threeRows);
        await Assert.That(rows[0][PeerColumn]).IsEqualTo(1L);
        await Assert.That(rows[1][PeerColumn]).IsEqualTo(twoPeers);
    }

    /// <summary>Checks zero following boundaries, one-sided bounds and partition resets.</summary>
    /// <returns>Test operation.</returns>
    [Test]
    public async Task OneSidedAndPartitions()
    {
        const string sql = "SELECT id, COUNT(*) OVER (PARTITION BY g ORDER BY d RANGE BETWEEN CURRENT ROW AND INTERVAL 0 DAYS FOLLOWING) AS peers,"
            + " COUNT(*) OVER (PARTITION BY g ORDER BY d RANGE BETWEEN UNBOUNDED PRECEDING AND INTERVAL 1 DAY PRECEDING) AS before_count,"
            + " COUNT(*) OVER (PARTITION BY g ORDER BY d RANGE BETWEEN INTERVAL 1 DAY FOLLOWING AND UNBOUNDED FOLLOWING) AS after_count"
            + " FROM (VALUES (1, 1, DATE '2024-01-01'), (2, 1, DATE '2024-01-02'), (3, 2, DATE '2024-01-01')) t(id,g,d) ORDER BY id";
        var rows = await new Database().Current.QuerySql(sql, CancellationToken.None).ToArrayAsync();
        await Assert.That(rows[0][PeerColumn]).IsEqualTo(1L);
        await Assert.That(rows[0]["before_count"]).IsEqualTo(0L);
        await Assert.That(rows[1]["before_count"]).IsEqualTo(1L);
        await Assert.That(rows[0][AfterColumn]).IsEqualTo(1L);
        await Assert.That(rows[1][AfterColumn]).IsEqualTo(0L);
        await Assert.That(rows[2][AfterColumn]).IsEqualTo(0L);
    }

    /// <summary>Preserves elapsed microseconds and compound interval components.</summary>
    /// <returns>Test operation.</returns>
    [Test]
    public async Task MicrosecondsAndMixedComponents()
    {
        const string sql = "SELECT id, COUNT(*) OVER (ORDER BY d RANGE BETWEEN INTERVAL 1 MICROSECOND PRECEDING AND INTERVAL 1 MICROSECOND FOLLOWING) AS n,"
            + " COUNT(*) OVER (ORDER BY d RANGE INTERVAL '1 month -1 day' PRECEDING) AS compound"
            + " FROM (VALUES (1, TIMESTAMP '2024-03-01 00:00:00'), (2, TIMESTAMP '2024-03-01 00:00:00.000001'),"
            + " (3, TIMESTAMP '2024-03-01 00:00:00.000003')) t(id,d) ORDER BY id";
        long[] expected = [2, 2, 1];
        var rows = await new Database().Current.QuerySql(sql, CancellationToken.None).ToArrayAsync();
        for (var index = 0; index < rows.Length; index++)
        {
            await Assert.That(rows[index]["n"]).IsEqualTo(expected[index]);
            await Assert.That(rows[index]["compound"]).IsEqualTo(index + 1L);
        }
    }

    /// <summary>Rejects invalid shapes, negative components and incompatible ordering domains.</summary>
    /// <param name="specification">Invalid window specification.</param>
    /// <returns>Test operation.</returns>
    [Test]
    [Arguments("ORDER BY i ROWS INTERVAL 1 DAY PRECEDING")]
    [Arguments("ORDER BY i GROUPS INTERVAL 1 DAY PRECEDING")]
    [Arguments("ORDER BY i RANGE INTERVAL NULL PRECEDING")]
    [Arguments("ORDER BY i RANGE INTERVAL (i) DAY PRECEDING")]
    [Arguments("ORDER BY i RANGE INTERVAL '-1 month' PRECEDING")]
    [Arguments("ORDER BY i RANGE INTERVAL '-1 day' PRECEDING")]
    [Arguments("ORDER BY i RANGE INTERVAL '-1 microsecond' PRECEDING")]
    [Arguments("ORDER BY i RANGE INTERVAL 'bad' PRECEDING")]
    [Arguments("ORDER BY i RANGE INTERVAL 1 DAY PRECEDING")]
    [Arguments("RANGE INTERVAL 1 DAY PRECEDING")]
    [Arguments("ORDER BY i, i RANGE INTERVAL 1 DAY PRECEDING")]
    [Arguments("ORDER BY i RANGE BETWEEN INTERVAL 1 DAY FOLLOWING AND CURRENT ROW")]
    public async Task InvalidFrames(string specification)
    {
        var sql = $"SELECT COUNT(*) OVER ({specification}) AS n FROM range(2) t(i)";
        await Assert.That(async () => await new Database().Current.QuerySql(sql, CancellationToken.None).ToArrayAsync()).Throws<FormatException>();
    }
}
