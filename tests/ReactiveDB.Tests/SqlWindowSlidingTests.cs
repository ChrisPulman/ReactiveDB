// Copyright (c) 2019-2026 Chris Pulman and contributors. All rights reserved.
// Chris Pulman and contributors licenses this file to you under the MIT license.
// See the LICENSE file in the project root for full license information.

namespace ReactiveDB.Tests;

/// <summary>Tests moving reductions and immutable outputs.</summary>
public sealed class SqlWindowSlidingTests
{
    /// <summary>Checks removal of null, filtered and repeated values.</summary>
    /// <returns>Test operation.</returns>
    [Test]
    public async Task SlidingAggregatesExpireInputs()
    {
        const string frame = " OVER (ORDER BY id ROWS 1 PRECEDING)";
        const string sql = "SELECT id, AVG(v)" + frame + " AS mean, COUNT()" + frame + " AS n, SUM(v) FILTER (id > 1)" + frame
            + " AS filtered, MIN(v)" + frame + " AS low, COUNT(DISTINCT v)" + frame
            + " AS uniques FROM (VALUES (1, NULL), (2, 4), (3, 4), (4, 6), (5, NULL)) t(id, v) ORDER BY id";
        decimal?[] means = [null, 4, 4, 5, 6];
        decimal?[] totals = [null, 4, 8, 10, 6];
        int?[] minima = [null, 4, 4, 4, 6];
        long[] distinct = [0, 1, 1, 2, 1];
        long[] counts = [1, 2, 2, 2, 2];
        var query = new Database().Current.QuerySql(sql, CancellationToken.None);
        var rows = await query.ToArrayAsync();
        await Assert.That(rows.Length).IsEqualTo(means.Length);
        for (var index = 0; index < rows.Length; index++)
        {
            await Assert.That(rows[index]["mean"]).IsEqualTo(means[index]);
            await Assert.That(rows[index]["filtered"]).IsEqualTo(totals[index]);
            await Assert.That(rows[index]["low"]).IsEqualTo(minima[index]);
            await Assert.That(rows[index]["uniques"]).IsEqualTo(distinct[index]);
            await Assert.That(rows[index]["n"]).IsEqualTo(counts[index]);
        }

        var repeated = await query.ToArrayAsync();
        await Assert.That(repeated[0]["mean"]).IsNull();
    }

    /// <summary>Checks collection isolation and aggregate-local ordering.</summary>
    /// <returns>Test operation.</returns>
    [Test]
    public async Task CollectionsAreSnapshots()
    {
        const string sql = "SELECT i, LIST(i) OVER (ORDER BY i) AS items,"
            + " STRING_AGG(i, '/' ORDER BY i DESC) OVER (ORDER BY i) AS text_value,"
            + " FIRST(i) OVER (ROWS BETWEEN 1 PRECEDING AND 1 PRECEDING) AS prior"
            + " FROM range(3) t(i) ORDER BY i";
        var rows = await new Database().Current.QuerySql(sql, CancellationToken.None).ToArrayAsync();
        var first = (IReadOnlyList<object?>)rows[0]["items"]!;
        await Assert.That(first.Count).IsEqualTo(1);
        await Assert.That(first[0]).IsEqualTo(0L);
        await Assert.That(rows[^1]["text_value"]).IsEqualTo("2/1/0");
        await Assert.That(rows[0]["prior"]).IsNull();
        await Assert.That(rows[^1]["prior"]).IsEqualTo(1L);
    }

    /// <summary>Compares physical, peer-group and numeric distances over uneven data.</summary>
    /// <returns>Test operation.</returns>
    [Test]
    public async Task PeerGroupsAndKeyDistancesHaveDifferentBoundaries()
    {
        const string sql = "SELECT id, COUNT(*) OVER (ORDER BY k GROUPS BETWEEN 1 PRECEDING AND 1 FOLLOWING) AS nearby,"
            + " COUNT(*) OVER (ORDER BY k RANGE BETWEEN 2 PRECEDING AND 2 FOLLOWING) AS span,"
            + " COUNT(*) OVER (ORDER BY k DESC NULLS FIRST RANGE 2 PRECEDING) AS descending_count"
            + " FROM (VALUES (1, 1), (2, 1), (3, 3), (4, 4), (5, 10), (6, NULL), (7, NULL)) t(id, k) ORDER BY id";
        long[] nearby = [3, 3, 4, 3, 4, 3, 3];
        long[] span = [3, 3, 4, 2, 1, 2, 2];
        long[] descending = [3, 3, 2, 1, 1, 2, 2];
        var rows = await new Database().Current.QuerySql(sql, CancellationToken.None).ToArrayAsync();
        await Assert.That(rows.Length).IsEqualTo(nearby.Length);
        for (var index = 0; index < rows.Length; index++)
        {
            await Assert.That(rows[index]["nearby"]).IsEqualTo(nearby[index]);
            await Assert.That(rows[index]["span"]).IsEqualTo(span[index]);
            await Assert.That(rows[index]["descending_count"]).IsEqualTo(descending[index]);
        }
    }

    /// <summary>Checks both moving edges reset when the partition changes.</summary>
    /// <returns>Test operation.</returns>
    [Test]
    public async Task GroupOffsetsResetAtPartitionChanges()
    {
        const string sql = "SELECT id, SUM(k) OVER (PARTITION BY g ORDER BY k GROUPS BETWEEN 1 FOLLOWING AND 2 FOLLOWING) AS ahead,"
            + " SUM(k) OVER (PARTITION BY g ORDER BY k RANGE BETWEEN 2 PRECEDING AND 1 PRECEDING) AS prior_sum"
            + " FROM (VALUES (1, 'a', 1), (2, 'a', 2), (3, 'a', 2), (4, 'a', 3), (5, 'b', 4), (6, 'b', 5)) t(id, g, k) ORDER BY id";
        decimal?[] ahead = [7, 3, 3, null, 5, null];
        decimal?[] prior = [null, 1, 1, 5, null, 4];
        var rows = await new Database().Current.QuerySql(sql, CancellationToken.None).ToArrayAsync();
        await Assert.That(rows.Length).IsEqualTo(ahead.Length);
        for (var index = 0; index < rows.Length; index++)
        {
            await Assert.That(rows[index]["ahead"]).IsEqualTo(ahead[index]);
            await Assert.That(rows[index]["prior_sum"]).IsEqualTo(prior[index]);
        }
    }

    /// <summary>Rejects invalid aggregate syntax and unsupported boundaries.</summary>
    /// <param name="call">Invalid window expression.</param>
    /// <returns>Test operation.</returns>
    [Test]
    [Arguments("ROW_NUMBER() FILTER (WHERE i > 0) OVER ()")]
    [Arguments("SUM() OVER ()")]
    [Arguments("SUM(i) OVER (ORDER BY i, i RANGE 2 PRECEDING)")]
    [Arguments("COUNT(*) OVER (ORDER BY 'abc' RANGE 2 PRECEDING)")]
    public async Task InvalidFunctionThrows(string call)
    {
        var sql = $"SELECT {call} AS result FROM range(1) t(i)";
        await Assert.That(async () => await new Database().Current.QuerySql(sql, CancellationToken.None).ToArrayAsync()).Throws<FormatException>();
    }
}
