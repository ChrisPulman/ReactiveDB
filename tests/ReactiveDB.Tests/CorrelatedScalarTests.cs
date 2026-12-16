// Copyright (c) 2019-2026 Chris Pulman and contributors. All rights reserved.
// Chris Pulman and contributors licenses this file to you under the MIT license.
// See the LICENSE file in the project root for full license information.

namespace ReactiveDB.Tests;

/// <summary>Exercises scalar subqueries that refer to a qualified outer column.</summary>
public sealed class CorrelatedScalarTests
{
    /// <summary>Output column name.</summary>
    private const string Result = "result";

    /// <summary>The second index.</summary>
    private const int Two = 2;

    /// <summary>The third index.</summary>
    private const int Three = 3;

    /// <summary>The number of outer rows.</summary>
    private const int Four = 4;

    /// <summary>Reevaluates an aggregate for each outer row.</summary>
    /// <returns>The test task.</returns>
    [Test]
    public async Task AggregateUsesQualifiedOuterReference()
    {
        const string sql = "SELECT (SELECT MAX(b.j) FROM range(5) b(j) WHERE b.j < a.i) AS peak FROM range(4) a(i) ORDER BY i";
        var rows = await ReadRowsAsync(sql);
        await Assert.That(rows.Count).IsEqualTo(Four);
        await Assert.That(rows[0]["peak"]).IsNull();
        await Assert.That(rows[1]["peak"]).IsEqualTo(0L);
        await Assert.That(rows[Two]["peak"]).IsEqualTo(1L);
        await Assert.That(rows[Three]["peak"]).IsEqualTo((long)Two);
    }

    /// <summary>Matches the current outer value and returns null when no row matches.</summary>
    /// <returns>The test task.</returns>
    [Test]
    public async Task EqualityReturnsMatchingRowOrNull()
    {
        const string sql = "SELECT (SELECT b.j FROM range(2) b(j) WHERE b.j = a.i) AS result FROM range(4) a(i) ORDER BY i";
        var rows = await ReadRowsAsync(sql);
        await Assert.That(rows.Count).IsEqualTo(Four);
        await Assert.That(rows[0][Result]).IsEqualTo(0L);
        await Assert.That(rows[1][Result]).IsEqualTo(1L);
        await Assert.That(rows[Two][Result]).IsNull();
        await Assert.That(rows[Three][Result]).IsNull();
    }

    /// <summary>Rejects a correlated scalar when an outer row yields multiple matches.</summary>
    /// <returns>The test task.</returns>
    [Test]
    public async Task MultipleMatchingRowsThrow() =>
        await Assert.That(static async () => await ReadRowsAsync("SELECT (SELECT b.j FROM range(3) b(j) WHERE b.j < a.i) AS result FROM range(4) a(i) ORDER BY i")).Throws<InvalidOperationException>();

    /// <summary>Applies inner ordering and limit independently for each outer row.</summary>
    /// <returns>The test task.</returns>
    [Test]
    public async Task OrderedLimitSelectsPerOuterRow()
    {
        const string sql = "SELECT (SELECT b.j FROM range(5) b(j) WHERE b.j < a.i ORDER BY b.j DESC LIMIT 1) AS result FROM range(4) a(i) ORDER BY i";
        var rows = await ReadRowsAsync(sql);
        await Assert.That(rows.Count).IsEqualTo(Four);
        await Assert.That(rows[0][Result]).IsNull();
        await Assert.That(rows[1][Result]).IsEqualTo(0L);
        await Assert.That(rows[Two][Result]).IsEqualTo(1L);
        await Assert.That(rows[Three][Result]).IsEqualTo((long)Two);
    }

    /// <summary>Uses a common table expression inside a correlated scalar.</summary>
    /// <returns>The test task.</returns>
    [Test]
    public async Task ScalarCanCorrelateAgainstCommonTableExpression()
    {
        const string sql = "WITH chosen AS (SELECT j FROM range(3) b(j)) SELECT (SELECT MAX(c.j) FROM chosen c WHERE c.j <= a.i) AS result FROM range(4) a(i) ORDER BY i";
        var rows = await ReadRowsAsync(sql);
        await Assert.That(rows.Count).IsEqualTo(Four);
        await Assert.That(rows[0][Result]).IsEqualTo(0L);
        await Assert.That(rows[1][Result]).IsEqualTo(1L);
        await Assert.That(rows[Two][Result]).IsEqualTo((long)Two);
        await Assert.That(rows[Three][Result]).IsEqualTo((long)Two);
    }

    /// <summary>Collects rows from a database snapshot.</summary>
    /// <param name="sql">The query to execute.</param>
    /// <returns>The result rows.</returns>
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
