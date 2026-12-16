// Copyright (c) 2019-2026 Chris Pulman and contributors. All rights reserved.
// Chris Pulman and contributors licenses this file to you under the MIT license.
// See the LICENSE file in the project root for full license information.

namespace ReactiveDB.Tests;

/// <summary>Tests explicit window frame boundaries.</summary>
public sealed class SqlWindowBoundsTests
{
    /// <summary>Checks a moving frame clipped to both ends of each partition.</summary>
    /// <returns>The test task.</returns>
    [Test]
    public async Task RowsFrameClipsAtPartitionEdges()
    {
        const string sql = "SELECT id, SUM(id) OVER (PARTITION BY g ORDER BY id ROWS BETWEEN 1 PRECEDING AND 1 FOLLOWING) AS total,"
            + " COUNT(*) OVER (PARTITION BY g ORDER BY id ROWS BETWEEN 1 PRECEDING AND 1 FOLLOWING) AS n"
            + " FROM (VALUES (1, 'a'), (2, 'a'), (3, 'a'), (4, 'b')) t(id, g) ORDER BY id";
        decimal[] sums = [3, 6, 5, 4];
        long[] counts = [2, 3, 2, 1];
        var rows = await new Database().Current.QuerySql(sql, CancellationToken.None).ToArrayAsync();
        await Assert.That(rows.Length).IsEqualTo(sums.Length);
        for (var index = 0; index < rows.Length; index++)
        {
            await Assert.That(rows[index]["total"]).IsEqualTo(sums[index]);
            await Assert.That(rows[index]["n"]).IsEqualTo(counts[index]);
        }
    }

    /// <summary>Checks single-bound shorthand and explicit unbounded ends.</summary>
    /// <returns>The test task.</returns>
    [Test]
    public async Task RowsShorthandAndUnboundedFrames()
    {
        const string sql = "SELECT i, SUM(i) OVER (ORDER BY i ROWS 1 PRECEDING) AS rolling,"
            + " SUM(i) OVER (ORDER BY i ROWS BETWEEN CURRENT ROW AND UNBOUNDED FOLLOWING) AS remaining,"
            + " COUNT(*) OVER (ORDER BY i ROWS BETWEEN UNBOUNDED PRECEDING AND CURRENT ROW) AS seen"
            + " FROM range(4) t(i) ORDER BY i";
        decimal[] rolling = [0, 1, 3, 5];
        decimal[] remaining = [6, 6, 5, 3];
        var rows = await new Database().Current.QuerySql(sql, CancellationToken.None).ToArrayAsync();
        await Assert.That(rows.Length).IsEqualTo(rolling.Length);
        for (var index = 0; index < rows.Length; index++)
        {
            await Assert.That(rows[index]["rolling"]).IsEqualTo(rolling[index]);
            await Assert.That(rows[index]["remaining"]).IsEqualTo(remaining[index]);
            await Assert.That(rows[index]["seen"]).IsEqualTo(index + 1L);
        }
    }

    /// <summary>Returns null value functions and zero count when a frame contains no rows.</summary>
    /// <returns>The test task.</returns>
    [Test]
    public async Task FollowingFrameCanBeEmpty()
    {
        const string frame = " OVER (ORDER BY i ROWS BETWEEN 1 FOLLOWING AND 2 FOLLOWING)";
        const long last = 2;
        const string sql = "SELECT i, FIRST_VALUE(i)" + frame + " AS first_value, LAST_VALUE(i)" + frame + " AS last_value,"
            + " NTH_VALUE(i, 2)" + frame + " AS second_value, SUM(i)" + frame + " AS total, COUNT(*)" + frame + " AS n"
            + " FROM range(3) t(i) ORDER BY i";
        var rows = await new Database().Current.QuerySql(sql, CancellationToken.None).ToArrayAsync();
        await Assert.That(rows[0]["first_value"]).IsEqualTo(1L);
        await Assert.That(rows[0]["last_value"]).IsEqualTo(last);
        await Assert.That(rows[0]["second_value"]).IsEqualTo(last);
        await Assert.That(rows[1]["second_value"]).IsNull();
        await Assert.That(rows[2]["first_value"]).IsNull();
        await Assert.That(rows[2]["last_value"]).IsNull();
        await Assert.That(rows[2]["total"]).IsNull();
        await Assert.That(rows[2]["n"]).IsEqualTo(0L);
    }

    /// <summary>RANGE current row includes all peers at each boundary.</summary>
    /// <returns>The test task.</returns>
    [Test]
    public async Task RangeCurrentRowIncludesPeers()
    {
        const string sql = "SELECT id, COUNT(*) OVER (ORDER BY k RANGE BETWEEN CURRENT ROW AND CURRENT ROW) AS peers,"
            + " FIRST_VALUE(id) OVER (ORDER BY k RANGE BETWEEN CURRENT ROW AND UNBOUNDED FOLLOWING) AS first_peer,"
            + " LAST_VALUE(id) OVER (ORDER BY k RANGE BETWEEN UNBOUNDED PRECEDING AND CURRENT ROW) AS last_peer"
            + " FROM (VALUES (1, 1), (2, 1), (3, 2)) t(id, k) ORDER BY id";
        const int lastPeer = 2;
        long[] expected = [2, 2, 1];
        var rows = await new Database().Current.QuerySql(sql, CancellationToken.None).ToArrayAsync();
        await Assert.That(rows.Length).IsEqualTo(expected.Length);
        for (var index = 0; index < rows.Length; index++)
        {
            await Assert.That(rows[index]["peers"]).IsEqualTo(expected[index]);
        }

        await Assert.That(rows[1]["first_peer"]).IsEqualTo(1);
        await Assert.That(rows[0]["last_peer"]).IsEqualTo(lastPeer);
    }

    /// <summary>Rejects malformed and structurally invalid boundaries.</summary>
    /// <param name="frame">Invalid window frame clause.</param>
    /// <returns>The test task.</returns>
    [Test]
    [Arguments("ROWS BETWEEN UNBOUNDED FOLLOWING AND CURRENT ROW")]
    [Arguments("ROWS BETWEEN CURRENT ROW AND UNBOUNDED PRECEDING")]
    [Arguments("ROWS BETWEEN 1 FOLLOWING AND 1 PRECEDING")]
    [Arguments("ROWS BETWEEN -1 PRECEDING AND CURRENT ROW")]
    [Arguments("ROWS BETWEEN CURRENT ROW AND")]
    public async Task InvalidBoundariesThrow(string frame)
    {
        var sql = $"SELECT SUM(i) OVER (ORDER BY i {frame}) AS total FROM range(3) t(i)";
        await Assert.That(async () => await new Database().Current.QuerySql(sql, CancellationToken.None).ToArrayAsync()).Throws<FormatException>();
    }
}
