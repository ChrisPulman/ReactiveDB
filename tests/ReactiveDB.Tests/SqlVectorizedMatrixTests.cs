// Copyright (c) 2019-2026 Chris Pulman and contributors. All rights reserved.
// Chris Pulman and contributors licenses this file to you under the MIT license.
// See the LICENSE file in the project root for full license information.

using System.Globalization;
using System.Runtime.CompilerServices;

namespace ReactiveDB.Tests;

/// <summary>Checks the batch plan or the row fallback for every source, type and expression family of the operator inventory.</summary>
public sealed class SqlVectorizedMatrixTests
{
    /// <summary>Rows across several physical batches.</summary>
    private const int Rows = 2_500;

    /// <summary>Table with the types that have no batch lane next to one DOUBLE column that has one.</summary>
    private const string Schema =
        "CREATE TABLE t (id INTEGER, k INTEGER, w HUGEINT, u UBIGINT, m DECIMAL(18,4), d DOUBLE, r REAL, s VARCHAR, c VARCHAR, b BLOB, l INTEGER[], j TIMESTAMPTZ, q TIME, g UUID)";

    /// <summary>Values with nulls, fractions, wide integers and case variants.</summary>
    private const string Values =
        "SELECT i, i % 5, CAST(i AS HUGEINT) * 100000000000000000000, i + 0, i * 1.25, CASE WHEN i % 9 = 0 THEN NULL ELSE i / 7.0 - 3 END, i * 0.5, "
        + "'n' || CAST(i % 7 AS VARCHAR), CASE WHEN i % 2 = 0 THEN 'Ab' ELSE 'aB' END, NULL, [i], TIMESTAMPTZ '2024-01-01 00:00:00+00', TIME '01:02:03', "
        + "'00000000-0000-0000-0000-000000000001' FROM range(";

    /// <summary>Views, common table expressions, derived tables and generated sources fall back with equal results.</summary>
    /// <param name="sql">Query.</param>
    /// <param name="childPlan">Expected first child stages, or no child batch plan.</param>
    /// <returns>Test completion.</returns>
    [Test]
    [Arguments("SELECT k, SUM(d) AS n, AVG(d) AS a FROM v GROUP BY k", "scan, projection")]
    [Arguments("WITH q AS (SELECT id, d FROM t) SELECT SUM(d) AS n, MIN(d) AS a, MAX(d) AS z FROM q", "scan, projection")]
    [Arguments("SELECT SUM(d) AS n FROM (SELECT id, d FROM t WHERE id > 7) q", "scan, filter, projection")]
    [Arguments("SELECT SUM(i) AS n FROM range(100) r(i)", SqlVectorizedFixture.None)]
    [Arguments("SELECT SUM(x) AS n FROM (VALUES (1.5),(2.25)) q(x)", SqlVectorizedFixture.None)]
    [Arguments("SELECT SUM(a.d) AS n FROM t a JOIN v b ON a.id = b.id", "scan, projection")]
    [Arguments("SELECT a.d AS x, b.id AS y FROM t a ASOF JOIN v b ON a.k = b.k AND a.id >= b.id LIMIT 20", "scan, projection")]
    [Arguments("SELECT a.d AS x, b.id AS y FROM t a POSITIONAL JOIN v b LIMIT 20", "scan, projection")]
    [Arguments("SELECT a.id AS x, b.z AS y FROM (SELECT id FROM t LIMIT 3) a, LATERAL (SELECT a.id + 1 AS z) b", "scan, projection")]
    [MethodImpl(MethodImplOptions.AggressiveInlining)]
    public async Task SourcesFallBack(string sql, string childPlan)
    {
        var database = await CreateAsync();
        await CheckAsync(database, sql, childPlan);
        var plan = await database.Current.QuerySql($"EXPLAIN {sql}", CancellationToken.None).ToArrayAsync();
        var outer = Array.FindLast(plan, static row => Equals(row["explain_key"], SqlVectorizedFixture.Vectorized));
        await Assert.That(outer!["explain_value"]).IsEqualTo(SqlVectorizedFixture.None);
    }

    /// <summary>Stored decimals, wide and unsigned integers, collations and other types without a lane fall back.</summary>
    /// <param name="sql">Query.</param>
    /// <returns>Test completion.</returns>
    [Test]
    [Arguments("SELECT k, SUM(m) AS n, AVG(m) AS a FROM t GROUP BY k")]
    [Arguments("SELECT id, m FROM t ORDER BY m DESC LIMIT 20")]
    [Arguments("SELECT COUNT(*) AS n FROM t WHERE m > 100.5")]
    [Arguments("SELECT COUNT(*) AS n FROM t WHERE m IN (1.25, 2.5)")]
    [Arguments("SELECT DISTINCT m FROM t ORDER BY m LIMIT 20")]
    [Arguments("SELECT SUM(w) AS n, MIN(w) AS a, MAX(w) AS z FROM t")]
    [Arguments("SELECT w FROM t ORDER BY w DESC LIMIT 20")]
    [Arguments("SELECT COUNT(*) AS n FROM t WHERE w > 100000000000000000000")]
    [Arguments("SELECT SUM(u) AS n, MAX(u) AS z FROM t")]
    [Arguments("SELECT SUM(r) AS n, MAX(r) AS z FROM t")]
    [Arguments("SELECT c COLLATE NOCASE AS x, COUNT(*) AS n FROM t GROUP BY c COLLATE NOCASE")]
    [Arguments("SELECT id FROM t ORDER BY c COLLATE NOCASE, id LIMIT 20")]
    [Arguments("SELECT COUNT(*) AS n FROM t WHERE c COLLATE NOCASE = 'AB'")]
    [Arguments("SELECT DISTINCT c COLLATE NOCASE AS x FROM t")]
    [Arguments("SELECT COUNT(DISTINCT q) AS n FROM t")]
    [Arguments("SELECT MAX(j) AS n FROM t")]
    [Arguments("SELECT g, COUNT(*) AS n FROM t GROUP BY g")]
    [Arguments("SELECT COUNT(b) AS n FROM t")]
    [MethodImpl(MethodImplOptions.AggressiveInlining)]
    public Task TypesFallBack(string sql) => SourcesFallBack(sql, SqlVectorizedFixture.None);

    /// <summary>Other expressions, reductions and grouping forms over a direct table fall back.</summary>
    /// <param name="sql">Query.</param>
    /// <returns>Test completion.</returns>
    [Test]
    [Arguments("SELECT k, SUM(d) AS n FROM t GROUP BY ROLLUP (k)")]
    [Arguments("SELECT STDDEV(d) AS n, MEDIAN(d) AS m FROM t")]
    [Arguments("SELECT STRING_AGG(s, ',' ORDER BY id DESC) AS n FROM t WHERE id < 40")]
    [Arguments("SELECT SUM(DISTINCT d) AS n FROM t")]
    [Arguments("SELECT SUM(d) FILTER (WHERE s LIKE c) AS n FROM t")]
    [Arguments("SELECT UPPER(s) AS x FROM t LIMIT 20")]
    [Arguments("SELECT COUNT(*) AS n FROM t WHERE s LIKE c")]
    [Arguments("SELECT SUM(SQRT(id)) AS n FROM t")]
    [Arguments("SELECT SUM(CAST(id AS DOUBLE)) AS n FROM t")]
    [Arguments("SELECT SUM(d) OVER (ORDER BY id) AS n FROM t LIMIT 20")]
    [Arguments("SELECT CASE WHEN id > 5 THEN d ELSE 0 END AS x FROM t LIMIT 20")]
    [MethodImpl(MethodImplOptions.AggressiveInlining)]
    public Task ExpressionsFallBack(string sql) => TypesFallBack(sql);

    /// <summary>A subquery may batch its scan while the containing aggregate falls back.</summary>
    /// <returns>Test completion.</returns>
    [Test]
    [MethodImpl(MethodImplOptions.AggressiveInlining)]
    public Task SubqueryExpressionFallsBack() => SourcesFallBack("SELECT SUM(d) AS n FROM t WHERE id IN (SELECT k FROM t)", "scan, projection");

    /// <summary>Direct tables keep their batch plan next to columns without a lane, and DOUBLE results stay equal.</summary>
    /// <param name="sql">Query.</param>
    /// <param name="plan">Expected stages.</param>
    /// <returns>Test completion.</returns>
    [Test]
    [Arguments("SELECT SUM(d) AS n, AVG(d) AS a FROM t", SqlVectorizedFixture.Aggregate)]
    [Arguments("SELECT k, SUM(d) AS n, AVG(d) AS a, MIN(d) AS x, MAX(d) AS z FROM t GROUP BY k", SqlVectorizedFixture.Grouped)]
    [Arguments("SELECT SUM(d) AS n FROM t WHERE d > 1.5", SqlVectorizedFixture.FilteredAggregate)]
    [Arguments("SELECT SUM(id) AS n FROM t TABLESAMPLE reservoir(10 ROWS) REPEATABLE (1)", SqlVectorizedFixture.Aggregate)]
    [Arguments("SELECT w, m, l FROM t LIMIT 20", "scan, projection")]
    [MethodImpl(MethodImplOptions.AggressiveInlining)]
    public Task DirectTablesStayBatched(string sql, string plan) => CheckAsync(sql, plan);

    /// <summary>File sources fall back and return the DOUBLE bits of an equivalent table.</summary>
    /// <param name="source">File function.</param>
    /// <returns>Test completion.</returns>
    [Test]
    [Arguments("read_csv('a.csv')")]
    [Arguments("(SELECT CAST(d AS DOUBLE) AS d FROM read_json('a.json')) q")]
    [Arguments("read_parquet('a.parquet')")]
    public async Task FilesFallBack(string source)
    {
        const string query = "SELECT SUM(d) AS n, AVG(d) AS a, MIN(d) AS x, MAX(d) AS z, COUNT(*) AS c FROM ";
        const string missing = "SELECT SUM(absent) AS n FROM ";
        double[] values = [0.1, 0.2, 0.3, -1e-9, 12345.678];
        using var root = new TransferRoot();
        var literals = Array.ConvertAll(values, static value => value.ToString("R", CultureInfo.InvariantCulture));
        await File.WriteAllTextAsync(root.Combine("a.csv"), $"d\n{string.Join('\n', literals)}\n");

        // JSON inference preserves exponent tokens as JSON; use decimal tokens and cast the relation to DOUBLE.
        var jsonLiterals = Array.ConvertAll(values, static value => value.ToString("0.############################", CultureInfo.InvariantCulture));
        await File.WriteAllTextAsync(root.Combine("a.json"), $"[{string.Join(',', Array.ConvertAll(jsonLiterals, static value => $"{{\"d\":{value}}}"))}]");
        await using (var stream = File.Create(root.Combine("a.parquet")))
        {
            var rows = Array.ConvertAll(values, static value => (IReadOnlyDictionary<string, object?>)new Dictionary<string, object?> { ["d"] = value });
            _ = await Parquet.WriteFieldsAsync(rows.ToAsyncEnumerable(), [ParquetField.Scalar("d", typeof(double))], stream, new(), CancellationToken.None);
        }

        _ = await root.Database.ExecuteSqlAsync("CREATE TABLE same (d DOUBLE)", CancellationToken.None);
        _ = await root.Database.ExecuteSqlAsync($"INSERT INTO same VALUES ({string.Join("),(", literals)})", CancellationToken.None);
        var expected = SqlSpillFixture.Render(await root.Database.Current.QuerySql($"{query}same", CancellationToken.None).ToArrayAsync());
        await Assert.That(SqlSpillFixture.Render(await root.Database.QueryFilesSqlAsync($"{query}{source}", CancellationToken.None).ToArrayAsync())).IsEqualTo(expected);
        var plan = await root.Database.QueryFilesSqlAsync($"EXPLAIN {query}{source}", CancellationToken.None).ToArrayAsync();
        await Assert.That(Array.Find(plan, static row => Equals(row["explain_key"], SqlVectorizedFixture.Vectorized))!["explain_value"]).IsEqualTo(SqlVectorizedFixture.None);
        await Assert.That(async () => await root.Database.QueryFilesSqlAsync($"{missing}{source}", CancellationToken.None).ToArrayAsync()).Throws<ArgumentException>();
    }

    /// <summary>Ordered, positional and dependent joins keep the row operator under a finite budget.</summary>
    /// <param name="sql">Join query.</param>
    /// <returns>Test completion.</returns>
    [Test]
    [Arguments("SELECT a.d AS x, b.id AS y FROM t a ASOF LEFT JOIN v b ON a.k = b.k AND a.id >= b.id ORDER BY a.id LIMIT 20")]
    [Arguments("SELECT a.d AS x, b.id AS y FROM t a POSITIONAL JOIN v b LIMIT 20")]
    [Arguments("SELECT a.id AS x, b.z AS y FROM (SELECT id FROM t LIMIT 3) a, LATERAL (SELECT a.id + 1 AS z) b")]
    public async Task OtherJoinsKeepTheRowOperator(string sql)
    {
        const int budget = 16_777_216;
        var database = await CreateAsync();
        await Assert.That(await SqlSpillFixture.PlanAsync(database, sql, budget, "join")).IsEqualTo("row");
        await SqlSpillFixture.AssertEquivalentAsync(database, sql, budget, false);
        var invalid = sql.Replace(" AS x", "z AS x", StringComparison.Ordinal);
        await Assert.That(async () => await database.Current.QuerySql(invalid, CancellationToken.None).ToArrayAsync()).Throws<ArgumentException>();
    }

    /// <summary>Creates the typed table and its view.</summary>
    /// <returns>Database.</returns>
    private static async Task<Database> CreateAsync()
    {
        var database = new Database();
        _ = await database.ExecuteSqlAsync(Schema, CancellationToken.None);
        _ = await database.ExecuteSqlAsync($"INSERT INTO t {Values}{Rows.ToString(CultureInfo.InvariantCulture)}) x(i)", CancellationToken.None);
        _ = await database.ExecuteSqlAsync("CREATE VIEW v AS SELECT id, k, d FROM t", CancellationToken.None);
        return database;
    }

    /// <summary>Compares all execution modes and the reported plan, then checks that a bad column still fails.</summary>
    /// <param name="sql">Query.</param>
    /// <param name="plan">Expected stages.</param>
    /// <returns>Assertion completion.</returns>
    private static async Task CheckAsync(string sql, string plan)
    {
        var database = await CreateAsync();
        await CheckAsync(database, sql, plan);
    }

    /// <summary>Checks results, stages and invalid-column behavior on an existing fixture.</summary>
    /// <param name="database">Fixture database.</param>
    /// <param name="sql">Query.</param>
    /// <param name="plan">Expected first stages.</param>
    /// <returns>Assertion completion.</returns>
    private static async Task CheckAsync(Database database, string sql, string plan)
    {
        var result = await SqlVectorizedFixture.AssertEquivalentAsync(database, sql, plan);
        await Assert.That(result).DoesNotStartWith("!");
        await Assert.That(async () => await database.Current.QuerySql($"SELECT absent FROM ({sql}) z", CancellationToken.None).ToArrayAsync()).Throws<ArgumentException>();
    }
}
