// Copyright (c) 2019-2026 Chris Pulman and contributors. All rights reserved.
// Chris Pulman and contributors licenses this file to you under the MIT license.
// See the LICENSE file in the project root for full license information.

using System.Globalization;
using System.Text;

namespace ReactiveDB.Tests;

/// <summary>Compares tuple grouping, reductions and ordering on row, scalar batch and vector execution.</summary>
public sealed class SqlVectorizedV1Tests
{
    /// <summary>Checks the specified nullable INTEGER and TEXT tuple and its exact result bag.</summary>
    /// <returns>Test completion.</returns>
    [Test]
    public async Task NullableTuplesKeepCountsAndDistinctValues()
    {
        var db = new Database();
        _ = await db.ExecuteSqlAsync("CREATE TABLE t (i INTEGER, s TEXT, v INTEGER)", default);
        const string sql = "SELECT i, s, COUNT(*) AS n, SUM(v) AS total, COUNT(DISTINCT v) AS distinct_n FROM t GROUP BY i, s";
        await Assert.That(await SqlVectorizedFixture.AssertEquivalentAsync(db, sql, SqlVectorizedFixture.Grouped)).IsEqualTo(string.Empty);
        _ = await db.ExecuteSqlAsync("INSERT INTO t VALUES (1,'a',2), (1,'a',3), (1,NULL,4), (NULL,'a',5), (NULL,NULL,6)", default);
        var result = await SqlVectorizedFixture.AssertEquivalentAsync(db, sql, SqlVectorizedFixture.Grouped);
        string[] expected =
        [
            "i=Int32:1;s=String:a;n=Int64:2;total=Decimal:5;distinct_n=Int64:2;",
            "i=Int32:1;s=:;n=Int64:1;total=Decimal:4;distinct_n=Int64:1;",
            "i=:;s=String:a;n=Int64:1;total=Decimal:5;distinct_n=Int64:1;",
            "i=:;s=:;n=Int64:1;total=Decimal:6;distinct_n=Int64:1;",
        ];
        await Assert.That(result.Split('\n', StringSplitOptions.RemoveEmptyEntries)).IsEquivalentTo(expected);
    }

    /// <summary>Checks mixed keys, repeated key terms and all core reductions over a sparse selection that reaches the final batch.</summary>
    /// <returns>Test completion.</returns>
    [Test]
    public async Task MixedGroupReductionsRetainTheFilteredTail()
    {
        var db = await CreateSparseAsync();
        const string sql = "SELECT b, s, i, COUNT(*) AS n, COUNT(v) AS c, SUM(v) AS total, AVG(v) AS mean, MIN(v) AS lo, MAX(v) AS hi, "
            + "COUNT(DISTINCT v) AS dv, COUNT(DISTINCT label) AS ds, COUNT(d) AS dc, SUM(d) AS dt, AVG(d) AS da, "
            + "MIN(d) AS dl, MAX(d) AS dh, COUNT(DISTINCT d) AS dd, COUNT(label) AS sc, MIN(label) AS sl, MAX(label) AS sh "
            + "FROM t WHERE id IN (0, 2048, 4096) GROUP BY b, s, i, b";
        var result = await SqlVectorizedFixture.AssertEquivalentAsync(db, sql, SqlVectorizedFixture.FilteredGrouped);
        await Assert.That(result).IsEqualTo("b=Int64:5000000000;s=String:a;i=:;n=Int64:3;c=Int64:2;total=Decimal:4;mean=Decimal:2;"
            + "lo=Int32:2;hi=Int32:2;dv=Int64:1;ds=Int64:1;dc=Int64:2;dt=Decimal:3.0;da=Decimal:1.5;dl=Double:1.5;dh=Double:1.5;dd=Int64:1;"
            + "sc=Int64:2;sl=String:x;sh=String:x;\n");
        await Assert.That(await SqlVectorizedFixture.PlanAsync(db, $"EXPLAIN ANALYZE {sql}", "vectorized_batches")).IsEqualTo("3");
    }

    /// <summary>Checks each conversion or accumulation failure independently, including exclusion by an aggregate-local filter.</summary>
    /// <param name="value">DOUBLE expression inserted into the partial final batch.</param>
    /// <param name="reduction">Reduction that evaluates the DOUBLE input.</param>
    /// <returns>Test completion.</returns>
    [Test]
    [Arguments("CAST('NaN' AS DOUBLE)", "SUM")]
    [Arguments("CAST('Infinity' AS DOUBLE)", "SUM")]
    [Arguments("CAST('-Infinity' AS DOUBLE)", "AVG")]
    [Arguments("7e28", "SUM")]
    public async Task DoubleErrorsSurfaceOnlyForSelectedInputs(string value, string reduction)
    {
        const double safeInput = 7e28;
        var db = new Database();
        _ = await db.ExecuteSqlAsync("CREATE TABLE t (id INTEGER, i INTEGER, s VARCHAR, d DOUBLE)", default);
        _ = await db.ExecuteSqlAsync("INSERT INTO t SELECT i, 1, 'a', CASE WHEN i = 0 THEN 7e28 ELSE NULL END FROM range(2048) r(i)", default);
        _ = await db.ExecuteSqlAsync($"INSERT INTO t VALUES (2048, 1, 'a', {value})", default);
        var failure = await SqlVectorizedFixture.AssertEquivalentAsync(
            db,
            $"SELECT i, s, {reduction}(d) AS value FROM t WHERE id IN (0, 2048) GROUP BY i, s",
            SqlVectorizedFixture.FilteredGrouped);
        await Assert.That(failure).IsEqualTo("!OverflowException");
        var filtered = await SqlVectorizedFixture.AssertEquivalentAsync(
            db,
            $"SELECT i, s, COUNT(d) AS n, {reduction}(d) FILTER (WHERE id = 0) AS value FROM t WHERE id IN (0, 2048) GROUP BY i, s",
            SqlVectorizedFixture.FilteredLocalGrouped);
        var safe = Convert.ToDecimal(safeInput).ToString(CultureInfo.InvariantCulture);
        await Assert.That(filtered).IsEqualTo($"i=Int32:1;s=String:a;n=Int64:2;value=Decimal:{safe};\n");
    }

    /// <summary>Checks the DOUBLE result when a reduction receives a finite input outside decimal range.</summary>
    /// <param name="reduction">Reduction evaluating the DOUBLE input.</param>
    /// <param name="expected">Result after summing or averaging the two non-null values.</param>
    /// <returns>Test completion.</returns>
    [Test]
    [Arguments("SUM", "1E+300")]
    [Arguments("AVG", "5E+299")]
    public async Task ReductionsKeepFiniteDoubleOutsideDecimalRange(string reduction, string expected)
    {
        var db = new Database();
        _ = await db.ExecuteSqlAsync("CREATE TABLE t (i INTEGER, s VARCHAR, d DOUBLE)", default);
        _ = await db.ExecuteSqlAsync("INSERT INTO t VALUES (1, 'a', 1e300), (1, 'a', 0), (1, 'a', NULL)", default);
        var sql = $"SELECT i, s, {reduction}(d) AS value FROM t GROUP BY i, s";
        var result = await SqlVectorizedFixture.AssertEquivalentAsync(db, sql, SqlVectorizedFixture.Grouped);
        await Assert.That(result).IsEqualTo($"i=Int32:1;s=String:a;value=Double:{expected};\n");
    }

    /// <summary>Checks full-tuple ties and stable peer order with mixed stored types across sparse physical batches.</summary>
    /// <param name="page">SQL pagination clause.</param>
    /// <param name="operators">Expected operator label.</param>
    /// <param name="expected">Expected IDs in output order.</param>
    /// <returns>Test completion.</returns>
    [Test]
    [Arguments("", "scan, filter, sort, projection", "2048,0,4096,1,2049")]
    [Arguments(" LIMIT 2 OFFSET 1", "scan, filter, top n, projection", "0,4096")]
    [Arguments(" LIMIT 2147483645 OFFSET 1", "scan, filter, top n, projection", "0,4096,1,2049")]
    [Arguments(" LIMIT 2147483646 OFFSET 1", "scan, filter, sort, projection", "0,4096,1,2049")]
    [Arguments(" OFFSET 1 ROW FETCH NEXT 1 ROW WITH TIES", "scan, filter, sort, projection", "0,4096")]
    [Arguments(" LIMIT 80% OFFSET 1", "scan, filter, sort, projection", "0,4096,1,2049")]
    [Arguments(" LIMIT 100% OFFSET 1", "scan, filter, sort, projection", "0,4096,1,2049")]
    [Arguments(" LIMIT 0%", "scan, filter, top n, projection", "")]
    public async Task MixedOrderKeepsCrossBatchPeers(string page, string operators, string expected)
    {
        var db = await CreateSparseAsync();
        const string order = " ORDER BY i ASC NULLS FIRST, b DESC NULLS LAST, d DESC NULLS FIRST, s ASC NULLS LAST, label DESC NULLS FIRST";
        const string query = "SELECT id FROM t WHERE id IN (0, 1, 2048, 2049, 4096)";
        var result = await SqlVectorizedFixture.AssertEquivalentAsync(db, query + order + page, operators);
        var expectedRows = new StringBuilder();
        foreach (var id in expected.Split(',', StringSplitOptions.RemoveEmptyEntries))
        {
            _ = expectedRows.Append("id=Int32:").Append(id).Append(";\n");
        }

        await Assert.That(result).IsEqualTo(expectedRows.ToString());
        if (page == " LIMIT 0%")
        {
            await Assert.That(await SqlVectorizedFixture.PlanAsync(db, $"EXPLAIN ANALYZE {query}{order}{page}", "source_rows")).IsEqualTo("0");
        }
    }

    /// <summary>Checks a collated ordering term retains row comparison and pagination.</summary>
    /// <returns>Test completion.</returns>
    [Test]
    public async Task MixedOrderWithCollationFallsBack()
    {
        var db = await CreateSparseAsync();
        const string query = "SELECT id FROM t WHERE id IN (0, 1, 2048, 2049, 4096) ORDER BY s COLLATE NOCASE, id LIMIT 1";
        var result = await SqlVectorizedFixture.AssertEquivalentAsync(db, query, SqlVectorizedFixture.None);
        await Assert.That(result).IsEqualTo("id=Int32:0;\n");
    }

    /// <summary>Creates two full physical batches and one tail row with repeated nullable tuples.</summary>
    /// <returns>Populated database.</returns>
    private static async Task<Database> CreateSparseAsync()
    {
        var db = new Database();
        _ = await db.ExecuteSqlAsync("CREATE TABLE t (id INTEGER, i INTEGER, b BIGINT, d DOUBLE, s VARCHAR, label TEXT, v INTEGER)", default);
        _ = await db.ExecuteSqlAsync(
            "INSERT INTO t SELECT i, CASE WHEN i % 2 = 0 THEN NULL ELSE 1 END, 5000000000, "
            + "CASE WHEN i = 2048 THEN NULL ELSE 1.5 END, 'a', CASE WHEN i = 2048 THEN NULL ELSE 'x' END, "
            + "CASE WHEN i = 2048 THEN NULL ELSE 2 END FROM range(4097) r(i)",
            default);
        return db;
    }
}
