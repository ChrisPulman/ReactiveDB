// Copyright (c) 2019-2026 Chris Pulman and contributors. All rights reserved.
// Chris Pulman and contributors licenses this file to you under the MIT license.
// See the LICENSE file in the project root for full license information.

namespace ReactiveDB.Tests;

/// <summary>Exercises filtered reductions on grouped input.</summary>
public sealed class SqlGroupedFilterTests
{
    /// <summary>Group column name.</summary>
    private const string GroupColumn = "g";

    /// <summary>Filtered count column name.</summary>
    private const string CountColumn = "n";

    /// <summary>Filtered sum column name.</summary>
    private const string SumColumn = "even_sum";

    /// <summary>Number of groups.</summary>
    private const int TwoGroups = 2;

    /// <summary>Number of groups in the full input.</summary>
    private const int ThreeGroups = 3;

    /// <summary>Count of two values.</summary>
    private const long Two = 2L;

    /// <summary>Count of three values.</summary>
    private const long Three = 3L;

    /// <summary>Sum of selected even values.</summary>
    private const decimal EvenSum = 6M;

    /// <summary>Evaluates separate filters and retains groups with no selected rows.</summary>
    /// <returns>The test task.</returns>
    [Test]
    public async Task FilteredCountsAndSumsPerGroup()
    {
        const string sql = "SELECT g, COUNT(*) FILTER (WHERE i > 1) AS n, SUM(i) FILTER (i % 2 = 0) AS even_sum"
            + " FROM (VALUES ('a', 1), ('a', 1), ('b', 2), ('b', 4), ('c', NULL)) AS t(g, i) GROUP BY g ORDER BY g";
        var rows = await ReadRowsAsync(sql);
        await Assert.That(rows.Count).IsEqualTo(ThreeGroups);
        await Assert.That(rows[0][GroupColumn]).IsEqualTo("a");
        await Assert.That(rows[0][CountColumn]).IsEqualTo(0L);
        await Assert.That(rows[0][SumColumn]).IsNull();
        await Assert.That(rows[1][GroupColumn]).IsEqualTo("b");
        await Assert.That(rows[1][CountColumn]).IsEqualTo(Two);
        await Assert.That(rows[1][SumColumn]).IsEqualTo(EvenSum);
        await Assert.That(rows[TwoGroups][GroupColumn]).IsEqualTo("c");
        await Assert.That(rows[TwoGroups][CountColumn]).IsEqualTo(0L);
        await Assert.That(rows[TwoGroups][SumColumn]).IsNull();
    }

    /// <summary>Applies the source filter before distinct aggregate filtering.</summary>
    /// <returns>The test task.</returns>
    [Test]
    public async Task SourceWhereAndDistinctFilter()
    {
        const string sql = "SELECT g, COUNT(DISTINCT i) FILTER (WHERE i >= 2) AS n"
            + " FROM (VALUES ('a', 1), ('a', 2), ('a', 2), ('b', 2), ('b', 3), ('b', 4)) AS t(g, i) WHERE i < 4 GROUP BY g ORDER BY g";
        var rows = await ReadRowsAsync(sql);
        await Assert.That(rows.Count).IsEqualTo(TwoGroups);
        await Assert.That(rows[0][GroupColumn]).IsEqualTo("a");
        await Assert.That(rows[0][CountColumn]).IsEqualTo(1L);
        await Assert.That(rows[1][GroupColumn]).IsEqualTo("b");
        await Assert.That(rows[1][CountColumn]).IsEqualTo(Two);
    }

    /// <summary>Uses a filtered aggregate directly in HAVING without projecting it.</summary>
    /// <returns>The test task.</returns>
    [Test]
    public async Task HiddenFilteredAggregateInHaving()
    {
        const string sql = "SELECT g, COUNT(*) AS n FROM (VALUES ('a', 1), ('a', 2), ('b', 3), ('b', 4), ('b', 5)) AS t(g, i) GROUP BY g HAVING SUM(i) FILTER (WHERE i > 2) > 7";
        var rows = await ReadRowsAsync(sql);
        await Assert.That(rows.Count).IsEqualTo(1);
        await Assert.That(rows[0][GroupColumn]).IsEqualTo("b");
        await Assert.That(rows[0][CountColumn]).IsEqualTo(Three);
    }

    /// <summary>Infers grouping keys while using a filtered aggregate alias in HAVING.</summary>
    /// <returns>The test task.</returns>
    [Test]
    public async Task GroupByAllWithFilteredAlias()
    {
        const string sql = "SELECT i % 2 AS parity, COUNT(*) FILTER (i > 1) AS n FROM range(5) AS t(i) GROUP BY ALL HAVING n > 1";
        var rows = await ReadRowsAsync(sql);
        await Assert.That(rows.Count).IsEqualTo(1);
        await Assert.That(rows[0]["parity"]).IsEqualTo(0L);
        await Assert.That(rows[0][CountColumn]).IsEqualTo(Two);
    }

    /// <summary>Materializes query rows.</summary>
    /// <param name="sql">SQL query text.</param>
    /// <returns>Rows in query order.</returns>
    private static async Task<List<IReadOnlyDictionary<string, object?>>> ReadRowsAsync(string sql)
    {
        var rows = new List<IReadOnlyDictionary<string, object?>>();
        await foreach (var row in new Database().Current.QuerySql(sql, CancellationToken.None))
        {
            rows.Add(row);
        }

        return rows;
    }
}
