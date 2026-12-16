// Copyright (c) 2019-2026 Chris Pulman and contributors. All rights reserved.
// Chris Pulman and contributors licenses this file to you under the MIT license.
// See the LICENSE file in the project root for full license information.

namespace ReactiveDB.Tests;

/// <summary>Exercises aggregate FILTER clauses on global results.</summary>
public sealed class SqlGlobalFilterTests
{
    /// <summary>Total column name.</summary>
    private const string TotalColumn = "total";

    /// <summary>The sum of odd integers below five.</summary>
    private const decimal OddSum = 4M;

    /// <summary>The sum of even integers below five.</summary>
    private const decimal EvenSum = 6M;

    /// <summary>The number of even integers below five.</summary>
    private const long EvenCount = 3L;

    /// <summary>The number of integers in the input series.</summary>
    private const long TotalCount = 5L;

    /// <summary>The number of non-null values in the test input.</summary>
    private const long NonNullCount = 2L;

    /// <summary>The expected sum of selected squared values.</summary>
    private const decimal SquareSum = 20M;

    /// <summary>Applies different filters to separate aggregate calls.</summary>
    /// <returns>The test task.</returns>
    [Test]
    public async Task SeparateFiltersAndUnfilteredAggregate()
    {
        const string sql = "SELECT SUM(i) FILTER (WHERE i % 2 = 1) AS odd_sum, SUM(i) FILTER (i % 2 = 0) AS even_sum, COUNT(*) FILTER (WHERE i % 2 = 0) AS even_count, COUNT(*) AS total"
            + " FROM range(5) t(i)";
        var rows = await ReadRowsAsync(sql);
        await Assert.That(rows.Count).IsEqualTo(1);
        await Assert.That(rows[0]["odd_sum"]).IsEqualTo(OddSum);
        await Assert.That(rows[0]["even_sum"]).IsEqualTo(EvenSum);
        await Assert.That(rows[0]["even_count"]).IsEqualTo(EvenCount);
        await Assert.That(rows[0][TotalColumn]).IsEqualTo(TotalCount);
    }

    /// <summary>Checks filtering and aggregate null handling independently.</summary>
    /// <returns>The test task.</returns>
    [Test]
    public async Task NullInputsAndUnknownPredicates()
    {
        const string sql = "SELECT COUNT(*) FILTER (WHERE x IS NULL) AS null_rows, COUNT(x) FILTER (TRUE) AS non_null,"
            + " SUM(x) FILTER (x IS NOT NULL) AS total, COUNT(*) FILTER (x = NULL) AS unknown_rows"
            + " FROM (VALUES (1), (NULL), (3)) AS t(x)";
        var rows = await ReadRowsAsync(sql);
        await Assert.That(rows.Count).IsEqualTo(1);
        await Assert.That(rows[0]["null_rows"]).IsEqualTo(1L);
        await Assert.That(rows[0]["non_null"]).IsEqualTo(NonNullCount);
        await Assert.That(rows[0][TotalColumn]).IsEqualTo(OddSum);
        await Assert.That(rows[0]["unknown_rows"]).IsEqualTo(0L);
    }

    /// <summary>Uses a predicate and aggregate argument that both contain arithmetic.</summary>
    /// <returns>The test task.</returns>
    [Test]
    public async Task ComputedArgumentAndPredicate()
    {
        const string sql = "SELECT SUM(i * i) FILTER (WHERE (i + 1) % 2 = 1) AS squares FROM range(5) t(i)";
        var rows = await ReadRowsAsync(sql);
        await Assert.That(rows.Count).IsEqualTo(1);
        await Assert.That(rows[0]["squares"]).IsEqualTo(SquareSum);
    }

    /// <summary>Preserves empty-input aggregate results when a filter is present.</summary>
    /// <returns>The test task.</returns>
    [Test]
    public async Task EmptyInputRetainsGlobalRow()
    {
        const string sql = "SELECT COUNT(*) FILTER (WHERE i > 0) AS count_value, SUM(i) FILTER (i > 0) AS sum_value FROM range(0) t(i)";
        var rows = await ReadRowsAsync(sql);
        await Assert.That(rows.Count).IsEqualTo(1);
        await Assert.That(rows[0]["count_value"]).IsEqualTo(0L);
        await Assert.That(rows[0]["sum_value"]).IsNull();
    }

    /// <summary>Combines filtered reductions in a scalar expression.</summary>
    /// <returns>The test task.</returns>
    [Test]
    public async Task FilteredReductionsInArithmetic()
    {
        const string sql = "SELECT SUM(i) FILTER (WHERE i % 2 = 1) + SUM(i) FILTER (WHERE i % 2 = 0) AS total FROM range(5) t(i)";
        const decimal expected = 10M;
        var rows = await ReadRowsAsync(sql);
        await Assert.That(rows[0][TotalColumn]).IsEqualTo(expected);
    }

    /// <summary>Counts rows using the zero-argument form and a nested predicate.</summary>
    /// <returns>The test task.</returns>
    [Test]
    public async Task EmptyCountArguments()
    {
        const string sql = "SELECT count( ) AS all_rows, COUNT() FILTER (WHERE i IN (0, 2, 4)) AS even FROM range(5) t(i)";
        var rows = await ReadRowsAsync(sql);
        await Assert.That(rows[0]["all_rows"]).IsEqualTo(TotalCount);
        await Assert.That(rows[0]["even"]).IsEqualTo(EvenCount);
    }

    /// <summary>Reads the query rows.</summary>
    /// <param name="sql">The SQL statement.</param>
    /// <returns>The collected rows.</returns>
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
