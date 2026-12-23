// Copyright (c) 2019-2026 Chris Pulman and contributors. All rights reserved.
// Chris Pulman and contributors licenses this file to you under the MIT license.
// See the LICENSE file in the project root for full license information.

using System.Globalization;
using System.Text;

namespace ReactiveDB.Tests;

/// <summary>Checks that SQL lowered onto the vector kernels returns exactly the row engine's results.</summary>
public sealed class SqlVectorizedEquivalenceTests
{
    /// <summary>Rows spanning three batches.</summary>
    private const int ThreeBatches = 5000;

    /// <summary>Rows of the fallback table.</summary>
    private const int FallbackRows = 300;

    /// <summary>Queries that lower, with their EXPLAIN value.</summary>
    private static readonly (string Sql, string Operators)[] Lowered =
    [
        ("SELECT COUNT(a) FILTER (WHERE a > 1) AS c FROM t", SqlVectorizedFixture.LocalAggregate),
        ("SELECT COUNT(*) AS c FROM t WHERE a + 1 > 2", SqlVectorizedFixture.FilteredAggregate),
        ("SELECT SUM(a + 1) AS s FROM t", "scan, computed input, aggregate"),
        ("SELECT k, a + 1 AS x, COUNT(*) AS c FROM t GROUP BY k, a + 1", "scan, computed input, grouped aggregate"),
        ("SELECT COUNT(*) FILTER (WHERE a > 1) AS c, COUNT(*) AS n FROM t", SqlVectorizedFixture.LocalAggregate),
        ("SELECT COUNT(*) FILTER (WHERE k IS NULL) AS c, COUNT(a) FILTER (WHERE a <= 1) AS n FROM t", SqlVectorizedFixture.LocalAggregate),
        ("SELECT COUNT(*) FILTER (WHERE a > 1) AS c FROM t WHERE k > 2", SqlVectorizedFixture.FilteredLocalAggregate),
        ("SELECT k, COUNT(*) FILTER (WHERE a > 1) AS c, COUNT(a) AS n FROM t GROUP BY k", SqlVectorizedFixture.LocalGrouped),
        ("SELECT k, COUNT(a) FILTER (WHERE a > 1) AS c FROM t WHERE k > 2 GROUP BY k", SqlVectorizedFixture.FilteredLocalGrouped),
        ("SELECT COUNT(*) AS c FROM t WHERE s < 'z'", SqlVectorizedFixture.FilteredAggregate),
        ("SELECT a FROM t WHERE s > 'w'", "scan, filter, projection"),
        ("SELECT COUNT(s) AS c FROM t", SqlVectorizedFixture.Aggregate),
        ("SELECT k, MIN(s) AS lo, MAX(s) AS hi, COUNT(s) AS c FROM t WHERE a > 0 GROUP BY k", SqlVectorizedFixture.FilteredGrouped),
        ("SELECT COUNT(*) AS c FROM t WHERE s = 'x'", SqlVectorizedFixture.FilteredAggregate),
        ("SELECT a FROM t WHERE a > 3 ORDER BY a LIMIT 3", "scan, filter, top n, projection"),
        ("SELECT COUNT(*) AS c, COUNT(a) AS ca, SUM(a) AS s, AVG(a) AS v, MIN(a) AS lo, MAX(a) AS hi FROM t", SqlVectorizedFixture.Aggregate),
        ("SELECT COUNT(b) AS c, SUM(b) AS s, AVG(b) AS v, MIN(b) AS lo, MAX(b) AS hi FROM t", SqlVectorizedFixture.Aggregate),
        ("SELECT COUNT(d) AS c, SUM(d) AS s, AVG(d) AS v FROM t", SqlVectorizedFixture.Aggregate),
        ("SELECT COUNT(d) AS c FROM t", SqlVectorizedFixture.Aggregate),
        ("SELECT MIN(d) AS lo, MAX(d) AS hi FROM t", SqlVectorizedFixture.Aggregate),
        ("SELECT COUNT(n) AS c, SUM(n) AS s, AVG(n) AS v, MIN(n) AS lo, MAX(n) AS hi FROM t", SqlVectorizedFixture.Aggregate),
        ("SELECT SUM(a) + 1 AS x, COUNT(*) * 2 AS y FROM t", SqlVectorizedFixture.Aggregate),
        ("SELECT COUNT(*) AS c, SUM(b) AS s FROM t WHERE a > 10", SqlVectorizedFixture.FilteredAggregate),
        ("SELECT COUNT(*) AS c, MIN(b) AS lo FROM t WHERE a >= -3 AND b < 100000000", SqlVectorizedFixture.FilteredAggregate),
        ("SELECT COUNT(*) AS c, MAX(a) AS hi FROM t WHERE a = 5 OR k <> 7", SqlVectorizedFixture.FilteredAggregate),
        ("SELECT COUNT(*) AS c, AVG(b) AS v FROM t WHERE (a < -30 OR a > 30) AND k BETWEEN 2 AND 6", SqlVectorizedFixture.FilteredAggregate),
        ("SELECT COUNT(*) AS c, SUM(a) AS s FROM t WHERE 10 < a AND -5 >= k", SqlVectorizedFixture.FilteredAggregate),
        ("SELECT COUNT(*) AS c FROM t WHERE a != 4 OR (b <= 0 AND g = 1)", SqlVectorizedFixture.FilteredAggregate),
        ("SELECT COUNT(*) AS c FROM t WHERE k = 1 OR k = 2 OR a < 0", SqlVectorizedFixture.FilteredAggregate),
        ("SELECT SUM(d) AS s, COUNT(d) AS c FROM t WHERE k <= 4", SqlVectorizedFixture.FilteredAggregate),
        ("SELECT k, COUNT(*) AS c, COUNT(a) AS ca, SUM(a) AS s, AVG(a) AS v, MIN(b) AS lo, MAX(b) AS hi FROM t GROUP BY k", SqlVectorizedFixture.Grouped),
        ("SELECT g, SUM(b) AS s FROM t GROUP BY g", SqlVectorizedFixture.Grouped),
        ("SELECT k, g, COUNT(*) AS c FROM t GROUP BY k, g", SqlVectorizedFixture.Grouped),
        ("SELECT k FROM t GROUP BY k", SqlVectorizedFixture.Grouped),
        ("SELECT k, SUM(a) AS s FROM t GROUP BY k HAVING SUM(a) > 100 ORDER BY s DESC LIMIT 3", SqlVectorizedFixture.Grouped),
        ("SELECT a, COUNT(*) AS c FROM t GROUP BY a ORDER BY a", SqlVectorizedFixture.Grouped),
        ("SELECT k, MIN(n) AS lo, COUNT(n) AS c FROM t GROUP BY k", SqlVectorizedFixture.Grouped),
        ("SELECT k, SUM(d) AS s FROM t GROUP BY k", SqlVectorizedFixture.Grouped),
        ("SELECT k, d, COUNT(*) AS c FROM t GROUP BY k, d", SqlVectorizedFixture.Grouped),
        ("SELECT d, COUNT(*) AS c FROM t GROUP BY d ORDER BY d LIMIT 5", SqlVectorizedFixture.Grouped),
        ("SELECT COUNT(DISTINCT d) AS c FROM t", SqlVectorizedFixture.Aggregate),
        ("SELECT k, COUNT(DISTINCT d) AS c FROM t GROUP BY k", SqlVectorizedFixture.Grouped),
        ("SELECT DISTINCT COUNT(*) AS c FROM t GROUP BY g", SqlVectorizedFixture.Grouped),
        ("SELECT k, COUNT(*) AS c, SUM(b) AS s FROM t WHERE a BETWEEN -10 AND 10 GROUP BY k", SqlVectorizedFixture.FilteredGrouped),
        ("SELECT a, b FROM t WHERE a > 3 ORDER BY a, b LIMIT 3", "scan, filter, top n, projection"),
    ];

    /// <summary>Queries that keep the row engine.</summary>
    private static readonly string[] Fallbacks =
    [
        "SELECT SUM(DISTINCT a) AS s FROM t",
        "SELECT k, s COLLATE NOCASE AS label, COUNT(*) AS c FROM t GROUP BY k, label",
        "SELECT k, COUNT(*) AS c FROM t GROUP BY ROLLUP (k)",
        "SELECT COUNT(*) AS c FROM t WHERE a > 1.5",
        "SELECT MEDIAN(a) AS m FROM t",
        "SELECT SUM(x) AS s FROM (VALUES (1), (2)) v(x)",
    ];

    /// <summary>Compares lowered queries across empty, single, sub-batch, batch-boundary and multi-batch inputs.</summary>
    /// <param name="rows">Generated rows.</param>
    /// <returns>Test completion.</returns>
    [Test]
    [Arguments(0)]
    [Arguments(1)]
    [Arguments(2047)]
    [Arguments(2048)]
    [Arguments(5000)]
    public async Task LoweredMatchesRowEngine(int rows)
    {
        var db = await SqlVectorizedFixture.CreateAsync(rows);
        foreach (var (sql, operators) in Lowered)
        {
            var result = await SqlVectorizedFixture.AssertEquivalentAsync(db, sql, operators);
            await Assert.That((sql, result.StartsWith('!'))).IsEqualTo((sql, false));
        }
    }

    /// <summary>Local filters retain empty groups and distinguish COUNT(*) from COUNT(column).</summary>
    /// <returns>Test completion.</returns>
    [Test]
    public async Task FilteredCountsKeepTheirOwnSelections()
    {
        var db = new Database();
        _ = await db.ExecuteSqlAsync("CREATE TABLE t (k INTEGER, a INTEGER)", CancellationToken.None);
        _ = await db.ExecuteSqlAsync("INSERT INTO t VALUES (NULL,NULL), (NULL,1), (0,2), (0,2), (1,NULL)", CancellationToken.None);
        const string globalSql = "SELECT COUNT(*) FILTER (WHERE a > 1) AS c, COUNT(a) FILTER (WHERE k IS NULL) AS n, COUNT(*) AS total FROM t";
        var global = await SqlVectorizedFixture.AssertEquivalentAsync(db, globalSql, SqlVectorizedFixture.LocalAggregate);
        await Assert.That(global).IsEqualTo("c=Int64:2;n=Int64:1;total=Int64:5;\n");

        const string groupedSql = "SELECT k, COUNT(*) FILTER (WHERE a > 1) AS c, COUNT(*) AS n FROM t GROUP BY k";
        var grouped = await SqlVectorizedFixture.AssertEquivalentAsync(db, groupedSql, SqlVectorizedFixture.LocalGrouped);
        string[] expected = ["k=:;c=Int64:0;n=Int64:2;", "k=Int32:0;c=Int64:2;n=Int64:2;", "k=Int32:1;c=Int64:0;n=Int64:1;"];
        await Assert.That(grouped.Split('\n', StringSplitOptions.RemoveEmptyEntries)).IsEquivalentTo(expected);
    }

    /// <summary>Cyclic inputs exercise duplicate and null doubles in grouped and distinct reductions.</summary>
    /// <param name="seed">Series offset.</param>
    /// <returns>Test completion.</returns>
    [Test]
    [Arguments(17)]
    [Arguments(91)]
    [Arguments(2026)]
    public async Task CyclicDoubleGroupsAndDistinctCountsMatchRowEngine(int seed)
    {
        const int rowCount = 257;
        const int nullFrequency = 7;
        const int valueLimit = 12;
        const int groupCount = 4;
        var db = new Database();
        _ = await db.ExecuteSqlAsync("CREATE TABLE t (d DOUBLE, k INTEGER)", CancellationToken.None);
        var insert = new StringBuilder("INSERT INTO t VALUES ");
        for (var index = 0; index < rowCount; index++)
        {
            if (index > 0)
            {
                _ = insert.Append(',');
            }

            var value = (index + seed) % nullFrequency == 0
                ? "NULL"
                : string.Create(CultureInfo.InvariantCulture, $"{((index + seed) % (valueLimit + valueLimit)) - valueLimit}.25");
            _ = insert.Append('(').Append(value).Append(',')
                .Append((((index / nullFrequency) + seed) % groupCount).ToString(CultureInfo.InvariantCulture)).Append(')');
        }

        _ = await db.ExecuteSqlAsync(insert.ToString(), CancellationToken.None);
        (string Sql, string Operators)[] queries =
        [
            ("SELECT d, COUNT(*) AS c FROM t GROUP BY d ORDER BY d", SqlVectorizedFixture.Grouped),
            ("SELECT k, d, COUNT(*) AS c FROM t GROUP BY k, d ORDER BY k, d", SqlVectorizedFixture.Grouped),
            ("SELECT COUNT(DISTINCT d) AS c, COUNT(d) AS n FROM t", SqlVectorizedFixture.Aggregate),
            ("SELECT COUNT(DISTINCT d) AS c FROM t WHERE k > 1", SqlVectorizedFixture.FilteredAggregate),
            ("SELECT k, COUNT(DISTINCT d) AS c FROM t GROUP BY k ORDER BY k", SqlVectorizedFixture.Grouped),
            ("SELECT k, COUNT(DISTINCT d) AS c FROM t WHERE k > 1 GROUP BY k ORDER BY k", SqlVectorizedFixture.FilteredGrouped),
        ];
        foreach (var (sql, operators) in queries)
        {
            var result = await SqlVectorizedFixture.AssertEquivalentAsync(db, sql, operators);
            await Assert.That((sql, result.StartsWith('!'))).IsEqualTo((sql, false));
        }
    }

    /// <summary>Unsupported shapes report no lowering and keep their results.</summary>
    /// <returns>Test completion.</returns>
    [Test]
    public async Task FallbacksMatchRowEngine()
    {
        var db = await SqlVectorizedFixture.CreateAsync(FallbackRows);
        foreach (var sql in Fallbacks)
        {
            var result = await SqlVectorizedFixture.AssertEquivalentAsync(db, sql, SqlVectorizedFixture.None);
            await Assert.That((sql, result.StartsWith('!'))).IsEqualTo((sql, false));
        }
    }

    /// <summary>Exact 64-bit sums beyond the long range, and DOUBLE inputs the decimal sum rejects, behave as on the row engine.</summary>
    /// <returns>Test completion.</returns>
    [Test]
    public async Task OverflowEdgesMatchRowEngine()
    {
        var db = new Database();
        _ = await db.ExecuteSqlAsync("CREATE TABLE t (b BIGINT, d DOUBLE, k BIGINT)", CancellationToken.None);
        _ = await db.ExecuteSqlAsync(
            "INSERT INTO t VALUES (9223372036854775807, 1, 1), (9223372036854775807, 2, 1), (9223372036854775807, NULL, 2), (-9223372036854775807, 3, 2)",
            CancellationToken.None);
        var sum = await SqlVectorizedFixture.AssertEquivalentAsync(db, "SELECT SUM(b) AS s, AVG(b) AS v, MIN(b) AS lo, MAX(b) AS hi FROM t", SqlVectorizedFixture.Aggregate);
        await Assert.That(sum).StartsWith("s=Decimal:18446744073709551614;");
        _ = await SqlVectorizedFixture.AssertEquivalentAsync(db, "SELECT k, SUM(b) AS s, AVG(b) AS v FROM t GROUP BY k", SqlVectorizedFixture.Grouped);
        _ = await db.ExecuteSqlAsync("INSERT INTO t VALUES (0, CAST('NaN' AS DOUBLE), 3), (0, 1e300, 3)", CancellationToken.None);
        _ = await SqlVectorizedFixture.AssertEquivalentAsync(db, "SELECT SUM(d) AS s FROM t", SqlVectorizedFixture.Aggregate);
        _ = await SqlVectorizedFixture.AssertEquivalentAsync(db, "SELECT AVG(d) AS s FROM t WHERE k = 1", SqlVectorizedFixture.FilteredAggregate);
        _ = await SqlVectorizedFixture.AssertEquivalentAsync(db, "SELECT COUNT(d) AS c FROM t", SqlVectorizedFixture.Aggregate);
        var failure = await SqlVectorizedFixture.RunAsync(db, "SELECT SUM(d) AS s FROM t", true, VectorExecution.Vector);
        await Assert.That(failure).IsEqualTo("!OverflowException");
    }

    /// <summary>EXPLAIN reports the lowering; EXPLAIN ANALYZE also reports the batches that ran.</summary>
    /// <returns>Test completion.</returns>
    [Test]
    public async Task ExplainShowsVectorizedOperators()
    {
        const string Batches = "vectorized_batches";
        var db = await SqlVectorizedFixture.CreateAsync(ThreeBatches);
        const string query = "SELECT k, SUM(a) AS s FROM t WHERE a > 0 GROUP BY k";
        await Assert.That(await SqlVectorizedFixture.PlanAsync(db, $"EXPLAIN {query}", "source_rows")).IsNull();
        await Assert.That(await SqlVectorizedFixture.PlanAsync(db, $"EXPLAIN ANALYZE {query}", "source_rows")).IsEqualTo(ThreeBatches.ToString(System.Globalization.CultureInfo.InvariantCulture));
        await Assert.That(await SqlVectorizedFixture.PlanAsync(db, $"EXPLAIN {query}", SqlVectorizedFixture.Vectorized)).IsEqualTo(SqlVectorizedFixture.FilteredGrouped);
        await Assert.That(await SqlVectorizedFixture.PlanAsync(db, $"EXPLAIN {query}", Batches)).IsNull();
        await Assert.That(await SqlVectorizedFixture.PlanAsync(db, $"EXPLAIN ANALYZE {query}", SqlVectorizedFixture.Vectorized)).IsEqualTo(SqlVectorizedFixture.FilteredGrouped);
        await Assert.That(await SqlVectorizedFixture.PlanAsync(db, $"EXPLAIN ANALYZE {query}", Batches)).IsEqualTo("3");
        await Assert.That(await SqlVectorizedFixture.PlanAsync(db, "EXPLAIN ANALYZE SELECT SUM(d) AS s FROM t", Batches)).IsEqualTo("3");
        await Assert.That(await SqlVectorizedFixture.PlanAsync(db, "EXPLAIN ANALYZE SELECT MIN(d) AS s FROM t", SqlVectorizedFixture.Vectorized)).IsEqualTo(SqlVectorizedFixture.Aggregate);
        await Assert.That(await SqlVectorizedFixture.PlanAsync(db, "EXPLAIN ANALYZE SELECT MIN(d) AS s FROM t", Batches)).IsEqualTo("3");
        var empty = await SqlVectorizedFixture.CreateAsync(0);
        await Assert.That(await SqlVectorizedFixture.PlanAsync(empty, "EXPLAIN ANALYZE SELECT COUNT(*) AS c FROM t", Batches)).IsEqualTo("0");
    }
}
