// Copyright (c) 2019-2026 Chris Pulman and contributors. All rights reserved.
// Chris Pulman and contributors licenses this file to you under the MIT license.
// See the LICENSE file in the project root for full license information.

using System.Globalization;
using Row = System.Collections.Generic.IReadOnlyDictionary<string, object?>;

namespace ReactiveDB.Tests;

/// <summary>Exercises window projection across packed external sort runs.</summary>
public sealed class SqlWindowSpillTests
{
    /// <summary>Input scan shared by the differential cases.</summary>
    private const string Source = " FROM window_data WHERE id > 0 WINDOW w AS (PARTITION BY p ORDER BY peer DESC NULLS FIRST ";

    /// <summary>Physical window path in EXPLAIN output.</summary>
    private const string ExecutionField = "window_execution";

    /// <summary>Restricts execution to a small working set.</summary>
    private const int SmallBudget = 65_536;

    /// <summary>Runs fixed integer frames against the row engine and verifies actual spill traffic.</summary>
    /// <returns>Test completion.</returns>
    [Test]
    public async Task FixedRowsUseIntegerBatchUnderForcedSpill()
    {
        const string sql = "SELECT id, SUM(v) OVER w AS total, AVG(v) OVER w AS mean, COUNT(v) OVER w AS n,"
            + " MIN(v) OVER w AS low, MAX(v) OVER w AS high" + Source + "ROWS BETWEEN 2 PRECEDING AND 3 FOLLOWING) ORDER BY id DESC";
        await Compare(sql, "integer-batch-spill");
    }

    /// <summary>Preserves peers, exclusions, null modifiers and post-window filtering during partition replay.</summary>
    /// <param name="frame">Frame unit and exclusion.</param>
    /// <returns>Test completion.</returns>
    [Test]
    [Arguments("ROWS BETWEEN 2 PRECEDING AND 3 FOLLOWING EXCLUDE CURRENT ROW")]
    [Arguments("RANGE BETWEEN 2 PRECEDING AND 2 FOLLOWING EXCLUDE TIES")]
    [Arguments("GROUPS BETWEEN 1 PRECEDING AND 1 FOLLOWING EXCLUDE GROUP")]
    [Arguments("GROUPS BETWEEN COALESCE(v, 0) PRECEDING AND 1 FOLLOWING")]
    public async Task PeerFramesAndQualifyMatchRowEngineUnderForcedSpill(string frame)
    {
        var sql = "SELECT id, COUNT(*) OVER w AS n, SUM(v) OVER w + 1 AS total, RANK() OVER w AS r,"
            + " LAST_VALUE(v IGNORE NULLS) OVER w AS found, FIRST_VALUE(v RESPECT NULLS) OVER w AS first_value"
            + Source + frame + ") QUALIFY r > 1 AND id % 2 = 0";
        await Compare(sql, "partition-spill");
    }

    /// <summary>Reports the fallback path for shapes outside the fixed integer frame kernel.</summary>
    /// <param name="call">Complete window expression.</param>
    /// <param name="path">Expected bounded plan.</param>
    /// <returns>Test completion.</returns>
    [Test]
    [Arguments("SUM(CAST(i AS INTEGER)) OVER (ROWS UNBOUNDED PRECEDING)", "partition-spill")]
    [Arguments("SUM(CAST(i AS INTEGER)) OVER (ROWS BETWEEN 1 FOLLOWING AND 3 FOLLOWING)", "partition-spill")]
    [Arguments("SUM(CAST(i AS INTEGER)) OVER (ROWS BETWEEN 3 PRECEDING AND 1 PRECEDING)", "partition-spill")]
    [Arguments("SUM(CAST(i AS INTEGER)) OVER (ROWS BETWEEN 1 PRECEDING AND UNBOUNDED FOLLOWING)", "partition-spill")]
    [Arguments("SUM(CAST(i AS INTEGER)) OVER (ROWS BETWEEN 2147483647 PRECEDING AND 1 FOLLOWING)", "partition-spill")]
    [Arguments("SUM(CAST(i AS INTEGER)) OVER (ROWS i PRECEDING)", "partition-spill")]
    [Arguments("RANK() OVER (ROWS CURRENT ROW)", "partition-spill")]
    [Arguments("FIRST_VALUE(i IGNORE NULLS) OVER (ROWS CURRENT ROW)", "partition-spill")]
    [Arguments("SUM(i) OVER (ROWS CURRENT ROW)", "partition-spill")]
    [Arguments("SUM(CAST(i AS INTEGER)) FILTER (WHERE i > 0) OVER (ROWS CURRENT ROW)", "partition-spill")]
    [Arguments("FILL(i) OVER (ORDER BY i)", "memory-limit-error")]
    [Arguments("MIN(i, 2) OVER (ORDER BY i)", "memory-limit-error")]
    public async Task WindowExplainDistinguishesFallbackShapes(string call, string path)
    {
        var database = new Database();
        var sql = $"EXPLAIN SELECT {call} AS v FROM range(2) t(i)";
        var unlimited = await database.Current.QuerySql(sql, default).ToArrayAsync();
        await Assert.That(Metric(unlimited, ExecutionField)).IsEqualTo("row");
        _ = await database.ExecuteSqlAsync("SET query_memory_bytes = 65536", default);
        var bounded = await database.Current.QuerySql(sql, default).ToArrayAsync();
        await Assert.That(Metric(bounded, ExecutionField)).IsEqualTo(path);
    }

    /// <summary>Names the byte limit for unsupported or oversized windows and permits a later query.</summary>
    /// <param name="sql">Window query expected to exceed the supported budget.</param>
    /// <returns>Test completion.</returns>
    [Test]
    [Arguments("SELECT LIST(v) OVER () AS items FROM window_data")]
    [Arguments("SELECT RANK() OVER (), COUNT(*) OVER (ORDER BY id) FROM window_data")]
    [Arguments("SELECT COUNT(*) OVER () AS n FROM window_data")]
    [Arguments("SELECT DISTINCT COUNT(*) OVER () AS n FROM window_data")]
    [Arguments("SELECT COUNT(*) OVER () AS n FROM window_data ORDER BY id")]
    [Arguments("SELECT RANDOM() AS x, COUNT(*) OVER () AS n FROM window_data")]
    [Arguments("SELECT p, LIST(COUNT(*)) OVER () AS n FROM window_data GROUP BY p")]
    [Arguments("SELECT id, ROW_NUMBER() OVER () AS n FROM window_data GROUP BY id")]
    public async Task UnsupportedOrOversizedWindowReportsMemoryLimit(string sql)
    {
        var database = await Create();
        _ = await database.ExecuteSqlAsync("SET query_memory_bytes = 65536", default);
        var error = await Assert.That(async () => await database.Current.QuerySql(sql, default).ToArrayAsync()).Throws<InvalidOperationException>();
        await Assert.That(error!.Message).Contains("query_memory_bytes");
        await Assert.That(await database.Current.QuerySql("SELECT COUNT(*) FROM window_data", default).CountAsync()).IsEqualTo(1);
    }

    /// <summary>Returns empty output without spill and names the disk quota when a window run cannot be written.</summary>
    /// <returns>Test completion.</returns>
    [Test]
    public async Task EmptyInputAndSpillQuotaAreHandled()
    {
        var database = await Create();
        _ = await database.ExecuteSqlAsync("SET query_memory_bytes = 131072", default);
        _ = await database.ExecuteSqlAsync("SET query_spill_bytes = 24", default);
        const string window = "SELECT COUNT(*) OVER (PARTITION BY p ORDER BY id) AS n FROM window_data";
        await Assert.That(await database.Current.QuerySql($"{window} WHERE id < 0", default).CountAsync()).IsEqualTo(0);
        var error = await Assert.That(async () => await database.Current.QuerySql(window, default).ToArrayAsync()).Throws<InvalidOperationException>();
        await Assert.That(error!.Message).Contains("query_spill_bytes");
    }

    /// <summary>Fails without retaining window memory when a parent already holds the workspace.</summary>
    /// <returns>Test completion.</returns>
    [Test]
    public async Task SharedAccountRejectsWindowWorkspace()
    {
        const int parentCharge = 63_000;
        var database = new Database();
        _ = await database.ExecuteSqlAsync($"SET query_memory_bytes = {SmallBudget}", default);
        using var account = new SqlQueryResources(SmallBudget, long.MaxValue);
        using var scope = new SqlStatementLimits.AccountScope(account);
        await Assert.That(account.TryReserve(parentCharge)).IsTrue();
        const string sql = "SELECT COUNT(*) OVER () AS n FROM range(1)";
        var error = await Assert.That(async () => await database.Current.QuerySql(sql, default).ToArrayAsync()).Throws<InvalidOperationException>();
        await Assert.That(error!.Message).Contains("Window workspace exceeds");
        await Assert.That(account.MemoryReservedBytes).IsEqualTo((long)parentCharge);
        await Assert.That(account.OwnedSpillFileCount).IsEqualTo(0);
    }

    /// <summary>Returns to frame evaluation if a declared integer arrives in another numeric representation.</summary>
    /// <returns>Test completion.</returns>
    [Test]
    public async Task RuntimeWindowOperandFallsBackToFrame()
    {
        var columns = new Dictionary<string, Func<long, object?>> { ["v"] = SqlDeclaredReader<long>.Bind(static value => value, "INTEGER") };
        var window = new SqlWindow<long>("ROWS CURRENT ROW", columns, null);
        _ = window.Bind("total", "SUM", "v", null, columns, out _);
        List<Dictionary<string, object?>> results = [new()];
        window.ApplySpilled([1L], results, [[]], true, default);
        await Assert.That(results[0]["total"]).IsEqualTo(1M);
    }

    /// <summary>Rejects arbitrary CLR sources while the same window remains usable without a byte limit.</summary>
    /// <returns>Test completion.</returns>
    [Test]
    public async Task NonencodableSourceUsesRowPathOrReportsLimit()
    {
        var input = AsyncEnumerable.Repeat(1, 1);
        var columns = new Dictionary<string, Func<int, object?>> { ["v"] = static value => value };
        const string sql = "SELECT COUNT(v) OVER () AS n FROM source";
        await Assert.That(await input.QuerySql(sql, columns).CountAsync()).IsEqualTo(1);
        using var scope = new SqlStatementLimits.Scope(new() { QueryMemoryBytes = SmallBudget });
        var error = await Assert.That(async () => await input.QuerySql(sql, columns).ToArrayAsync()).Throws<InvalidOperationException>();
        await Assert.That(error!.Message).Contains("query_memory_bytes");
    }

    /// <summary>Disposing the first result releases the output run for grouped and ordinary windows.</summary>
    /// <param name="sql">Spill-capable window query.</param>
    /// <returns>Test completion.</returns>
    [Test]
    [Arguments("SELECT COUNT(*) OVER (PARTITION BY i % 4) AS n FROM range(16) t(i)")]
    [Arguments("SELECT COUNT(*) OVER () AS n FROM range(16) t(i) GROUP BY i % 4")]
    public async Task EarlyWindowDisposalReleasesSpillFiles(string sql)
    {
        using var root = new TransferRoot();
        var database = root.Database;
        var path = root.Path.Replace("'", "''", StringComparison.Ordinal);
        _ = await database.ExecuteSqlAsync($"SET query_spill_directory = '{path}'", default);
        _ = await database.ExecuteSqlAsync($"SET query_memory_bytes = {SmallBudget}", default);
        var row = await database.Current.QuerySql(sql, default).FirstAsync();
        const long expected = 4L;
        await Assert.That(row["n"]).IsEqualTo(expected);
        await Assert.That(Directory.GetFileSystemEntries(root.Path)).IsEmpty();
    }

    /// <summary>Stops the source at a row that cannot fit a spill run.</summary>
    /// <returns>Test completion.</returns>
    [Test]
    public async Task OversizedSpillInputDisposesItsSource()
    {
        var database = new Database();
        _ = await database.ExecuteSqlAsync($"SET query_memory_bytes = {SmallBudget}", default);
        const string sql = "SELECT REPEAT('x', 32768) AS s, COUNT(*) OVER () AS n FROM range(3)";
        var error = await Assert.That(async () => await database.Current.QuerySql(sql, default).ToArrayAsync()).Throws<InvalidOperationException>();
        await Assert.That(error!.Message).Contains("merge input");
    }

    /// <summary>Reports a memory-limit error for volatile application expressions.</summary>
    /// <returns>Test completion.</returns>
    [Test]
    public async Task WindowDoesNotReorderVolatileApplicationCalls()
    {
        var function = ApplicationScalarFunction.Create<long, long>("app_window_value", static value => value, ScalarVolatility.Volatile);
        var database = new Database([new ApplicationScalarExtension("window_values", "1.0.0", [function])]);
        _ = await database.ExecuteSqlAsync("LOAD window_values", default);
        _ = await database.ExecuteSqlAsync($"SET query_memory_bytes = {SmallBudget}", default);
        const string sql = "SELECT app_window_value(i) AS v, RANK() OVER (ORDER BY i) AS r FROM range(2) t(i)";
        var plan = await database.Current.QuerySql($"EXPLAIN {sql}", default).ToArrayAsync();
        await Assert.That(Metric(plan, ExecutionField)).IsEqualTo("memory-limit-error");
    }

    /// <summary>Compares all output cells, order, memory accounting and physical selection.</summary>
    /// <param name="sql">Window query.</param>
    /// <param name="path">Expected physical path.</param>
    /// <returns>Comparison completion.</returns>
    private static async Task Compare(string sql, string path)
    {
        var database = await Create();
        var expected = await database.Current.QuerySql(sql, default).ToArrayAsync();
        await Assert.That(expected).IsNotEmpty();
        const int budget = 1_048_576;
        _ = await database.ExecuteSqlAsync($"SET query_memory_bytes = {budget}", default);
        var actual = await database.Current.QuerySql(sql, default).ToArrayAsync();
        await Assert.That(actual.Length).IsEqualTo(expected.Length);
        for (var i = 0; i < actual.Length; i++)
        {
            object?[] values = [.. actual[i].Values];
            object?[] reference = [.. expected[i].Values];
            await Assert.That(values.AsSpan().SequenceEqual(reference)).IsTrue();
        }

        var analyzed = await database.Current.QuerySql($"EXPLAIN ANALYZE {sql}", default).ToArrayAsync();
        await Assert.That(Metric(analyzed, ExecutionField)).IsEqualTo(path);
        await Assert.That(long.Parse(Metric(analyzed, "spill_bytes_written"), CultureInfo.InvariantCulture)).IsGreaterThan(0L);
        await Assert.That(long.Parse(Metric(analyzed, "peak_reserved_bytes"), CultureInfo.InvariantCulture)).IsLessThanOrEqualTo((long)budget);
    }

    /// <summary>Creates integer partitions, with null peers and null aggregate operands.</summary>
    /// <returns>Ready database.</returns>
    private static async Task<Database> Create()
    {
        var database = new Database();
        _ = await database.ExecuteSqlAsync("CREATE TABLE window_data (id INTEGER, p INTEGER, peer INTEGER, v INTEGER)", default);
        _ = await database.ExecuteSqlAsync(
            "INSERT INTO window_data SELECT i, i % 6, CASE WHEN i % 11 = 0 THEN NULL ELSE i % 5 END,"
            + " CASE WHEN i % 6 = 0 OR i % 7 = 0 THEN NULL ELSE i % 11 END FROM range(420) t(i)", default);
        return database;
    }

    /// <summary>Finds an EXPLAIN ANALYZE metric.</summary>
    /// <param name="rows">Explain output.</param>
    /// <param name="name">Requested field.</param>
    /// <returns>Reported value.</returns>
    private static string Metric(Row[] rows, string name) => (string)Array.Find(rows, row => Equals(row["explain_key"], name))!["explain_value"]!;
}
