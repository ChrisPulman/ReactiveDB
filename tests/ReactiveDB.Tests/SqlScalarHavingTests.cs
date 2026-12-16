// Copyright (c) 2019-2026 Chris Pulman and contributors. All rights reserved.
// Chris Pulman and contributors licenses this file to you under the MIT license.
// See the LICENSE file in the project root for full license information.

namespace ReactiveDB.Tests;

/// <summary>Tests scalar expressions over aggregates in HAVING clauses.</summary>
public sealed class SqlScalarHavingTests
{
    /// <summary>The expected aggregate value.</summary>
    private const decimal Six = 6M;

    /// <summary>The expected count of two rows.</summary>
    private const long Two = 2L;

    /// <summary>Filters groups using arithmetic across multiple aggregates.</summary>
    /// <returns>The test task.</returns>
    [Test]
    public async Task ArithmeticAcrossAggregatesFiltersGroups()
    {
        const string sql = "SELECT g, SUM(i) AS total FROM (VALUES ('a', 1), ('a', 2), ('b', 3), ('b', 3)) AS t(g, i) GROUP BY g HAVING SUM(i) + COUNT(*) > 6";
        var rows = await ReadRowsAsync(sql);
        await Assert.That(rows.Count).IsEqualTo(1);
        await Assert.That(rows[0]["g"]).IsEqualTo("b");
        await Assert.That(rows[0]["total"]).IsEqualTo(Six);
    }

    /// <summary>Evaluates an aggregate of a computed argument even when it is not projected.</summary>
    /// <returns>The test task.</returns>
    [Test]
    public async Task HiddenAggregateOfExpressionFiltersGroups()
    {
        const string sql = "SELECT g FROM (VALUES ('a', 1), ('a', 2), ('b', 3), ('b', 4)) AS t(g, i) GROUP BY g HAVING SUM(i * i) > 10";
        var rows = await ReadRowsAsync(sql);
        await Assert.That(rows.Count).IsEqualTo(1);
        await Assert.That(rows[0]["g"]).IsEqualTo("b");
        await Assert.That(rows[0].Count).IsEqualTo(1);
    }

    /// <summary>Counts distinct computed arguments in a hidden aggregate.</summary>
    /// <returns>The test task.</returns>
    [Test]
    public async Task HiddenDistinctComputedAggregateFiltersGroups()
    {
        const string sql = "SELECT g, COUNT(*) AS n FROM (VALUES ('a', 1), ('a', 3), ('b', 1), ('b', 2)) AS t(g, i) GROUP BY g HAVING COUNT(DISTINCT i % 2) = 2";
        var rows = await ReadRowsAsync(sql);
        await Assert.That(rows.Count).IsEqualTo(1);
        await Assert.That(rows[0]["g"]).IsEqualTo("b");
        await Assert.That(rows[0]["n"]).IsEqualTo(Two);
    }

    /// <summary>Evaluates nested scalar functions with aggregate arguments.</summary>
    /// <returns>The test task.</returns>
    [Test]
    public async Task NestedScalarFunctionsFilterGroups()
    {
        const string sql = "SELECT g FROM (VALUES ('a', -1), ('a', -2), ('b', -4), ('b', -3)) AS t(g, i) GROUP BY g HAVING ABS(COALESCE(SUM(i), 0)) > 5";
        var rows = await ReadRowsAsync(sql);
        await Assert.That(rows.Count).IsEqualTo(1);
        await Assert.That(rows[0]["g"]).IsEqualTo("b");
    }

    /// <summary>Resolves projected aggregate aliases inside arithmetic expressions.</summary>
    /// <returns>The test task.</returns>
    [Test]
    public async Task AggregateAliasInExpressionFiltersGroups()
    {
        const string sql = "SELECT g, SUM(i) AS total FROM (VALUES ('a', 1), ('a', 2), ('b', 3), ('b', 3)) AS t(g, i) GROUP BY g HAVING total + 1 > 5";
        var rows = await ReadRowsAsync(sql);
        await Assert.That(rows.Count).IsEqualTo(1);
        await Assert.That(rows[0]["g"]).IsEqualTo("b");
        await Assert.That(rows[0]["total"]).IsEqualTo(Six);
    }

    /// <summary>Applies null selection to aggregates over an empty global group.</summary>
    /// <returns>The test task.</returns>
    [Test]
    public async Task EmptyGlobalGroupUsesCoalesce()
    {
        const string acceptedSql = "SELECT COUNT(*) AS n FROM range(0) AS t(i) HAVING COALESCE(SUM(i * i), 0) + COUNT(*) = 0";
        const string rejectedSql = "SELECT COUNT(*) AS n FROM range(0) AS t(i) HAVING COALESCE(SUM(i * i), 0) + COUNT(*) > 0";
        var accepted = await ReadRowsAsync(acceptedSql);
        var rejected = await ReadRowsAsync(rejectedSql);
        await Assert.That(accepted.Count).IsEqualTo(1);
        await Assert.That(accepted[0]["n"]).IsEqualTo(0L);
        await Assert.That(rejected.Count).IsEqualTo(0);
    }

    /// <summary>Reads query rows without LINQ.</summary>
    /// <param name="sql">The SQL query.</param>
    /// <returns>The query rows.</returns>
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
