// Copyright (c) 2019-2026 Chris Pulman and contributors. All rights reserved.
// Chris Pulman and contributors licenses this file to you under the MIT license.
// See the LICENSE file in the project root for full license information.

namespace ReactiveDB.Tests;

/// <summary>Exercises computed SQL projections and aggregates over generated integer series.</summary>
public sealed class SqlComputedTests
{
    /// <summary>Projected parity column.</summary>
    private const string ParityColumn = "parity";

    /// <summary>Projected squares column.</summary>
    private const string SquaresColumn = "squares";

    /// <summary>The number two.</summary>
    private const int Two = 2;

    /// <summary>The number three.</summary>
    private const int Three = 3;

    /// <summary>The number four.</summary>
    private const int Four = 4;

    /// <summary>The number nine.</summary>
    private const long Nine = 9L;

    /// <summary>The number sixteen.</summary>
    private const long Sixteen = 16L;

    /// <summary>The sum of odd squares below five.</summary>
    private const decimal OddSquares = 10M;

    /// <summary>The sum of even squares below five.</summary>
    private const decimal EvenSquares = 20M;

    /// <summary>The sum of the squares from zero through four.</summary>
    private const decimal SumOfSquares = 30M;

    /// <summary>The mean of the integers from one through five.</summary>
    private const decimal Mean = 3M;

    /// <summary>Evaluates aggregate arguments for each generated value.</summary>
    /// <param name="source">A generated series containing zero through four.</param>
    /// <returns>The test task.</returns>
    [Test]
    [Arguments("range(5)")]
    [Arguments("generate_series(0, 4)")]
    public async Task ComputedAggregatesEvaluateEachRow(string source)
    {
        var rows = await Query($"SELECT SUM(i * i) AS squares, AVG(i + 1) AS mean, COUNT(DISTINCT i % 2) AS parity_count, MIN(i - 2) AS lo, MAX(i * 2) AS hi FROM {source} AS t(i)");
        await Assert.That(rows.Count).IsEqualTo(1);
        await Assert.That(rows[0][SquaresColumn]).IsEqualTo(SumOfSquares);
        await Assert.That(rows[0]["mean"]).IsEqualTo(Mean);
        await Assert.That(rows[0]["parity_count"]).IsEqualTo((long)Two);
        await Assert.That(rows[0]["lo"]).IsEqualTo(-(long)Two);
        await Assert.That(rows[0]["hi"]).IsEqualTo((long)(Four * Two));
    }

    /// <summary>Preserves empty aggregate results for expressions.</summary>
    /// <returns>The test task.</returns>
    [Test]
    public async Task EmptySeriesComputedAggregates()
    {
        const string sql = "SELECT SUM(i * i) AS squares, AVG(i + 1) AS mean, COUNT(DISTINCT i % 2) AS parity_count, MIN(i - 2) AS lo, MAX(i * 2) AS hi FROM range(0) AS t(i)";
        var rows = await Query(sql);
        await Assert.That(rows.Count).IsEqualTo(1);
        await Assert.That(rows[0][SquaresColumn]).IsNull();
        await Assert.That(rows[0]["mean"]).IsNull();
        await Assert.That(rows[0]["parity_count"]).IsEqualTo(0L);
        await Assert.That(rows[0]["lo"]).IsNull();
        await Assert.That(rows[0]["hi"]).IsNull();
    }

    /// <summary>Groups by a computed projected expression and orders the resulting aliases.</summary>
    /// <returns>The test task.</returns>
    [Test]
    public async Task GroupByAllUsesComputedProjection()
    {
        const string sql = "SELECT i % 2 AS parity, COUNT(*) AS n, SUM(i * i) AS squares FROM range(5) AS t(i) GROUP BY ALL ORDER BY parity DESC";
        var rows = await Query(sql);
        await Assert.That(rows.Count).IsEqualTo(Two);
        await Assert.That(rows[0][ParityColumn]).IsEqualTo(1L);
        await Assert.That(rows[0]["n"]).IsEqualTo((long)Two);
        await Assert.That(rows[0][SquaresColumn]).IsEqualTo(OddSquares);
        await Assert.That(rows[1][ParityColumn]).IsEqualTo(0L);
        await Assert.That(rows[1]["n"]).IsEqualTo((long)Three);
        await Assert.That(rows[1][SquaresColumn]).IsEqualTo(EvenSquares);
    }

    /// <summary>Removes duplicate computed projections before sorting by their alias.</summary>
    /// <returns>The test task.</returns>
    [Test]
    public async Task DistinctComputedProjectionOrdersByAlias()
    {
        const string sql = "SELECT DISTINCT i % 2 AS parity FROM generate_series(0, 4) AS t(i) ORDER BY parity DESC";
        var rows = await Query(sql);
        await Assert.That(rows.Count).IsEqualTo(Two);
        await Assert.That(rows[0][ParityColumn]).IsEqualTo(1L);
        await Assert.That(rows[1][ParityColumn]).IsEqualTo(0L);
    }

    /// <summary>Sorts scalar computed values by their projected alias.</summary>
    /// <returns>The test task.</returns>
    [Test]
    public async Task ComputedProjectionOrdersByAlias()
    {
        const string sql = "SELECT i * i AS square FROM range(1, 5) AS t(i) ORDER BY square DESC";
        var rows = await Query(sql);
        long[] expected = [Sixteen, Nine, Four, 1L];
        await Assert.That(rows.Count).IsEqualTo(expected.Length);
        for (var index = 0; index < rows.Count; index++)
        {
            await Assert.That(rows[index]["square"]).IsEqualTo(expected[index]);
        }
    }

    /// <summary>Collects the rows returned by a snapshot query.</summary>
    /// <param name="sql">The SQL query to execute.</param>
    /// <returns>The query rows.</returns>
    private static async Task<List<IReadOnlyDictionary<string, object?>>> Query(string sql)
    {
        var rows = new List<IReadOnlyDictionary<string, object?>>();
        await foreach (var row in new Database().Current.QuerySql(sql, CancellationToken.None))
        {
            rows.Add(row);
        }

        return rows;
    }
}
