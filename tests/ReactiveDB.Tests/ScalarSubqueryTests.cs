// Copyright (c) 2019-2026 Chris Pulman and contributors. All rights reserved.
// Chris Pulman and contributors licenses this file to you under the MIT license.
// See the LICENSE file in the project root for full license information.

namespace ReactiveDB.Tests;

/// <summary>Exercises uncorrelated scalar SQL subqueries.</summary>
public sealed class ScalarSubqueryTests
{
    /// <summary>Output column name.</summary>
    private const string Result = "result";

    /// <summary>The second input value.</summary>
    private const int Two = 2;

    /// <summary>The third input value.</summary>
    private const int Three = 3;

    /// <summary>Evaluates a scalar subquery as an arithmetic operand for each outer row.</summary>
    /// <returns>The test task.</returns>
    [Test]
    public async Task ProjectionArithmeticUsesScalarValue()
    {
        const long expected = 5;
        var rows = await ReadRowsAsync("SELECT i + (SELECT MAX(j) FROM range(4) AS t(j)) AS result FROM range(3) AS s(i) ORDER BY i");
        await Assert.That(rows.Count).IsEqualTo(Three);
        await Assert.That(rows[0][Result]).IsEqualTo((long)Three);
        await Assert.That(rows[Two][Result]).IsEqualTo(expected);
    }

    /// <summary>Filters rows by an aggregate calculated in a scalar subquery.</summary>
    /// <returns>The test task.</returns>
    [Test]
    public async Task WhereComparesWithAggregateScalar()
    {
        var rows = await ReadRowsAsync("SELECT i FROM range(4) AS t(i) WHERE i > (SELECT AVG(j) FROM range(4) AS s(j)) ORDER BY i");
        await Assert.That(rows.Count).IsEqualTo(Two);
        await Assert.That(rows[0]["i"]).IsEqualTo((long)Two);
        await Assert.That(rows[1]["i"]).IsEqualTo((long)Three);
    }

    /// <summary>Evaluates nested and repeated scalar subqueries independently.</summary>
    /// <returns>The test task.</returns>
    [Test]
    public async Task NestedAndRepeatedScalars()
    {
        const int expected = 4;
        var rows = await ReadRowsAsync("SELECT (SELECT (SELECT 2)) + (SELECT 2) AS result");
        await Assert.That(rows.Count).IsEqualTo(1);
        await Assert.That(rows[0][Result]).IsEqualTo(expected);
    }

    /// <summary>Resolves a CTE from inside a scalar subquery.</summary>
    /// <returns>The test task.</returns>
    [Test]
    public async Task ScalarReadsCommonTableExpression()
    {
        var rows = await ReadRowsAsync("WITH chosen AS (SELECT i FROM range(3) AS t(i)) SELECT (SELECT MAX(i) FROM chosen) AS result");
        await Assert.That(rows.Count).IsEqualTo(1);
        await Assert.That(rows[0][Result]).IsEqualTo((long)Two);
    }

    /// <summary>Returns null when a scalar subquery produces no rows.</summary>
    /// <returns>The test task.</returns>
    [Test]
    public async Task EmptyScalarProducesNull()
    {
        var rows = await ReadRowsAsync("SELECT (SELECT i FROM range(0) AS t(i)) AS result");
        await Assert.That(rows.Count).IsEqualTo(1);
        await Assert.That(rows[0][Result]).IsNull();
    }

    /// <summary>Rejects scalar subqueries that project more than one column.</summary>
    /// <returns>The test task.</returns>
    [Test]
    public async Task MultipleColumnsThrowFormatException() =>
        await Assert.That(static async () => await ReadRowsAsync("SELECT (SELECT 1 AS a, 2 AS b) AS result")).Throws<FormatException>();

    /// <summary>Rejects scalar subqueries that produce more than one row.</summary>
    /// <returns>The test task.</returns>
    [Test]
    public async Task MultipleRowsThrowInvalidOperationException() =>
        await Assert.That(static async () => await ReadRowsAsync("SELECT (SELECT i FROM range(2) AS t(i)) AS result")).Throws<InvalidOperationException>();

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
