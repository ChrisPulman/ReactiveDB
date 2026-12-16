// Copyright (c) 2019-2026 Chris Pulman and contributors. All rights reserved.
// Chris Pulman and contributors licenses this file to you under the MIT license.
// See the LICENSE file in the project root for full license information.

namespace ReactiveDB.Tests;

/// <summary>Exercises correlated subqueries in composed join conditions.</summary>
public sealed class CorrelatedOnCompositionTests
{
    /// <summary>The second input value.</summary>
    private const long Two = 2;

    /// <summary>The third input value.</summary>
    private const long Three = 3;

    /// <summary>Combines correlated predicates in ON and WHERE with a scalar projection.</summary>
    /// <returns>The test task.</returns>
    [Test]
    public async Task OnWhereAndProjectionUseTheirOwnScopes()
    {
        const string sql = "SELECT a.i AS left_id, (SELECT MAX(c.k) FROM range(4) c(k) WHERE c.k = b.j) AS right_id"
            + " FROM range(4) a(i) JOIN range(4) b(j) ON a.i = b.j"
            + " AND EXISTS (SELECT 1 FROM range(3) c(k) WHERE c.k = a.i AND c.k = b.j)"
            + " WHERE EXISTS (SELECT 1 FROM range(1, 4) d(n) WHERE d.n = a.i) ORDER BY left_id";
        await AssertRowsAsync(sql, [1, Two], [1, Two]);
    }

    /// <summary>Evaluates multiple subquery operands against each candidate pair.</summary>
    /// <returns>The test task.</returns>
    [Test]
    public async Task MultipleOnSubqueries()
    {
        const string sql = "SELECT a.i AS left_id, b.j AS right_id FROM range(4) a(i) JOIN range(4) b(j)"
            + " ON EXISTS (SELECT 1 FROM range(3) c(k) WHERE c.k = a.i AND c.k = b.j)"
            + " AND b.j IN (SELECT d.n FROM range(1, 4) d(n) WHERE d.n = a.i) ORDER BY left_id";
        await AssertRowsAsync(sql, [1, Two], [1, Two]);
    }

    /// <summary>A later join condition can capture both earlier aliases and its own input.</summary>
    /// <returns>The test task.</returns>
    [Test]
    public async Task ChainedJoinAliasesAreVisible()
    {
        const string sql = "SELECT a.i AS left_id, c.k AS right_id FROM range(3) a(i)"
            + " JOIN range(3) b(j) ON a.i = b.j JOIN range(3) c(k)"
            + " ON EXISTS (SELECT 1 FROM range(2) d(n) WHERE d.n = a.i AND d.n = b.j AND d.n = c.k) ORDER BY left_id";
        await AssertRowsAsync(sql, [0, 1], [0, 1]);
    }

    /// <summary>A left lateral join retains rows rejected by its correlated ON subquery.</summary>
    /// <returns>The test task.</returns>
    [Test]
    public async Task LeftLateralJoinPreservesUnmatchedRows()
    {
        const string sql = "SELECT a.i AS left_id, b.j AS right_id FROM range(4) a(i)"
            + " LEFT JOIN LATERAL (SELECT a.i AS j) b"
            + " ON EXISTS (SELECT 1 FROM range(1, 3) c(k) WHERE c.k = a.i AND c.k = b.j) ORDER BY left_id";
        await AssertRowsAsync(sql, [0, 1, Two, Three], [null, 1, Two, null]);
    }

    /// <summary>An unresolved qualifier in a join subquery is rejected.</summary>
    /// <returns>The test task.</returns>
    [Test]
    public async Task UnknownAliasInOnSubquery()
    {
        const string sql = "SELECT a.i FROM range(1) a(i) JOIN range(1) b(j)"
            + " ON EXISTS (SELECT 1 FROM range(1) c(k) WHERE c.k = missing.i)";
        await Assert.That(static async () => await new Database().Current.QuerySql(sql, CancellationToken.None).ToArrayAsync()).Throws<ArgumentException>();
    }

    /// <summary>A nested ON subquery resolves references from both enclosing scopes.</summary>
    /// <returns>The test task.</returns>
    [Test]
    public async Task NestedOnSubqueryCapturesOuterJoinAliases()
    {
        const string sql = "SELECT a.i AS left_id, b.j AS right_id FROM range(3) a(i) JOIN range(3) b(j)"
            + " ON EXISTS (SELECT 1 FROM range(2) c(k) WHERE EXISTS"
            + " (SELECT 1 FROM range(3) d(n) WHERE d.n = c.k AND d.n = a.i AND d.n = b.j)) ORDER BY left_id";
        await AssertRowsAsync(sql, [0, 1], [0, 1]);
    }

    /// <summary>Checks each pair of projected values.</summary>
    /// <param name="sql">The query to execute.</param>
    /// <param name="left">Expected left values.</param>
    /// <param name="right">Expected right values.</param>
    /// <returns>The assertion task.</returns>
    private static async Task AssertRowsAsync(string sql, long?[] left, long?[] right)
    {
        var rows = await new Database().Current.QuerySql(sql, CancellationToken.None).ToArrayAsync();
        await Assert.That(rows.Length).IsEqualTo(left.Length);
        for (var index = 0; index < rows.Length; index++)
        {
            await Assert.That(rows[index]["left_id"]).IsEqualTo(left[index]);
            await Assert.That(rows[index]["right_id"]).IsEqualTo(right[index]);
        }
    }
}
