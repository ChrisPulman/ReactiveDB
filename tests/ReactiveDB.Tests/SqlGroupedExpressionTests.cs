// Copyright (c) 2019-2026 Chris Pulman and contributors. All rights reserved.
// Chris Pulman and contributors licenses this file to you under the MIT license.
// See the LICENSE file in the project root for full license information.

namespace ReactiveDB.Tests;

/// <summary>Exercises scalar expressions over grouped aggregate results.</summary>
public sealed class SqlGroupedExpressionTests
{
    /// <summary>Group output name.</summary>
    private const string GroupColumn = "g";

    /// <summary>Score output name.</summary>
    private const string ScoreColumn = "score";

    /// <summary>Two returned groups.</summary>
    private const int Two = 2;

    /// <summary>Score for the first group.</summary>
    private const decimal FirstScore = 5M;

    /// <summary>Score for the second group.</summary>
    private const decimal SecondScore = 8M;

    /// <summary>Even group score.</summary>
    private const decimal EvenScore = 9M;

    /// <summary>Odd group score.</summary>
    private const decimal OddScore = 6M;

    /// <summary>First combined count.</summary>
    private const long FirstCount = 3L;

    /// <summary>Second combined count.</summary>
    private const long SecondCount = 4L;

    /// <summary>Computes an expression across two reductions and orders by its alias.</summary>
    /// <returns>The test task.</returns>
    [Test]
    public async Task GroupedExpressionOrdersByAlias()
    {
        const string sql = "SELECT g, SUM(i) + COUNT(*) AS score FROM (VALUES ('a', 1), ('a', 2), ('b', 3), ('b', 3)) AS t(g, i) GROUP BY g ORDER BY score DESC";
        var rows = await ReadRowsAsync(sql);
        await Assert.That(rows.Count).IsEqualTo(Two);
        await Assert.That(rows[0][GroupColumn]).IsEqualTo("b");
        await Assert.That(rows[0][ScoreColumn]).IsEqualTo(SecondScore);
        await Assert.That(rows[1][GroupColumn]).IsEqualTo("a");
        await Assert.That(rows[1][ScoreColumn]).IsEqualTo(FirstScore);
    }

    /// <summary>Uses a computed aggregate alias as the group filter.</summary>
    /// <returns>The test task.</returns>
    [Test]
    public async Task HavingReadsComputedAggregateAlias()
    {
        const string sql = "SELECT g, SUM(i) + COUNT(*) AS score FROM (VALUES ('a', 1), ('a', 2), ('b', 3), ('b', 3)) AS t(g, i) GROUP BY g HAVING score > 5";
        var rows = await ReadRowsAsync(sql);
        await Assert.That(rows.Count).IsEqualTo(1);
        await Assert.That(rows[0][GroupColumn]).IsEqualTo("b");
        await Assert.That(rows[0][ScoreColumn]).IsEqualTo(SecondScore);
    }

    /// <summary>Infers only the computed nonaggregate projection as a grouping key.</summary>
    /// <returns>The test task.</returns>
    [Test]
    public async Task GroupByAllRetainsComputedGroupingKey()
    {
        const string sql = "SELECT i % 2 AS parity, SUM(i) + COUNT(*) AS score FROM range(5) AS t(i) GROUP BY ALL ORDER BY parity";
        var rows = await ReadRowsAsync(sql);
        await Assert.That(rows.Count).IsEqualTo(Two);
        await Assert.That(rows[0]["parity"]).IsEqualTo(0L);
        await Assert.That(rows[0][ScoreColumn]).IsEqualTo(EvenScore);
        await Assert.That(rows[1]["parity"]).IsEqualTo(1L);
        await Assert.That(rows[1][ScoreColumn]).IsEqualTo(OddScore);
    }

    /// <summary>Combines a distinct computed aggregate with a second reduction.</summary>
    /// <returns>The test task.</returns>
    [Test]
    public async Task DistinctComputedArgumentsParticipateInExpression()
    {
        const string sql = "SELECT g, COUNT(DISTINCT i % 2) + COUNT(*) AS score FROM (VALUES ('a', 1), ('a', 3), ('b', 1), ('b', 2)) AS t(g, i) GROUP BY g ORDER BY g";
        var rows = await ReadRowsAsync(sql);
        await Assert.That(rows.Count).IsEqualTo(Two);
        await Assert.That(rows[0][GroupColumn]).IsEqualTo("a");
        await Assert.That(rows[0][ScoreColumn]).IsEqualTo(FirstCount);
        await Assert.That(rows[1][GroupColumn]).IsEqualTo("b");
        await Assert.That(rows[1][ScoreColumn]).IsEqualTo(SecondCount);
    }

    /// <summary>Preserves literal case in two otherwise identical grouping expressions.</summary>
    /// <returns>The test task.</returns>
    [Test]
    public async Task GroupingExpressionsKeepLiteralCase()
    {
        const string sql = "SELECT CONCAT('A', i) AS first, CONCAT('a', i) AS second, COUNT(*) AS n FROM range(1) t(i) GROUP BY ALL";
        var rows = await ReadRowsAsync(sql);
        await Assert.That(rows[0]["first"]).IsEqualTo("A0");
        await Assert.That(rows[0]["second"]).IsEqualTo("a0");
    }

    /// <summary>Reads all rows from a SQL query.</summary>
    /// <param name="sql">The query.</param>
    /// <returns>Materialized rows.</returns>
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
