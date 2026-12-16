// Copyright (c) 2019-2026 Chris Pulman and contributors. All rights reserved.
// Chris Pulman and contributors licenses this file to you under the MIT license.
// See the LICENSE file in the project root for full license information.

namespace ReactiveDB.Tests;

/// <summary>Checks aggregate results over window partitions and peer groups.</summary>
public sealed class SqlWindowAggregateTests
{
    /// <summary>Number of rows in the input.</summary>
    private const int RowCount = 4;

    /// <summary>Exclusive end of the first partition.</summary>
    private const int PartitionEnd = 3;

    /// <summary>Expected minimum.</summary>
    private const int Minimum = 4;

    /// <summary>Expected maximum.</summary>
    private const int Maximum = 6;

    /// <summary>Expected total.</summary>
    private const string Total = "total";

    /// <summary>Expected rows seen.</summary>
    private const string RowsSeen = "rows_seen";

    /// <summary>Expected all true.</summary>
    private const string AllTrue = "all_true";

    /// <summary>Expected any true.</summary>
    private const string AnyTrue = "any_true";

    /// <summary>Expected filtered total.</summary>
    private const string FilteredTotal = "filtered_total";

    /// <summary>Expected pair count.</summary>
    private const long PairCount = 2L;

    /// <summary>Expected first partition size.</summary>
    private const long FirstPartitionSize = 3L;

    /// <summary>Expected peer sum.</summary>
    private const decimal PeerSum = 10M;

    /// <summary>Expected peer mean.</summary>
    private const decimal PeerMean = 5M;

    /// <summary>Expected second sum.</summary>
    private const decimal SecondSum = 8M;

    /// <summary>Expected filtered sum.</summary>
    private const decimal FilteredSum = 4M;

    /// <summary>Expected distinct sum.</summary>
    private const decimal DistinctSum = 3M;

    /// <summary>Peer rows share a cumulative frame, including null values and separate partitions.</summary>
    /// <returns>Test operation.</returns>
    [Test]
    public async Task OrderedAggregatesIncludeAllPeers()
    {
        const string sql = "SELECT id, SUM(v) OVER (PARTITION BY g ORDER BY k) AS total,"
            + " AVG(v) OVER (PARTITION BY g ORDER BY k) AS mean, COUNT(*) OVER (PARTITION BY g ORDER BY k) AS rows_seen,"
            + " COUNT(v) OVER (PARTITION BY g ORDER BY k) AS values_seen, MIN(v) OVER (PARTITION BY g ORDER BY k) AS low,"
            + " MAX(v) OVER (PARTITION BY g ORDER BY k) AS high"
            + " FROM (VALUES (1, 'a', 1, NULL), (2, 'a', 2, 4), (3, 'a', 2, 6), (4, 'b', 1, 8)) t(id, g, k, v) ORDER BY id";
        var rows = await new Database().Current.QuerySql(sql, CancellationToken.None).ToArrayAsync();
        await Assert.That(rows.Length).IsEqualTo(RowCount);
        await Assert.That(rows[0][Total]).IsNull();
        await Assert.That(rows[0]["mean"]).IsNull();
        await Assert.That(rows[0]["low"]).IsNull();
        await Assert.That(rows[0]["high"]).IsNull();
        await Assert.That(rows[0][RowsSeen]).IsEqualTo(1L);
        await Assert.That(rows[0]["values_seen"]).IsEqualTo(0L);
        foreach (var row in rows[1..PartitionEnd])
        {
            await Assert.That(row[Total]).IsEqualTo(PeerSum);
            await Assert.That(row["mean"]).IsEqualTo(PeerMean);
            await Assert.That(row[RowsSeen]).IsEqualTo(FirstPartitionSize);
            await Assert.That(row["values_seen"]).IsEqualTo(PairCount);
            await Assert.That(row["low"]).IsEqualTo(Minimum);
            await Assert.That(row["high"]).IsEqualTo(Maximum);
        }

        await Assert.That(rows[3][Total]).IsEqualTo(SecondSum);
        await Assert.That(rows[3][RowsSeen]).IsEqualTo(1L);
    }

    /// <summary>Without ordering each row sees its whole partition and nulls do not contribute.</summary>
    /// <returns>Test operation.</returns>
    [Test]
    public async Task UnorderedAggregatesSeeWholePartition()
    {
        const string sql = "SELECT id, COUNT(v) OVER (PARTITION BY g) AS n, SUM(v) OVER (PARTITION BY g) AS total"
            + " FROM (VALUES (1, 'a', 1), (2, 'a', NULL), (3, 'a', 3), (4, 'b', NULL)) t(id, g, v) ORDER BY id";
        var rows = await new Database().Current.QuerySql(sql, CancellationToken.None).ToArrayAsync();
        foreach (var row in rows[..PartitionEnd])
        {
            await Assert.That(row["n"]).IsEqualTo(PairCount);
            await Assert.That(row[Total]).IsEqualTo(FilteredSum);
        }

        await Assert.That(rows[3]["n"]).IsEqualTo(0L);
        await Assert.That(rows[3][Total]).IsNull();
    }

    /// <summary>Boolean aggregates skip nulls and return null for all-null frames.</summary>
    /// <returns>Test operation.</returns>
    [Test]
    public async Task BooleanAggregatesSkipNulls()
    {
        const string sql = "SELECT id, BOOL_AND(v) OVER (ORDER BY id) AS all_true, BOOL_OR(v) OVER (ORDER BY id) AS any_true"
            + " FROM (VALUES (1, NULL), (2, TRUE), (3, FALSE)) t(id, v) ORDER BY id";
        var rows = await new Database().Current.QuerySql(sql, CancellationToken.None).ToArrayAsync();
        await Assert.That(rows[0][AllTrue]).IsNull();
        await Assert.That(rows[0][AnyTrue]).IsNull();
        await Assert.That((bool)rows[1][AllTrue]!).IsTrue();
        await Assert.That((bool)rows[1][AnyTrue]!).IsTrue();
        await Assert.That((bool)rows[2][AllTrue]!).IsFalse();
        await Assert.That((bool)rows[2][AnyTrue]!).IsTrue();
    }

    /// <summary>Distinct values and filter predicates are applied within each window frame.</summary>
    /// <returns>Test operation.</returns>
    [Test]
    public async Task DistinctAndFilterApplyWithinEachFrame()
    {
        const string sql = "SELECT id, COUNT(DISTINCT v) OVER (ORDER BY id) AS distinct_count,"
            + " SUM(DISTINCT v) OVER (ORDER BY id) AS distinct_total,"
            + " COUNT(*) FILTER (WHERE v > 1) OVER (ORDER BY id) AS filtered_count,"
            + " SUM(v) FILTER (WHERE v > 1) OVER (ORDER BY id) AS filtered_total"
            + " FROM (VALUES (1, 1), (2, 2), (3, 2), (4, NULL)) t(id, v) ORDER BY id";
        var rows = await new Database().Current.QuerySql(sql, CancellationToken.None).ToArrayAsync();
        await Assert.That(rows[0]["distinct_count"]).IsEqualTo(1L);
        await Assert.That(rows[0]["filtered_count"]).IsEqualTo(0L);
        await Assert.That(rows[0][FilteredTotal]).IsNull();
        await Assert.That(rows[2]["distinct_count"]).IsEqualTo(PairCount);
        await Assert.That(rows[2]["distinct_total"]).IsEqualTo(DistinctSum);
        await Assert.That(rows[2]["filtered_count"]).IsEqualTo(PairCount);
        await Assert.That(rows[2][FilteredTotal]).IsEqualTo(FilteredSum);
        await Assert.That(rows[3][FilteredTotal]).IsEqualTo(FilteredSum);
    }

    /// <summary>Filtering happens before computing frames and qualification happens afterward.</summary>
    /// <returns>Test operation.</returns>
    [Test]
    public async Task WhereAndQualifyUseDifferentStages()
    {
        const string sql = "SELECT i, SUM(i) OVER (ORDER BY i) AS running FROM range(5) t(i)"
            + " WHERE i > 0 QUALIFY running >= 3 ORDER BY i LIMIT 1";
        var row = await new Database().Current.QuerySql(sql, CancellationToken.None).SingleAsync();
        await Assert.That(row["i"]).IsEqualTo(PairCount);
        await Assert.That(row["running"]).IsEqualTo(DistinctSum);
    }
}
