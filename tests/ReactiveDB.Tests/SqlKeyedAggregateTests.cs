// Copyright (c) 2019-2026 Chris Pulman and contributors. All rights reserved.
// Chris Pulman and contributors licenses this file to you under the MIT license.
// See the LICENSE file in the project root for full license information.

namespace ReactiveDB.Tests;

/// <summary>Exercises aggregate values in recursive keyed state.</summary>
public sealed class SqlKeyedAggregateTests
{
    /// <summary>Reduces candidates for the same key, including candidates from recursion.</summary>
    /// <param name="cancellationToken">Timeout cancellation.</param>
    /// <returns>The test task.</returns>
    [Test]
    [Timeout(TestHangGuard.Milliseconds)]
    public async Task MaximumRetainsOneRowPerKey(CancellationToken cancellationToken)
    {
        const string sql = "WITH RECURSIVE t(id, v) USING KEY (id, MAX(v)) AS ("
            + "VALUES (1, 2), (1, 4) UNION ALL SELECT id + 1, v FROM t WHERE id < 2) "
            + "SELECT id, v AS peak FROM t ORDER BY id";
        var rows = await new Database().Current.QuerySql(sql, cancellationToken).ToArrayAsync(cancellationToken);
        const int expectedCount = 2;
        const int expectedPeak = 4;
        await Assert.That(rows.Length).IsEqualTo(expectedCount);
        await Assert.That(rows[0]["id"]).IsEqualTo(1);
        await Assert.That(rows[0]["peak"]).IsEqualTo(expectedPeak);
        await Assert.That(rows[1]["id"]).IsEqualTo(expectedCount);
        await Assert.That(rows[1]["peak"]).IsEqualTo(expectedPeak);
    }

    /// <summary>Forwards raw candidates with UNION ALL and finalized changes with UNION.</summary>
    /// <param name="setOperator">The recursive set operator.</param>
    /// <param name="expected">The second key's total.</param>
    /// <param name="cancellationToken">Timeout cancellation.</param>
    /// <returns>The test task.</returns>
    [Test]
    [Timeout(TestHangGuard.Milliseconds)]
    [Arguments("UNION ALL", 14)]
    [Arguments("UNION", 4)]
    public async Task RecursiveInputDependsOnSetOperator(string setOperator, int expected, CancellationToken cancellationToken)
    {
        var sql = $"""
            WITH RECURSIVE t(id, v) USING KEY (id, SUM(v)) AS (
                VALUES (1, 2), (1, 4) {setOperator} SELECT id + 1, 10 - v FROM t WHERE id < 2)
            SELECT id, v FROM t ORDER BY id
            """;
        var rows = await new Database().Current.QuerySql(sql, cancellationToken).ToArrayAsync(cancellationToken);
        const int expectedCount = 2;
        const decimal seedTotal = 6M;
        await Assert.That(rows.Length).IsEqualTo(expectedCount);
        await Assert.That(rows[0]["v"]).IsEqualTo(seedTotal);
        await Assert.That(rows[1]["v"]).IsEqualTo((decimal)expected);
    }

    /// <summary>Combines last values and different reductions, ignoring null aggregate inputs.</summary>
    /// <param name="cancellationToken">Timeout cancellation.</param>
    /// <returns>The test task.</returns>
    [Test]
    [Timeout(TestHangGuard.Milliseconds)]
    public async Task MixedValuesAndNulls(CancellationToken cancellationToken)
    {
        const string sql = "WITH RECURSIVE t(id, label, mean, total, low) USING KEY (id, AVG(mean), SUM(total), MIN(low)) AS ("
            + "VALUES (1, 'a', 2, 2, 2), (1, 'b', 4, 4, 4), (1, 'c', NULL, NULL, NULL), (3, 'empty', NULL, NULL, NULL) "
            + "UNION ALL SELECT id + 1, label, mean, total, low FROM t WHERE id < 2) "
            + "SELECT id AS key_id, label, mean, total, low FROM t ORDER BY key_id";
        var rows = await new Database().Current.QuerySql(sql, cancellationToken).ToArrayAsync(cancellationToken);
        const int expectedCount = 3;
        const decimal expectedMean = 3M;
        const decimal expectedTotal = 6M;
        const int expectedLow = 2;
        await Assert.That(rows.Length).IsEqualTo(expectedCount);
        for (var index = 0; index < expectedCount - 1; index++)
        {
            await Assert.That(rows[index]["key_id"]).IsEqualTo(index + 1);
            await Assert.That(rows[index]["label"]).IsEqualTo("c");
            await Assert.That(rows[index]["mean"]).IsEqualTo(expectedMean);
            await Assert.That(rows[index]["total"]).IsEqualTo(expectedTotal);
            await Assert.That(rows[index]["low"]).IsEqualTo(expectedLow);
        }

        await Assert.That(rows[2]["key_id"]).IsEqualTo(expectedCount);
        await Assert.That(rows[2]["label"]).IsEqualTo("empty");
        await Assert.That(rows[2]["mean"]).IsNull();
        await Assert.That(rows[2]["total"]).IsNull();
        await Assert.That(rows[2]["low"]).IsNull();
    }

    /// <summary>Improves distances across a cyclic graph until no keyed row changes.</summary>
    /// <param name="cancellationToken">Timeout cancellation.</param>
    /// <returns>The test task.</returns>
    [Test]
    [Timeout(TestHangGuard.Milliseconds)]
    public async Task ShortestPathsReachFixedPoint(CancellationToken cancellationToken)
    {
        const string sql = "WITH RECURSIVE paths(node, distance) USING KEY (node, MIN(distance)) AS ("
            + "SELECT 1, 0 UNION SELECT e.destination, p.distance + e.cost FROM paths p "
            + "JOIN (VALUES (1, 2, 10), (1, 3, 1), (3, 2, 1), (2, 4, 1), (3, 4, 10), (4, 3, 0)) e(source, destination, cost) "
            + "ON p.node = e.source) SELECT node, distance AS shortest FROM paths ORDER BY node";
        var rows = await new Database().Current.QuerySql(sql, cancellationToken).ToArrayAsync(cancellationToken);
        int[] expected = [0, 2, 1, 3];
        await Assert.That(rows.Length).IsEqualTo(expected.Length);
        for (var index = 0; index < expected.Length; index++)
        {
            await Assert.That(rows[index]["node"]).IsEqualTo(index + 1);
            await Assert.That(Convert.ToInt32(rows[index]["shortest"], System.Globalization.CultureInfo.InvariantCulture)).IsEqualTo(expected[index]);
        }
    }
}
