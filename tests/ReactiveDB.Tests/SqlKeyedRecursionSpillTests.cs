// Copyright (c) 2019-2026 Chris Pulman and contributors. All rights reserved.
// Chris Pulman and contributors licenses this file to you under the MIT license.
// See the LICENSE file in the project root for full license information.

using System.Globalization;
using System.Runtime.CompilerServices;
using Row = System.Collections.Generic.IReadOnlyDictionary<string, object?>;

namespace ReactiveDB.Tests;

/// <summary>Checks that keyed recursion keeps its replacement order, convergence and limits when its state spills.</summary>
public sealed class SqlKeyedRecursionSpillTests
{
    /// <summary>Budget that forces the keyed state to temporary storage.</summary>
    private const int Budget = 65_536;

    /// <summary>Budget that keeps small keyed state in memory.</summary>
    private const int Large = 4_194_304;

    /// <summary>Plan field of recursive execution.</summary>
    private const string ExecutionField = "recursion_execution";

    /// <summary>Plan value of bounded execution.</summary>
    private const string Packed = "packed-batch-spill";

    /// <summary>Keyed query whose payload exceeds the resident share.</summary>
    private const string Replacement =
        "WITH RECURSIVE t(id, v, p) USING KEY (id) AS (SELECT i, 0, REPEAT('x', 40) FROM range(160) s(i) UNION SELECT id, v + 1, p FROM t WHERE v < id % 3) SELECT id, v FROM t";

    /// <summary>Compares key order, replaced payloads and convergence with the row engine in memory and on disk.</summary>
    /// <param name="sql">Keyed query.</param>
    /// <returns>Test completion.</returns>
    [Test]
    [Arguments(Replacement)]
    [Arguments("WITH RECURSIVE t(id, v) USING KEY (id) AS (SELECT i % 150, i FROM range(300) s(i) UNION ALL SELECT id, v + 1 FROM t WHERE v < 100) SELECT * FROM t")]
    [Arguments("WITH RECURSIVE t(a, b, v) USING KEY (a, b) AS (SELECT i % 40, i % 7, i FROM range(300) s(i) UNION SELECT a, b, v + 100 FROM t WHERE v < 200) SELECT * FROM t")]
    [Arguments("WITH RECURSIVE t(id, v) USING KEY (id) AS (SELECT i AS a, i + 0 AS b FROM range(150) s(i) UNION ALL "
        + "SELECT d.id + 150, h.v + 1 FROM t d JOIN recurring.t h ON h.id = d.id WHERE d.id < 150) SELECT * FROM t")]
    [Arguments("WITH RECURSIVE t(id, v) USING KEY (id) AS (SELECT CASE WHEN i % 90 = 0 THEN NULL ELSE 'k' || CAST(i AS VARCHAR) END COLLATE NOCASE, i FROM range(180) s(i) "
        + "UNION SELECT UPPER(id), v + 1 FROM t WHERE v < 5) SELECT * FROM t")]
    [Arguments("WITH RECURSIVE t(id, p) USING KEY (id) AS (SELECT i, [i] FROM range(150) s(i) UNION ALL SELECT id + 150, list_append(p, id) FROM t WHERE id < 150) SELECT * FROM t")]
    public async Task ReplacementOrderAndConvergenceMatchRows(string sql)
    {
        var database = new Database();
        await Assert.That(await SqlVectorizedFixture.PlanAsync(database, $"EXPLAIN {sql}", ExecutionField)).IsEqualTo("row");
        await Assert.That(await SqlSpillFixture.PlanAsync(database, sql, Budget, ExecutionField)).IsEqualTo(Packed);
        await SqlSpillFixture.AssertEquivalentAsync(database, sql, Budget, true);
    }

    /// <summary>Restores every running reduction exactly, including compensated, wide and dispersion state.</summary>
    /// <param name="reduction">Aggregate over the payload.</param>
    /// <param name="value">Payload expression over the generated number.</param>
    /// <returns>Test completion.</returns>
    [Test]
    [Arguments("SUM", "i")]
    [Arguments("SUM", "CAST(i * 0.1 AS DOUBLE)")]
    [Arguments("SUM", "CAST(CASE WHEN i % 2 = 0 THEN 1e300 ELSE 1e-300 END AS DOUBLE)")]
    [Arguments("SUM", "CAST(i AS HUGEINT) * 100000000000000000000")]
    [Arguments("AVG", "CAST(i * 0.37 AS DECIMAL(12,4))")]
    [Arguments("COUNT", "CASE WHEN i % 3 = 0 THEN NULL ELSE i END")]
    [Arguments("MIN", "'v' || CAST(i AS VARCHAR)")]
    [Arguments("MAX", "CASE WHEN i % 3 = 0 THEN NULL ELSE CAST(i * 0.5 AS DOUBLE) END")]
    [Arguments("STDDEV", "CAST(i * 0.37 AS DOUBLE)")]
    [Arguments("VAR_POP", "i")]
    public async Task RunningReductionsMatchRows(string reduction, string value)
    {
        var sql = $"WITH RECURSIVE t(id, v) USING KEY (id, {reduction}(v)) AS (SELECT i % 100, {value} FROM range(400) s(i) UNION ALL SELECT id + 100, v FROM t WHERE id < 100) SELECT * FROM t";
        var database = new Database();
        await SqlSpillFixture.AssertEquivalentAsync(database, sql, Budget, true);
        await SqlSpillFixture.AssertEquivalentAsync(database, sql, Large, false);
    }

    /// <summary>Shares one generation barrier between keyed and ordinary members of a cycle.</summary>
    /// <param name="second">Header and body of the second member.</param>
    /// <returns>Test completion.</returns>
    [Test]
    [Arguments("b(k, v) USING KEY (k, MAX(v)) AS (SELECT i, 1 FROM range(150) s(i) UNION ALL SELECT k, v + 1 FROM a WHERE v < 3)")]
    [Arguments("b(k, v) AS (SELECT i, 1 FROM range(150) s(i) UNION ALL SELECT a.k, h.v + 1 FROM a JOIN recurring.a h ON a.k = h.k WHERE a.v < 3)")]
    public async Task MutualMembersMatchRows(string second)
    {
        var sql = $"WITH RECURSIVE a(k, v) USING KEY (k) AS (SELECT i, 0 FROM range(150) s(i) UNION SELECT k, v + 1 FROM b WHERE v < 3), {second} SELECT k, v FROM a UNION ALL SELECT k, v FROM b";
        var database = new Database();
        await Assert.That(await SqlSpillFixture.PlanAsync(database, sql, Budget, ExecutionField)).IsEqualTo(Packed);
        await SqlSpillFixture.AssertEquivalentAsync(database, sql, Budget, true);
    }

    /// <summary>Small and empty relations stay in memory and return the same rows.</summary>
    /// <param name="sql">Keyed query.</param>
    /// <returns>Test completion.</returns>
    [Test]
    [Arguments("WITH RECURSIVE t(id, v) USING KEY (id) AS NOT MATERIALIZED (SELECT 1, 0 UNION SELECT id, v + 1 FROM t WHERE v < 9) SELECT * FROM t")]
    [Arguments("WITH RECURSIVE t(id, v) USING KEY (id, SUM(v)) AS NOT MATERIALIZED (SELECT 1, 0 UNION ALL SELECT id, v + 1 FROM t WHERE v < 9) SELECT * FROM t")]
    [Arguments("WITH RECURSIVE t(id, v) USING KEY (id) AS NOT MATERIALIZED (SELECT 1, 0 WHERE false UNION ALL SELECT id, v + 1 FROM t WHERE v < 9) SELECT * FROM t")]
    [Arguments("WITH RECURSIVE t(id, v) USING KEY (id) AS NOT MATERIALIZED (SELECT 1, 0 UNION SELECT d.id, h.v + 1 FROM t d JOIN recurring.t h ON h.id = d.id WHERE d.v < 9) SELECT * FROM t")]
    [MethodImpl(MethodImplOptions.AggressiveInlining)]
    public Task ResidentStateMatchesRows(string sql) => SqlSpillFixture.AssertEquivalentAsync(new(), sql, Large, false);

    /// <summary>Reductions that retain their inputs select the row path for the whole component.</summary>
    /// <param name="sql">Recursive query.</param>
    /// <returns>Test completion.</returns>
    [Test]
    [Arguments("WITH RECURSIVE t(id, v) USING KEY (id, LIST(v)) AS (SELECT i AS a, i + 0 AS b FROM range(3) s(i) UNION ALL SELECT id, v + 1 FROM t WHERE v < 5) SELECT * FROM t")]
    [Arguments("WITH RECURSIVE a(k, v) USING KEY (k, MEDIAN(v)) AS (SELECT 1, 1 UNION ALL SELECT k + 1, v + 1 FROM b WHERE v < 3), "
        + "b(k, v) AS (SELECT 1, 1 UNION ALL SELECT k + 1, 2 FROM a WHERE k < 3) SELECT k, v FROM a")]
    public async Task RetainedInputsUseTheRowPath(string sql)
    {
        var database = new Database();
        await Assert.That(await SqlSpillFixture.PlanAsync(database, sql, Budget, ExecutionField)).IsEqualTo("row");
        await SqlSpillFixture.AssertEquivalentAsync(database, sql, Budget, false);
    }

    /// <summary>Repeated readers of one bound query own independent spilled state.</summary>
    /// <returns>Test completion.</returns>
    [Test]
    public async Task RepeatedReadersAreIndependent()
    {
        var database = new Database();
        _ = await database.ExecuteSqlAsync($"SET query_memory_bytes = {Budget}", CancellationToken.None);
        var query = database.Current.QuerySql(Replacement.Replace(" AS (", " AS NOT MATERIALIZED (", StringComparison.Ordinal), CancellationToken.None);
        var first = SqlSpillFixture.Render(await query.ToArrayAsync());
        await Assert.That(SqlSpillFixture.Render(await query.ToArrayAsync())).IsEqualTo(first);
    }

    /// <summary>Every logical limit still names its setting after the state has spilled.</summary>
    /// <param name="setting">Limited resource.</param>
    /// <param name="value">Insufficient value.</param>
    /// <returns>Test completion.</returns>
    [Test]
    [Arguments("recursive_max_iterations", 1)]
    [Arguments("recursive_max_rows", 170)]
    [Arguments("recursive_max_bytes", 30_000)]
    [Arguments("buffer_max_rows", 150)]
    public async Task LogicalLimitsMatchRows(string setting, int value)
    {
        var database = new Database();
        _ = await database.ExecuteSqlAsync($"SET {setting} = {value}", CancellationToken.None);
        var error = await Assert.That(async () => await database.Current.QuerySql(Replacement, CancellationToken.None).ToArrayAsync()).Throws<InvalidOperationException>();
        await Assert.That(error!.Message).Contains(setting);
        await SqlSpillFixture.AssertFailsAsync(database, Replacement, (Budget, long.MaxValue), setting);
    }

    /// <summary>Quota and workspace failures name the setting and release the state.</summary>
    /// <param name="memory">Memory budget.</param>
    /// <param name="disk">Temporary disk budget.</param>
    /// <param name="setting">Expected setting.</param>
    /// <returns>Test completion.</returns>
    [Test]
    [Arguments(Budget, 24L, "query_spill_bytes")]
    [Arguments(Budget, 20_000L, "query_spill_bytes")]
    [Arguments(4_096, long.MaxValue, "query_memory_bytes")]
    [Arguments(8_192, long.MaxValue, "query_memory_bytes")]
    [MethodImpl(MethodImplOptions.AggressiveInlining)]
    public Task ResourceFailuresReleaseState(int memory, long disk, string setting) =>
        SqlSpillFixture.AssertFailsAsync(new(), Replacement, (memory, disk), setting);

    /// <summary>Early disposal and cancellation release spilled state after the first result.</summary>
    /// <param name="cancel">Whether to cancel before the next row.</param>
    /// <returns>Test completion.</returns>
    [Test]
    [Arguments(false)]
    [Arguments(true)]
    public async Task EarlyExitReleasesState(bool cancel)
    {
        var database = new Database();
        _ = await database.ExecuteSqlAsync($"SET query_memory_bytes = {Budget}", CancellationToken.None);
        using var account = new SqlQueryResources(Budget, long.MaxValue);
        using var scope = new SqlStatementLimits.AccountScope(account);
        using var source = new CancellationTokenSource();
        var sql = Replacement.Replace(" AS (", " AS NOT MATERIALIZED (", StringComparison.Ordinal);
        await using (var reader = database.Current.QuerySql(sql, source.Token).GetAsyncEnumerator(source.Token))
        {
            await Assert.That(await reader.MoveNextAsync()).IsTrue();
            await Assert.That(account.SpillBytesWritten).IsGreaterThan(0L);
            if (cancel)
            {
                await source.CancelAsync();
                await Assert.That(async () => await reader.MoveNextAsync()).Throws<OperationCanceledException>();
            }
        }

        await SqlSpillFixture.ReleasedAsync(account);
    }

    /// <summary>A partition larger than one pass is folded in several passes without losing encounter order.</summary>
    /// <returns>Test completion.</returns>
    [Test]
    public async Task StoreFoldsPartitionsInPasses()
    {
        const int keys = 200;
        const int generations = 2;
        using var account = new SqlQueryResources(Budget, long.MaxValue);
        var plan = Plan();
        using (var store = new SqlKeyedSpillStore(account, plan, CancellationToken.None))
        {
            store.Seed([]);
            for (var ordinal = 0; ordinal < keys * generations; ordinal++)
            {
                var row = Candidate((keys - 1 - (ordinal % keys)).ToString(CultureInfo.InvariantCulture), ordinal);
                store.Append(plan.ReadKey(row), row, ordinal);
            }

            using var changes = new SqlRecursiveSpillBuffer(account, plan.Names);
            await store.FoldAsync(new(), false, changes);
            await CheckAsync(await changes.ToArrayAsync());
            await CheckAsync(await store.ReadAsync(false).ToArrayAsync());
        }

        await SqlSpillFixture.ReleasedAsync(account);

        static async Task CheckAsync(Row[] rows)
        {
            await Assert.That(rows.Length).IsEqualTo(keys);
            for (var index = 0; index < rows.Length; index++)
            {
                await Assert.That(rows[index]["id"]).IsEqualTo((keys - 1 - index).ToString(CultureInfo.InvariantCulture));
                await Assert.That(rows[index]["v"]).IsEqualTo(keys + index);
            }
        }
    }

    /// <summary>An exhausted account rejects the store and leaves the caller's reservation intact.</summary>
    /// <returns>Test completion.</returns>
    [Test]
    public async Task StoreRejectsAnExhaustedAccount()
    {
        using var account = new SqlQueryResources(Budget, long.MaxValue);
        await Assert.That(account.TryReserve(Budget)).IsTrue();
        var error = await Assert.That(() => new SqlKeyedSpillStore(account, Plan(), CancellationToken.None)).Throws<InvalidOperationException>();
        await Assert.That(error!.Message).Contains("query_memory_bytes");
        await Assert.That(account.MemoryReservedBytes).IsEqualTo((long)Budget);
        account.Release(Budget);
    }

    /// <summary>Resident candidates move to storage when another operator holds the remaining memory.</summary>
    /// <returns>Test completion.</returns>
    [Test]
    public async Task SharedAccountForcesSpillBeforeTheResidentShare()
    {
        const int available = 200_000;
        const long wide = 100_000;
        using var account = new SqlQueryResources(Large, long.MaxValue);
        await Assert.That(account.TryReserve(Large - available)).IsTrue();
        var sources = (Working: new SqlRecursiveSource(), History: new SqlRecursiveSource());
        using (var state = new SqlKeyedSpillState(account, Plan(), (false, false), sources, CancellationToken.None))
        {
            await Assert.That(state.Accept(Candidate("a", 1), new(), wide)).IsFalse();
            await Assert.That(account.OwnedSpillFileCount).IsEqualTo(1);
        }

        await Assert.That(account.MemoryReservedBytes).IsEqualTo((long)(Large - available));
        await Assert.That(account.OwnedSpillFileCount).IsEqualTo(0);
        account.Release(Large - available);
    }

    /// <summary>Creates a text key with a replaced payload.</summary>
    /// <returns>Bound layout.</returns>
    private static SqlRecursiveKey Plan()
    {
        var seed = new SqlResult(["id", "v"], AsyncEnumerable.Empty<Row>());
        return new(seed with { Origin = new SqlSetPlan(seed, seed, seed.Names, false, CancellationToken.None).Origin }, "id");
    }

    /// <summary>Creates a candidate row.</summary>
    /// <param name="id">Key.</param>
    /// <param name="value">Payload.</param>
    /// <returns>Row.</returns>
    private static Dictionary<string, object?> Candidate(string id, int value) => new(StringComparer.OrdinalIgnoreCase) { ["id"] = id, ["v"] = value };
}
