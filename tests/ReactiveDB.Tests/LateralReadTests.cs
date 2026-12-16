// Copyright (c) 2019-2026 Chris Pulman and contributors. All rights reserved.
// Chris Pulman and contributors licenses this file to you under the MIT license.
// See the LICENSE file in the project root for full license information.

namespace ReactiveDB.Tests;

/// <summary>Exercises correlated derived relations in read queries.</summary>
public sealed class LateralReadTests
{
    /// <summary>The second input value.</summary>
    private const long Two = 2;

    /// <summary>The third input value.</summary>
    private const long Three = 3;

    /// <summary>Expands a lateral relation independently for each input row.</summary>
    /// <returns>The test task.</returns>
    [Test]
    public async Task CrossJoinLateral()
    {
        const string sql = "SELECT a.i AS left_id, b.j AS right_id FROM range(3) a(i) CROSS JOIN LATERAL (SELECT c.j FROM range(3) c(j) WHERE c.j < a.i) b ORDER BY left_id, right_id";
        await AssertRowsAsync(sql, [1, Two, Two], [0, 0, 1]);
    }

    /// <summary>Supports a lateral relation after a comma.</summary>
    /// <returns>The test task.</returns>
    [Test]
    public async Task CommaLateral()
    {
        const string sql = "SELECT a.i AS left_id, b.j AS right_id FROM range(3) a(i), LATERAL (SELECT c.j FROM range(3) c(j) WHERE c.j < a.i) b ORDER BY left_id, right_id";
        await AssertRowsAsync(sql, [1, Two, Two], [0, 0, 1]);
    }

    /// <summary>Recognizes correlation in an implicit lateral cross join.</summary>
    /// <returns>The test task.</returns>
    [Test]
    public async Task CorrelatedCrossJoinWithoutLateralKeyword()
    {
        const string sql = "SELECT a.i AS left_id, b.j AS right_id FROM range(3) a(i) CROSS JOIN (SELECT c.j FROM range(3) c(j) WHERE c.j < a.i) b ORDER BY left_id, right_id";
        await AssertRowsAsync(sql, [1, Two, Two], [0, 0, 1]);
    }

    /// <summary>Applies an inner join predicate to correlated rows.</summary>
    /// <returns>The test task.</returns>
    [Test]
    public async Task InnerJoinFiltersCorrelatedRows()
    {
        const string sql = "SELECT a.i AS left_id, b.j AS right_id FROM range(4) a(i) INNER JOIN LATERAL (SELECT c.j FROM range(3) c(j) WHERE c.j < a.i) b ON b.j = 1 ORDER BY left_id, right_id";
        await AssertRowsAsync(sql, [Two, Three], [1, 1]);
    }

    /// <summary>Preserves rows when the relation is empty or its rows fail the join predicate.</summary>
    /// <returns>The test task.</returns>
    [Test]
    public async Task LeftJoinPreservesUnmatchedRows()
    {
        const string sql = "SELECT a.i AS left_id, b.j AS right_id FROM range(3) a(i) LEFT JOIN LATERAL (SELECT c.j FROM range(3) c(j) WHERE c.j < a.i) b ON b.j = 1 ORDER BY left_id, right_id";
        await AssertRowsAsync(sql, [0, 1, Two], [null, null, 1]);
    }

    /// <summary>Applies ordering and limit separately to each correlated input.</summary>
    /// <returns>The test task.</returns>
    [Test]
    public async Task OrderedLimitIsPerInput()
    {
        const string sql = "SELECT a.i AS left_id, b.j AS right_id FROM range(4) a(i) LEFT JOIN LATERAL (SELECT c.j FROM range(3) c(j) WHERE c.j < a.i "
            + "ORDER BY c.j DESC LIMIT 1) b ON TRUE ORDER BY left_id";
        await AssertRowsAsync(sql, [0, 1, Two, Three], [null, 0, 1, Two]);
    }

    /// <summary>Checks both columns and the number of result rows.</summary>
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
