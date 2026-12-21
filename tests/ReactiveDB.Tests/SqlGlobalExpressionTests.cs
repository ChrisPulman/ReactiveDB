// Copyright (c) 2019-2026 Chris Pulman and contributors. All rights reserved.
// Chris Pulman and contributors licenses this file to you under the MIT license.
// See the LICENSE file in the project root for full license information.

namespace ReactiveDB.Tests;

/// <summary>Exercises scalar projections of global SQL aggregates.</summary>
public sealed class SqlGlobalExpressionTests
{
    /// <summary>The expected sum of doubled integers from zero through four.</summary>
    private const decimal DoubledSum = 20M;

    /// <summary>Average series value.</summary>
    private const double Mean = 2D;

    /// <summary>Sum of the input series.</summary>
    private const decimal Sum = 10M;

    /// <summary>Sum plus row count.</summary>
    private const decimal Score = 15M;

    /// <summary>Combines two aggregate results with arithmetic.</summary>
    /// <returns>The test task.</returns>
    [Test]
    public async Task DividesSumByCount()
    {
        const string sql = "SELECT SUM(i) / COUNT(*) AS mean FROM range(5) AS t(i)";
        var rows = await ReadRowsAsync(sql);
        await Assert.That(rows.Count).IsEqualTo(1);
        await Assert.That(rows[0]["mean"]).IsEqualTo(Mean);
    }

    /// <summary>Uses repeated aggregate calls alongside a direct aggregate projection.</summary>
    /// <returns>The test task.</returns>
    [Test]
    public async Task RepeatedAggregatesProduceIndependentColumns()
    {
        const string sql = "SELECT SUM(i) AS total, SUM(i) + SUM(i) AS doubled FROM range(5) AS t(i)";
        var rows = await ReadRowsAsync(sql);
        await Assert.That(rows.Count).IsEqualTo(1);
        await Assert.That(rows[0]["total"]).IsEqualTo(Sum);
        await Assert.That(rows[0]["doubled"]).IsEqualTo(DoubledSum);
    }

    /// <summary>Combines nested scalar functions with aggregate expressions.</summary>
    /// <returns>The test task.</returns>
    [Test]
    public async Task FunctionsWrapComputedAggregateResults()
    {
        const string sql = "SELECT ABS(COALESCE(SUM(i * -1), 0)) + COUNT(*) AS result FROM range(5) AS t(i)";
        var rows = await ReadRowsAsync(sql);
        await Assert.That(rows.Count).IsEqualTo(1);
        await Assert.That(rows[0]["result"]).IsEqualTo(Score);
    }

    /// <summary>Preserves SQL null behavior for aggregate expressions over an empty input.</summary>
    /// <returns>The test task.</returns>
    [Test]
    public async Task EmptyInputProducesOneComputedRow()
    {
        const string sql = "SELECT SUM(i) + 1 AS missing, COALESCE(SUM(i), 0) AS fallback, COUNT(*) + 1 AS count_plus_one FROM range(0) AS t(i)";
        var rows = await ReadRowsAsync(sql);
        await Assert.That(rows.Count).IsEqualTo(1);
        await Assert.That(rows[0]["missing"]).IsNull();
        await Assert.That(rows[0]["fallback"]).IsEqualTo(Int128.Zero);
        await Assert.That(rows[0]["count_plus_one"]).IsEqualTo(1L);
    }

    /// <summary>Checks case-sensitive literal arguments in repeated reductions.</summary>
    /// <returns>The test task.</returns>
    [Test]
    public async Task DistinctLiteralArguments()
    {
        const string sql = "SELECT MIN('A') || MIN('a') AS letters FROM range(1)";
        var rows = await ReadRowsAsync(sql);
        await Assert.That(rows[0]["letters"]).IsEqualTo("Aa");
    }

    /// <summary>Ensures quoted aggregate names do not collapse the input.</summary>
    /// <returns>The test task.</returns>
    [Test]
    public async Task QuotedFunctionName()
    {
        const int expected = 2;
        var rows = await ReadRowsAsync("SELECT 'it''s COUNT(*)' AS label FROM range(2)");
        await Assert.That(rows.Count).IsEqualTo(expected);
    }

    /// <summary>Collects snapshot query results.</summary>
    /// <param name="sql">The SQL query.</param>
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
