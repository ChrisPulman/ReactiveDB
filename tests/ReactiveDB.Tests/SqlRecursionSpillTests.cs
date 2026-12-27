// Copyright (c) 2019-2026 Chris Pulman and contributors. All rights reserved.
// Chris Pulman and contributors licenses this file to you under the MIT license.
// See the LICENSE file in the project root for full license information.

using Row = System.Collections.Generic.IReadOnlyDictionary<string, object?>;

namespace ReactiveDB.Tests;

/// <summary>Checks bounded recursive execution and ownership of its packed spill runs.</summary>
public sealed class SqlRecursionSpillTests
{
    /// <summary>Working memory shared by all recursive members.</summary>
    private const int Budget = 65_536;

    /// <summary>Setting named by replay memory errors.</summary>
    private const string MemorySetting = "query_memory_bytes";

    /// <summary>Physical plan field reported when binding recursion.</summary>
    private const string ExecutionField = "recursion_execution";

    /// <summary>Compares generation order and duplicate handling with unlimited execution.</summary>
    /// <param name="union">Recursive set operation.</param>
    /// <returns>Test completion.</returns>
    [Test]
    [Arguments("UNION")]
    [Arguments("UNION ALL")]
    public async Task OrdinaryRecursionMatchesRowsAndActuallySpills(string union)
    {
        var sql = $"WITH RECURSIVE t(n, v) AS (SELECT i % 90, REPEAT('x', 128) FROM range(180) s(i) {union} SELECT n + 180, v FROM t WHERE n < 360) SELECT n, v FROM t";
        var database = new Database();
        var expected = await database.Current.QuerySql(sql, default).ToArrayAsync();
        var rowPlan = await database.Current.QuerySql($"EXPLAIN {sql}", default).ToArrayAsync();
        await Assert.That(Metric(rowPlan, ExecutionField)).IsEqualTo("row");
        await Bound(database);
        using var account = new SqlQueryResources(Budget, long.MaxValue);
        using var scope = new SqlStatementLimits.AccountScope(account);
        var actual = await database.Current.QuerySql(sql, default).ToArrayAsync();
        await Assert.That(Values(actual, "n")).IsEqualTo(Values(expected, "n"));
        await Assert.That(Values(actual, "v")).IsEqualTo(Values(expected, "v"));
        await Assert.That(account.SpillBytesWritten).IsGreaterThan(0L);
        await Assert.That(account.PeakMemoryReservedBytes).IsLessThanOrEqualTo((long)Budget);
        await Released(account);
        var plan = await database.Current.QuerySql($"EXPLAIN {sql}", default).ToArrayAsync();
        await Assert.That(Metric(plan, ExecutionField)).IsEqualTo("packed-batch-spill");
    }

    /// <summary>Replays finite volatile rows without regenerating their side effects.</summary>
    /// <param name="mode">Materialization directive.</param>
    /// <returns>Test completion.</returns>
    [Test]
    [Arguments("")]
    [Arguments("NOT MATERIALIZED")]
    [Arguments("MATERIALIZED")]
    public async Task FiniteVolatileReplayEvaluatesEachRowOnce(string mode)
    {
        var database = new Database();
        _ = await database.ExecuteSqlAsync("CREATE SEQUENCE ids", default);
        await Bound(database);
        using var account = new SqlQueryResources(Budget, long.MaxValue);
        using var scope = new SqlStatementLimits.AccountScope(account);
        const int rowsPerScan = 100;
        var sql = $"WITH RECURSIVE t(n, v, payload) AS {mode} (SELECT 1, nextval('ids'), REPEAT('x', 128) "
            + $"UNION ALL SELECT n + 1, nextval('ids'), payload FROM t WHERE n < {rowsPerScan}) "
            + "SELECT n, v FROM t UNION ALL SELECT n, v FROM t";
        var rows = await database.ExecuteReturningAsync(sql, default);
        await Assert.That(rows.Count).IsEqualTo(rowsPerScan + rowsPerScan);
        for (var i = 0; i < rowsPerScan; i++)
        {
            await Assert.That(rows[i]["v"]).IsEqualTo(rows[i + rowsPerScan]["v"]);
        }

        var next = await database.ExecuteReturningAsync("SELECT nextval('ids') AS n", default);
        await Assert.That(next[0]["n"]).IsEqualTo(rowsPerScan + 1L);
        await Assert.That(account.SpillBytesWritten).IsGreaterThan(0L);
        await Released(account);
    }

    /// <summary>All volatile recursion directives retain lazy demand under an early limit.</summary>
    /// <param name="mode">Materialization directive.</param>
    /// <param name="nextId">Expected next sequence value.</param>
    /// <returns>Test completion.</returns>
    [Test]
    [Arguments("", 2L)]
    [Arguments("NOT MATERIALIZED", 2L)]
    [Arguments("MATERIALIZED", 2L)]
    public async Task EarlyLimitPreservesMaterializationDemand(string mode, long nextId)
    {
        var database = new Database();
        _ = await database.ExecuteSqlAsync("CREATE SEQUENCE ids", default);
        await Bound(database);
        var sql = $"WITH RECURSIVE t(n, v) AS {mode} (SELECT 1, nextval('ids') UNION ALL SELECT n + 1, nextval('ids') FROM t WHERE n < 100) SELECT v FROM t LIMIT 1";
        var rows = await database.ExecuteReturningAsync(sql, default);
        await Assert.That(rows.Count).IsEqualTo(1);
        var next = await database.ExecuteReturningAsync("SELECT nextval('ids') AS n", default);
        await Assert.That(next[0]["n"]).IsEqualTo(nextId);
    }

    /// <summary>Uses simultaneous previous generations and one logical row budget for mutual recursion.</summary>
    /// <returns>Test completion.</returns>
    [Test]
    public async Task MutualMembersShareGenerationAndRowLimit()
    {
        const string sql = "WITH RECURSIVE a(n) AS (SELECT 0 UNION ALL SELECT n + 1 FROM b WHERE n < 2), "
            + "b(n) AS (SELECT 10 UNION ALL SELECT n + 1 FROM a WHERE n < 2) SELECT n FROM a UNION ALL SELECT n FROM b";
        var database = new Database();
        var expected = await database.Current.QuerySql(sql, default).ToArrayAsync();
        await Bound(database);
        _ = await database.ExecuteSqlAsync($"SET recursive_max_rows = {expected.Length}", default);
        var actual = await database.Current.QuerySql(sql, default).ToArrayAsync();
        await Assert.That(Values(actual, "n")).IsEqualTo(Values(expected, "n"));
        _ = await database.ExecuteSqlAsync($"SET recursive_max_rows = {expected.Length - 1}", default);
        var error = await Assert.That(async () => await database.Current.QuerySql(sql, default).ToArrayAsync()).Throws<InvalidOperationException>();
        await Assert.That(error!.Message).Contains("recursive_max_rows");
    }

    /// <summary>Shares volatile cycle output using the selected execution path.</summary>
    /// <param name="key">Optional keyed state of the first member.</param>
    /// <param name="path">Expected plan field.</param>
    /// <returns>Test completion.</returns>
    [Test]
    [Arguments("", "packed-batch-spill")]
    [Arguments("USING KEY (n)", "packed-batch-spill")]
    public async Task VolatileMutualReplaySharesWork(string key, string path)
    {
        var calls = 0;
        var callback = ApplicationScalarFunction.Create<int, int>("app_tick", _ => ++calls);
        var database = new Database([new("ticks", "1.0.0", [callback])]);
        _ = await database.ExecuteSqlAsync("LOAD ticks", default);
        await Bound(database);
        var sql = $"WITH RECURSIVE a(n,v) {key} AS NOT MATERIALIZED (SELECT 0, app_tick(1) UNION ALL SELECT n+1, app_tick(v) FROM b WHERE n<1), "
            + "b(n,v) AS (SELECT 0, 0 UNION ALL SELECT n+1, v FROM a WHERE n<1) "
            + "SELECT v FROM a UNION ALL SELECT v FROM b UNION ALL SELECT v FROM a";
        var plan = await database.Current.QuerySql($"EXPLAIN {sql}", default).ToArrayAsync();
        await Assert.That(Metric(plan, ExecutionField)).IsEqualTo(path);
        await Assert.That(calls).IsEqualTo(0);
        await Assert.That(Values(await database.Current.QuerySql(sql, default).ToArrayAsync(), "v")).IsEqualTo("1,2,0,1,1,2");
    }

    /// <summary>Terminates a distinct cycle after each member rejects its previously generated row.</summary>
    /// <returns>Test completion.</returns>
    [Test]
    public async Task MutualUnionTerminatesOnDuplicateRows()
    {
        var database = new Database();
        await Bound(database);
        const string sql = "WITH RECURSIVE a(n) AS (SELECT 1 UNION SELECT n FROM b), "
            + "b(n) AS (SELECT 1 UNION SELECT n FROM a) SELECT n FROM a";
        await Assert.That(Values(await database.Current.QuerySql(sql, default).ToArrayAsync(), "n")).IsEqualTo("1");
    }

    /// <summary>Two staggered scans follow promotion, appends and cancellation independently.</summary>
    /// <returns>Test completion.</returns>
    [Test]
    public async Task GrowingReplayPreservesReaderPositions()
    {
        using var account = new SqlQueryResources(Budget, long.MaxValue);
        using (var buffer = new SqlRecursiveSpillBuffer(account, ["n"]))
        using (var stop = new CancellationTokenSource())
        using (var first = buffer.Read(stop.Token).GetEnumerator())
        using (var second = buffer.Read(default).GetEnumerator())
        {
            const int count = 100;
            const int stride = 2;
            for (var i = 0; i < count; i++)
            {
                buffer.Add(new Dictionary<string, object?> { ["n"] = i }, default);
                await Assert.That(first.MoveNext()).IsTrue();
                await Assert.That(first.Current["n"]).IsEqualTo(i);
                if (i % stride != 0)
                {
                    continue;
                }

                await Assert.That(second.MoveNext()).IsTrue();
                await Assert.That(second.Current["n"]).IsEqualTo(i / stride);
            }

            await Assert.That(account.SpillBytesWritten).IsGreaterThan(0L);
            buffer.Add(new Dictionary<string, object?> { ["n"] = count }, default);
            await stop.CancelAsync();
            await Assert.That(() => first.MoveNext()).Throws<OperationCanceledException>();
            for (var i = count / stride; i <= count; i++)
            {
                await Assert.That(second.MoveNext()).IsTrue();
                await Assert.That(second.Current["n"]).IsEqualTo(i);
            }

            await Assert.That(second.MoveNext()).IsFalse();
        }

        await Released(account);
    }

    /// <summary>Reuses one independent packed cursor per scan of a generation.</summary>
    /// <returns>Test completion.</returns>
    [Test]
    public async Task PackedGenerationReadersCanInterleave()
    {
        using var account = new SqlQueryResources(Budget, long.MaxValue);
        using (var buffer = new SqlRecursiveSpillBuffer(account, ["n"]))
        {
            const int count = 37;
            for (var i = 0; i < count; i++)
            {
                buffer.Add(new Dictionary<string, object?> { ["n"] = i }, default);
            }

            await using (var first = buffer.GetAsyncEnumerator())
            await using (var second = buffer.GetAsyncEnumerator())
            {
                for (var i = 0; i < count; i++)
                {
                    await Assert.That(await first.MoveNextAsync()).IsTrue();
                    await Assert.That(await second.MoveNextAsync()).IsTrue();
                    await Assert.That(first.Current["n"]).IsEqualTo(i);
                    await Assert.That(second.Current["n"]).IsEqualTo(i);
                }

                await Assert.That(await first.MoveNextAsync()).IsFalse();
                await Assert.That(await second.MoveNextAsync()).IsFalse();
            }

            var blocked = Budget - account.MemoryReservedBytes;
            await Assert.That(account.TryReserve(blocked)).IsTrue();
            await using var reader = buffer.GetAsyncEnumerator();
            var error = await Assert.That(async () => await reader.MoveNextAsync()).Throws<InvalidOperationException>();
            await Assert.That(error!.Message).Contains(MemorySetting);
            account.Release(blocked);
        }

        await Released(account);
    }

    /// <summary>A resident prefix can exceed the packed block limit when a later row forces promotion.</summary>
    /// <returns>Test completion.</returns>
    [Test]
    public async Task WideResidentPrefixReportsMemoryLimitOnPromotion()
    {
        const int memory = 32 * 1024 * 1024;
        const int block = 65_536;
        using var account = new SqlQueryResources(memory, long.MaxValue);
        using (var buffer = new SqlRecursiveSpillBuffer(account, ["v"]))
        {
            var prefix = new Dictionary<string, object?> { ["v"] = new byte[block] };
            buffer.Add(prefix, default);
            using (var reader = buffer.Read(default).GetEnumerator())
            {
                await Assert.That(reader.MoveNext()).IsTrue();
                await Assert.That(reader.Current).IsSameReferenceAs(prefix);
                await Assert.That(reader.MoveNext()).IsFalse();
            }

            const int triggerWidth = 32_768;
            var next = new Dictionary<string, object?> { ["v"] = new byte[triggerWidth] };
            var error = await Assert.That(() => buffer.Add(next, default)).Throws<InvalidOperationException>();
            await Assert.That(error!.Message).Contains(MemorySetting);
            await Assert.That(buffer.Count).IsEqualTo(1);
        }

        await Released(account);
    }

    /// <summary>Reports a row too wide for a reserved block without opening a spill file.</summary>
    /// <returns>Test completion.</returns>
    [Test]
    public async Task OversizedGenerationRowReportsMemoryLimit()
    {
        using var account = new SqlQueryResources(Budget, long.MaxValue);
        using var buffer = new SqlRecursiveSpillBuffer(account, ["v"]);
        const int oversizedWidth = 1_024;
        var row = new Dictionary<string, object?> { ["v"] = new string('x', oversizedWidth) };
        var error = await Assert.That(() => buffer.Add(row, default)).Throws<InvalidOperationException>();
        await Assert.That(error!.Message).Contains(MemorySetting);
        await Released(account);
    }

    /// <summary>Explicit materialization reaches errors beyond an outer limit for pure recursion.</summary>
    /// <returns>Test completion.</returns>
    [Test]
    public async Task MaterializedPureRecursionReachesLogicalLimit()
    {
        var database = new Database();
        await Bound(database);
        const string sql = "WITH RECURSIVE t(n) AS MATERIALIZED (SELECT 1 UNION ALL SELECT n + 1 FROM t WHERE n < 3) SELECT n FROM t";
        const string limited = $"{sql} LIMIT 1";
        await Assert.That(Values(await database.Current.QuerySql(sql, default).ToArrayAsync(), "n")).IsEqualTo("1,2,3");
        await Assert.That(await database.Current.QuerySql(limited, default).CountAsync()).IsEqualTo(1);
        _ = await database.ExecuteSqlAsync("SET recursive_max_rows = 2", default);
        var error = await Assert.That(async () => await database.Current.QuerySql(limited, default).ToArrayAsync()).Throws<InvalidOperationException>();
        await Assert.That(error!.Message).Contains("recursive_max_rows");
    }

    /// <summary>Links statement and reader cancellation for a bounded producer and releases it after a partial scan.</summary>
    /// <param name="sql">Recursive query producing three rows.</param>
    /// <returns>Test completion.</returns>
    [Test]
    [Arguments("WITH RECURSIVE t(n) AS (SELECT 1 UNION ALL SELECT n+1 FROM t WHERE n<3) SELECT n FROM t")]
    [Arguments("WITH RECURSIVE t(n,v) AS (SELECT 1,RANDOM() UNION ALL SELECT n+1,RANDOM() FROM t WHERE n<3) SELECT n FROM t")]
    [Arguments("WITH RECURSIVE a(n) AS (SELECT 1 UNION ALL SELECT n+1 FROM b WHERE n<3), "
        + "b(n) AS (SELECT 1 UNION ALL SELECT n+1 FROM a WHERE n<3) SELECT n FROM a")]
    public async Task DistinctReaderAndStatementTokensDisposeBoundedProducer(string sql)
    {
        var database = new Database();
        await Bound(database);
        using var account = new SqlQueryResources(Budget, long.MaxValue);
        using var scope = new SqlStatementLimits.AccountScope(account);
        using var statement = new CancellationTokenSource();
        using var reader = new CancellationTokenSource();
        var query = database.Current.QuerySql(sql, statement.Token);
        await Assert.That(Values(await query.ToArrayAsync(reader.Token), "n")).IsEqualTo("1,2,3");
        await using (var cursor = query.GetAsyncEnumerator(reader.Token))
        {
            await Assert.That(await cursor.MoveNextAsync()).IsTrue();
            await reader.CancelAsync();
            await Assert.That(async () => await cursor.MoveNextAsync()).Throws<OperationCanceledException>();
        }

        await Released(account);
    }

    /// <summary>Awaits an asynchronous anchor and its cleanup when a bounded mutual reader stops.</summary>
    /// <returns>Test completion.</returns>
    [Test]
    public async Task MutualSpillAwaitsAsynchronousInputAndDisposal()
    {
        using var account = new SqlQueryResources(Budget, long.MaxValue);
        using var scope = new SqlStatementLimits.AccountScope(account);
        var produce = new TaskCompletionSource(TaskCreationOptions.RunContinuationsAsynchronously);
        var finish = new TaskCompletionSource(TaskCreationOptions.RunContinuationsAsynchronously);
        var anchor = new SqlResult(["n"], Anchor());
        var seed = anchor with { Origin = new SqlSetPlan(anchor, anchor, anchor.Names, false, default).Origin };
        var empty = seed with { Rows = AsyncEnumerable.Empty<Row>() };
        SqlMutualRecursion.Plan[] plans = [new(seed, true, false, null, anchor), new(empty, true, false, null, empty)];
        var component = new SqlMutualRecursion(plans, _ => [empty, empty], true, default);
        var cursor = component.Read(0).Rows.GetAsyncEnumerator();
        try
        {
            var first = cursor.MoveNextAsync().AsTask();
            await Assert.That(first.IsCompleted).IsFalse();
            produce.SetResult();
            await Assert.That(await first).IsTrue();
            await Assert.That(cursor.Current["n"]).IsEqualTo(1);
        }
        finally
        {
            var disposal = cursor.DisposeAsync().AsTask();
            finish.SetResult();
            await disposal;
        }

        await Released(account);

        async IAsyncEnumerable<Row> Anchor()
        {
            await produce.Task;
            try
            {
                yield return new Dictionary<string, object?> { ["n"] = 1 };
            }
            finally
            {
                await finish.Task;
            }
        }
    }

    /// <summary>Preserves logical limits independently of physical spilling.</summary>
    /// <param name="setting">Logical recursion limit.</param>
    /// <param name="value">Insufficient limit.</param>
    /// <returns>Test completion.</returns>
    [Test]
    [Arguments("recursive_max_iterations", 1)]
    [Arguments("recursive_max_rows", 2)]
    [Arguments("recursive_max_bytes", 100)]
    public async Task LogicalLimitsStillFailAndReleaseRuns(string setting, int value)
    {
        var database = new Database();
        await Bound(database);
        _ = await database.ExecuteSqlAsync($"SET {setting} = {value}", default);
        using var account = new SqlQueryResources(Budget, long.MaxValue);
        using var scope = new SqlStatementLimits.AccountScope(account);
        const string sql = "WITH RECURSIVE t(n, v) AS (SELECT 1, REPEAT('x', 128) UNION ALL SELECT n + 1, v FROM t WHERE n < 4) SELECT n FROM t";
        var error = await Assert.That(async () => await database.Current.QuerySql(sql, default).ToArrayAsync()).Throws<InvalidOperationException>();
        await Assert.That(error!.Message).Contains(setting);
        await Released(account);
    }

    /// <summary>Quota and shared workspace errors release only resources owned by recursion.</summary>
    /// <param name="parentCharge">Memory already owned by the parent.</param>
    /// <param name="diskBudget">Available temporary disk.</param>
    /// <param name="setting">Expected failed resource.</param>
    /// <returns>Test completion.</returns>
    [Test]
    [Arguments(0, 24L, "query_spill_bytes")]
    [Arguments(Budget, long.MaxValue, MemorySetting)]
    public async Task ResourceFailuresReleaseOwnedRuns(int parentCharge, long diskBudget, string setting)
    {
        var database = new Database();
        await Bound(database);
        _ = await database.ExecuteSqlAsync($"SET query_spill_bytes = {diskBudget}", default);
        using var account = new SqlQueryResources(Budget, diskBudget);
        using var scope = new SqlStatementLimits.AccountScope(account);
        await Assert.That(account.TryReserve(parentCharge)).IsTrue();
        const string sql = "WITH RECURSIVE t(n, v) AS (SELECT i, REPEAT('x', 128) FROM range(180) s(i) UNION ALL SELECT n + 180, v FROM t WHERE n < 360) SELECT n FROM t";
        var error = await Assert.That(async () => await database.Current.QuerySql(sql, default).ToArrayAsync()).Throws<InvalidOperationException>();
        await Assert.That(error!.Message).Contains(setting);
        await Assert.That(account.MemoryReservedBytes).IsEqualTo((long)parentCharge);
        await Assert.That(account.SpillReservedBytes).IsEqualTo(0L);
        await Assert.That(account.OwnedSpillFileCount).IsEqualTo(0);
    }

    /// <summary>Early disposal and cancellation release a producer suspended after its first spilled result.</summary>
    /// <param name="cancel">Whether to cancel before reading another row.</param>
    /// <returns>Test completion.</returns>
    [Test]
    [Arguments(false)]
    [Arguments(true)]
    public async Task EarlyDisposalAndCancellationReleaseRuns(bool cancel)
    {
        var database = new Database();
        await Bound(database);
        using var account = new SqlQueryResources(Budget, long.MaxValue);
        using var scope = new SqlStatementLimits.AccountScope(account);
        using var cancellation = new CancellationTokenSource();
        const string sql = "WITH RECURSIVE t(n, v) AS MATERIALIZED (SELECT i, REPEAT('x', 128) FROM range(180) s(i) UNION ALL SELECT n + 180, v FROM t WHERE n < 360) SELECT n FROM t";
        await using (var reader = database.Current.QuerySql(sql, cancellation.Token).GetAsyncEnumerator(cancellation.Token))
        {
            await Assert.That(await reader.MoveNextAsync()).IsTrue();
            await Assert.That(account.SpillBytesWritten).IsGreaterThan(0L);
            if (cancel)
            {
                await cancellation.CancelAsync();
                await Assert.That(async () => await reader.MoveNextAsync()).Throws<OperationCanceledException>();
            }
        }

        await Released(account);
    }

    /// <summary>Enables bounded execution.</summary>
    /// <param name="database">Database to configure.</param>
    /// <returns>Configuration completion.</returns>
    private static async Task Bound(Database database) => _ = await database.ExecuteSqlAsync($"SET query_memory_bytes = {Budget}", default);

    /// <summary>Checks that statement disposal returned every recursive reservation.</summary>
    /// <param name="account">Shared statement account.</param>
    /// <returns>Assertion completion.</returns>
    private static async Task Released(SqlQueryResources account)
    {
        await Assert.That(account.MemoryReservedBytes).IsEqualTo(0L);
        await Assert.That(account.SpillReservedBytes).IsEqualTo(0L);
        await Assert.That(account.OwnedSpillFileCount).IsEqualTo(0);
        await Assert.That(account.CleanupFailures).IsEmpty();
    }

    /// <summary>Reads one column in generation order.</summary>
    /// <param name="rows">Output rows.</param>
    /// <param name="name">Column name.</param>
    /// <returns>Comparable value sequence.</returns>
    private static string Values(IEnumerable<Row> rows, string name)
    {
        var values = new List<object?>();
        foreach (var row in rows)
        {
            values.Add(row[name]);
        }

        return string.Join(",", values);
    }

    /// <summary>Reads a plan field.</summary>
    /// <param name="rows">Plan rows.</param>
    /// <param name="name">Field name.</param>
    /// <returns>Field value.</returns>
    private static string Metric(Row[] rows, string name) => (string)Array.Find(rows, row => Equals(row["explain_key"], name))!["explain_value"]!;
}
