// Copyright (c) 2019-2026 Chris Pulman and contributors. All rights reserved.
// Chris Pulman and contributors licenses this file to you under the MIT license.
// See the LICENSE file in the project root for full license information.

using System.Globalization;

namespace ReactiveDB.Tests;

/// <summary>Checks SQL integer join lowering, multiplicity, ordering and statement boundaries.</summary>
public sealed class SqlIntegerJoinTests
{
    /// <summary>Canonical OPTIMIZER-08 duplicate fixture.</summary>
    private const string Multiplicity = "SELECT COUNT(*) AS n FROM (VALUES (1),(1)) a(x) JOIN (VALUES (1),(1),(1)) b(y) ON a.x=b.y";

    /// <summary>Number of matching rows in the canonical duplicate fixture.</summary>
    private const int CanonicalMatches = 6;

    /// <summary>Worker count for partitioned differential cases.</summary>
    private const int ParallelWorkers = 4;

    /// <summary>Declared type for the bound test keys.</summary>
    private const string IntegerDeclaration = "INTEGER";

    /// <summary>Single-worker plan name.</summary>
    private const string SerialPlan = "integer batch join";

    /// <summary>Partitioned plan name.</summary>
    private const string PartitionedPlan = "partitioned integer batch join";

    /// <summary>One and several workers preserve the canonical duplicate product.</summary>
    /// <param name="workers">Partition worker limit.</param>
    /// <param name="spill">Whether to force bounded disk execution.</param>
    /// <returns>Test completion.</returns>
    [Test]
    [Arguments(1, false)]
    [Arguments(ParallelWorkers, false)]
    [Arguments(1, true)]
    [Arguments(ParallelWorkers, true)]
    public async Task Optimizer08Multiplicity(int workers, bool spill)
    {
        var previous = SqlIntegerJoin.WorkerLimit;
        SqlIntegerJoin.WorkerLimit = workers;
        try
        {
            var db = new Database();
            if (spill)
            {
                _ = await db.ExecuteSqlAsync("SET query_memory_bytes = 512", default);
            }

            var row = await db.Current.QuerySql(Multiplicity, default).SingleAsync();
            await Assert.That(row["n"]).IsEqualTo((long)CanonicalMatches);
            var plan = await db.Current.QuerySql($"EXPLAIN ANALYZE {Multiplicity}", default).ToArrayAsync();
            await Assert.That(Field(plan, "join")).IsEqualTo(workers == 1 ? SerialPlan : PartitionedPlan);
            if (spill)
            {
                await Assert.That(long.Parse(Field(plan, "spill_bytes_written"), CultureInfo.InvariantCulture)).IsGreaterThan(0L);
            }
        }
        finally
        {
            SqlIntegerJoin.WorkerLimit = previous;
        }
    }

    /// <summary>Finite budgets select the path without an internal worker override.</summary>
    /// <returns>Test completion.</returns>
    [Test]
    public async Task FiniteBudgetSelectsIntegerJoin()
    {
        var previous = SqlIntegerJoin.WorkerLimit;
        SqlIntegerJoin.WorkerLimit = null;
        try
        {
            var db = new Database();
            _ = await db.ExecuteSqlAsync("SET query_memory_bytes = 65536", default);
            var plan = await db.Current.QuerySql($"EXPLAIN {Multiplicity}", default).ToArrayAsync();
            await Assert.That(Field(plan, "join").Contains(SerialPlan, StringComparison.Ordinal)).IsTrue();
            await Assert.That((await db.Current.QuerySql(Multiplicity, default).SingleAsync())["n"]).IsEqualTo((long)CanonicalMatches);
        }
        finally
        {
            SqlIntegerJoin.WorkerLimit = previous;
        }
    }

    /// <summary>Spilled payloads preserve nullable cells, CLR integer widths and natural duplicate order.</summary>
    /// <param name="workers">Partition worker limit.</param>
    /// <param name="spill">Whether to spill the build payload.</param>
    /// <returns>Test completion.</returns>
    [Test]
    [Arguments(1, false)]
    [Arguments(ParallelWorkers, false)]
    [Arguments(ParallelWorkers, true)]
    public async Task LeftJoinPreservesPayloadAndOrder(int workers, bool spill)
    {
        var previous = SqlIntegerJoin.WorkerLimit;
        SqlIntegerJoin.WorkerLimit = workers;
        try
        {
            var db = new Database();
            _ = await db.ExecuteSqlAsync("CREATE TABLE probes (k INTEGER, seq INTEGER)", default);
            _ = await db.ExecuteSqlAsync("CREATE TABLE builds (k BIGINT, payload INTEGER, wide BIGINT)", default);
            _ = await db.ExecuteSqlAsync("INSERT INTO probes VALUES (2,0),(1,1),(NULL,2),(9,3),(1,4)", default);
            _ = await db.ExecuteSqlAsync("INSERT INTO builds VALUES (1,20,9223372036854775807),(NULL,99,99),(2,NULL,-9223372036854775807),(1,10,NULL)", default);
            if (spill)
            {
                _ = await db.ExecuteSqlAsync("SET query_memory_bytes = 1024", default);
            }

            const string sql = "SELECT a.seq AS seq, b.payload AS payload, b.wide AS wide FROM probes a LEFT JOIN builds b ON a.k=b.k";
            var rows = await db.Current.QuerySql(sql, default).ToArrayAsync();
            int[] sequences = [0, 1, 1, 2, 3, 4, 4];
            object?[] payloads = [null, 20, 10, null, null, 20, 10];
            object?[] wide = [-long.MaxValue, long.MaxValue, null, null, null, long.MaxValue, null];
            await Assert.That(rows.Length).IsEqualTo(sequences.Length);
            for (var index = 0; index < rows.Length; index++)
            {
                await Assert.That(rows[index]["seq"]).IsEqualTo(sequences[index]);
                await Assert.That(rows[index]["payload"]).IsEqualTo(payloads[index]);
                await Assert.That(rows[index]["wide"]).IsEqualTo(wide[index]);
            }
        }
        finally
        {
            SqlIntegerJoin.WorkerLimit = previous;
        }
    }

    /// <summary>Composite comparisons stay on the semantic fallback even with a worker override.</summary>
    /// <returns>Test completion.</returns>
    [Test]
    public async Task CompositeKeysUseFallback()
    {
        var previous = SqlIntegerJoin.WorkerLimit;
        SqlIntegerJoin.WorkerLimit = ParallelWorkers;
        try
        {
            var db = new Database();
            const int expectedMatches = 2;
            const string sql = "SELECT COUNT(*) AS n FROM (VALUES (1,2),(1,3),(NULL,2)) a(k,v) JOIN (VALUES (1,2),(1,2),(1,4),(NULL,2)) b(k,v) ON a.k=b.k AND a.v=b.v";
            await Assert.That((await db.Current.QuerySql(sql, default).SingleAsync())["n"]).IsEqualTo((long)expectedMatches);
            var plan = await db.Current.QuerySql($"EXPLAIN {sql}", default).ToArrayAsync();
            await Assert.That(Field(plan, "join")).IsEqualTo("row");
        }
        finally
        {
            SqlIntegerJoin.WorkerLimit = previous;
        }
    }

    /// <summary>Captured row limits fail before output even after the session is reset.</summary>
    /// <returns>Test completion.</returns>
    [Test]
    public async Task CapturesBufferLimit()
    {
        var previous = SqlIntegerJoin.WorkerLimit;
        SqlIntegerJoin.WorkerLimit = ParallelWorkers;
        try
        {
            var db = new Database();
            _ = await db.ExecuteSqlAsync("SET buffer_max_rows = 2", default);
            var query = db.Current.QuerySql(Multiplicity, default);
            _ = await db.ExecuteSqlAsync("RESET buffer_max_rows", default);
            var error = await Assert.That(async () => await query.AnyAsync()).Throws<InvalidOperationException>();
            await Assert.That(error!.Message).Contains("buffer_max_rows");
            await Assert.That((await db.Current.QuerySql(Multiplicity, default).SingleAsync())["n"]).IsEqualTo((long)CanonicalMatches);
        }
        finally
        {
            SqlIntegerJoin.WorkerLimit = previous;
        }
    }

    /// <summary>Large skewed and distributed builds survive parallel completion and bounded spill.</summary>
    /// <param name="skew">Whether every build row shares one key.</param>
    /// <param name="spill">Whether the build exceeds its memory account.</param>
    /// <returns>Test completion.</returns>
    [Test]
    [Arguments(false, false)]
    [Arguments(true, false)]
    [Arguments(false, true)]
    [Arguments(true, true)]
    public async Task ParallelBuildPreservesMultiplicity(bool skew, bool spill)
    {
        var previous = SqlIntegerJoin.WorkerLimit;
        SqlIntegerJoin.WorkerLimit = ParallelWorkers;
        try
        {
            var db = new Database();
            if (spill)
            {
                _ = await db.ExecuteSqlAsync("SET query_memory_bytes = 16384", default);
            }

            const long buildRows = 4096;
            const int skewProbes = 2;
            var key = skew ? "CAST(1 AS INTEGER)" : "CAST(i % 4 AS INTEGER)";
            var probe = skew ? "(VALUES (1),(1)) a(x)" : "(VALUES (0),(1),(2),(3)) a(x)";
            var sql = $"SELECT COUNT(*) AS n FROM {probe} JOIN (SELECT {key} AS y FROM range({buildRows}) t(i)) b ON a.x=b.y";
            await Assert.That((await db.Current.QuerySql(sql, default).SingleAsync())["n"]).IsEqualTo(skew ? buildRows * skewProbes : buildRows);
            var plan = await db.Current.QuerySql($"EXPLAIN ANALYZE {sql}", default).ToArrayAsync();
            await Assert.That(Field(plan, "join")).IsEqualTo(PartitionedPlan);
            if (spill)
            {
                await Assert.That(long.Parse(Field(plan, "spill_bytes_written"), CultureInfo.InvariantCulture)).IsGreaterThan(0L);
            }
        }
        finally
        {
            SqlIntegerJoin.WorkerLimit = previous;
        }
    }

    /// <summary>Spill quota errors name the setting and a later statement can succeed after reset.</summary>
    /// <returns>Test completion.</returns>
    [Test]
    public async Task SpillQuotaFailureAndReset()
    {
        var previous = SqlIntegerJoin.WorkerLimit;
        SqlIntegerJoin.WorkerLimit = ParallelWorkers;
        try
        {
            var db = new Database();
            _ = await db.ExecuteSqlAsync("SET query_memory_bytes = 512", default);
            _ = await db.ExecuteSqlAsync("SET query_spill_bytes = 24", default);
            var error = await Assert.That(async () => await db.Current.QuerySql(Multiplicity, default).AnyAsync()).Throws<InvalidOperationException>();
            await Assert.That(error!.Message).Contains("query_spill_bytes");
            _ = await db.ExecuteSqlAsync("RESET query_spill_bytes", default);
            await Assert.That((await db.Current.QuerySql(Multiplicity, default).SingleAsync())["n"]).IsEqualTo((long)CanonicalMatches);
        }
        finally
        {
            SqlIntegerJoin.WorkerLimit = previous;
        }
    }

    /// <summary>Deferred integer joins keep the captured session zone across later session changes.</summary>
    /// <returns>Test completion.</returns>
    [Test]
    public async Task CapturesSessionTimeZone()
    {
        var previous = SqlIntegerJoin.WorkerLimit;
        SqlIntegerJoin.WorkerLimit = ParallelWorkers;
        try
        {
            var db = new Database();
            _ = await db.ExecuteSqlAsync("SET TimeZone = 'Asia/Kolkata'", default);
            const string sql = "SELECT a.x AS x, strftime(TIMESTAMPTZ '2024-01-01 00:00:00+00', '%H:%M %z') AS local_time "
                + "FROM (VALUES (1),(1)) a(x) JOIN (VALUES (1),(1),(1)) b(y) ON a.x=b.y";
            var captured = db.Current.QuerySql(sql, default);
            _ = await db.ExecuteSqlAsync("SET TimeZone = 'UTC'", default);
            var oldRows = await captured.ToArrayAsync();
            var freshRows = await db.Current.QuerySql(sql, default).ToArrayAsync();
            await Assert.That(oldRows.Length).IsEqualTo(CanonicalMatches);
            await Assert.That(freshRows.Length).IsEqualTo(CanonicalMatches);
            foreach (var row in oldRows)
            {
                await Assert.That(row["local_time"]).IsEqualTo("05:30 +05:30");
            }

            foreach (var row in freshRows)
            {
                await Assert.That(row["local_time"]).IsEqualTo("00:00 +00");
            }
        }
        finally
        {
            SqlIntegerJoin.WorkerLimit = previous;
        }
    }

    /// <summary>Both statement and consumer cancellation interrupt duplicate output after its first row.</summary>
    /// <param name="producer">Whether to cancel the statement token.</param>
    /// <returns>Test completion.</returns>
    [Test]
    [Arguments(false)]
    [Arguments(true)]
    public async Task CancellationAfterPrefix(bool producer)
    {
        var previous = SqlIntegerJoin.WorkerLimit;
        SqlIntegerJoin.WorkerLimit = ParallelWorkers;
        try
        {
            var db = new Database();
            _ = await db.ExecuteSqlAsync("SET query_memory_bytes = 4096", default);
            using var statement = new CancellationTokenSource();
            using var consumer = new CancellationTokenSource();
            const string sql = "SELECT a.x FROM (VALUES (1),(1)) a(x) JOIN (SELECT CAST(1 AS INTEGER) AS y FROM range(4096)) b ON a.x=b.y";
            await using (var cursor = db.Current.QuerySql(sql, statement.Token).GetAsyncEnumerator(consumer.Token))
            {
                await Assert.That(await cursor.MoveNextAsync()).IsTrue();
                await (producer ? statement : consumer).CancelAsync();
                await Assert.That(async () => await cursor.MoveNextAsync()).Throws<OperationCanceledException>();
            }

            await Assert.That((await db.Current.QuerySql(Multiplicity, default).SingleAsync())["n"]).IsEqualTo((long)CanonicalMatches);
        }
        finally
        {
            SqlIntegerJoin.WorkerLimit = previous;
        }
    }

    /// <summary>Observes separately supplied statement and enumeration tokens at the join boundary.</summary>
    /// <returns>Test completion.</returns>
    [Test]
    public async Task DistinctTokensCancelTheBoundJoin()
    {
        var previous = SqlIntegerJoin.WorkerLimit;
        SqlIntegerJoin.WorkerLimit = 1;
        try
        {
            using var statement = new CancellationTokenSource();
            using var consumer = new CancellationTokenSource();
            var release = new TaskCompletionSource(TaskCreationOptions.RunContinuationsAsynchronously);
            var rows = BindIntegerRows(WaitForBuild(release.Task), statement.Token);
            const int matchingRows = 2;
            var count = rows.CountAsync(consumer.Token);
            var completedEarly = count.IsCompleted;
            release.SetResult();
            await Assert.That(completedEarly).IsFalse();
            await Assert.That(await count).IsEqualTo(matchingRows);
            await using var cursor = rows.GetAsyncEnumerator(consumer.Token);
            await Assert.That(await cursor.MoveNextAsync()).IsTrue();
            await consumer.CancelAsync();
            await Assert.That(async () => await cursor.MoveNextAsync()).Throws<OperationCanceledException>();
        }
        finally
        {
            SqlIntegerJoin.WorkerLimit = previous;
        }
    }

    /// <summary>Waits for asynchronous build disposal before surfacing a statement limit error.</summary>
    /// <returns>Test completion.</returns>
    [Test]
    public async Task BuildFailureAwaitsInputDisposal()
    {
        var previous = SqlIntegerJoin.WorkerLimit;
        SqlIntegerJoin.WorkerLimit = 1;
        try
        {
            using var scope = new SqlStatementLimits.Scope(new() { BufferRows = 0 });
            var release = new TaskCompletionSource(TaskCreationOptions.RunContinuationsAsynchronously);
            var rows = BindIntegerRows(DisposeAfter(release.Task), default);
            var read = rows.FirstAsync();
            var completedEarly = read.IsCompleted;
            release.SetResult();
            await Assert.That(completedEarly).IsFalse();
            var error = await Assert.That(async () => await read).Throws<InvalidOperationException>();
            await Assert.That(error!.Message).Contains("buffer_max_rows");
        }
        finally
        {
            SqlIntegerJoin.WorkerLimit = previous;
        }
    }

    /// <summary>Confirms the general operator and ordinary integer misses under a finite budget.</summary>
    /// <param name="tail">Join and condition under test.</param>
    /// <param name="count">Expected result count.</param>
    /// <param name="general">Whether this shape requires the general key operator.</param>
    /// <returns>Test completion.</returns>
    [Test]
    [Arguments("JOIN (VALUES (2)) b(y) ON a.x=b.y", 0, false)]
    [Arguments("FULL JOIN (VALUES (2)) b(y) ON a.x=b.y", 2, true)]
    [Arguments("JOIN (VALUES (1)) b(y) ON a.x IS NOT DISTINCT FROM b.y", 1, true)]
    [Arguments("JOIN (VALUES (1,'text')) b(y,v) ON a.x=b.y", 1, true)]
    [Arguments("JOIN (VALUES (1)) b(x) USING (x)", 1, true)]
    public async Task UnsupportedShapesAndIntegerMisses(string tail, long count, bool general)
    {
        var db = new Database();
        _ = await db.ExecuteSqlAsync("SET query_memory_bytes = 4096", default);
        var sql = $"SELECT COUNT(*) AS n FROM (VALUES (1)) a(x) {tail}";
        var plan = await db.Current.QuerySql($"EXPLAIN {sql}", default).ToArrayAsync();
        await Assert.That(Field(plan, "join") == "packed key join").IsEqualTo(general);
        await Assert.That((await db.Current.QuerySql(sql, default).SingleAsync())["n"]).IsEqualTo(count);
    }

    /// <summary>Declines source metadata that cannot be represented by an integer build and probe.</summary>
    /// <param name="metadata">Input property outside the supported subset.</param>
    /// <returns>Test completion.</returns>
    [Test]
    [Arguments("chain")]
    [Arguments("probe collation")]
    [Arguments("build collation")]
    [Arguments("hidden build")]
    [Arguments("untyped build")]
    [Arguments("noninteger probe")]
    public async Task MetadataFallbacks(string metadata)
    {
        var previous = SqlIntegerJoin.WorkerLimit;
        SqlIntegerJoin.WorkerLimit = ParallelWorkers;
        try
        {
            var origin = new SqlOrigin(null, System.Text.RegularExpressions.Match.Empty);
            switch (metadata)
            {
                case "build collation":
                {
                    origin = origin with { Policies = [new(SqlCollation.Binary)] };
                    break;
                }

                case "hidden build":
                {
                    origin = origin with { Hidden = new(StringComparer.OrdinalIgnoreCase) { ["rowid"] = "BIGINT" } };
                    break;
                }
            }

            string?[] leftTypes = metadata switch { "chain" => [], "noninteger probe" => ["VARCHAR"], _ => [IntegerDeclaration] };
            SqlTextPolicy[]? leftPolicies = metadata == "probe collation" ? [new(SqlCollation.Binary)] : null;
            string?[] rightTypes = metadata == "untyped build" ? [null] : [IntegerDeclaration];
            var rightRows = Array.Empty<IReadOnlyDictionary<string, object?>>().ToAsyncEnumerable();
            var right = new SqlResult(["y"], rightRows, metadata == "untyped build" ? null : origin);
            var plan = SqlIntegerJoin.TryBind(
                Array.Empty<object>().ToAsyncEnumerable(),
                right,
                (["x"], leftTypes, leftPolicies),
                rightTypes,
                ("x", "y", false),
                ("INNER", []),
                default);
            await Assert.That(plan is null).IsTrue();
        }
        finally
        {
            SqlIntegerJoin.WorkerLimit = previous;
        }
    }

    /// <summary>Releases spill after a consumer stops early and supports the row-engine override.</summary>
    /// <returns>Test completion.</returns>
    [Test]
    public async Task DisposalReleasesPackedSpill()
    {
        const int memoryBudget = 512;
        var db = new Database();
        _ = await db.ExecuteSqlAsync($"SET query_memory_bytes = {memoryBudget}", default);
        using var resources = new SqlQueryResources(memoryBudget, long.MaxValue);
        using var scope = new SqlStatementLimits.AccountScope(resources);
        var sql = Multiplicity.Replace("COUNT(*) AS n", "a.x AS x", StringComparison.Ordinal);
        await Assert.That((await db.Current.QuerySql(sql, default).FirstAsync())["x"]).IsEqualTo(1);
        await Assert.That(resources.SpillBytesWritten).IsGreaterThan(0L);
        await Assert.That(resources.SpillReservedBytes).IsZero();
        await Assert.That(resources.MemoryReservedBytes).IsZero();
        await Assert.That(resources.OwnedSpillFileCount).IsZero();

        var enabled = SqlVectorization.Enabled;
        SqlVectorization.Enabled = false;
        try
        {
            var plan = await db.Current.QuerySql($"EXPLAIN {sql}", default).ToArrayAsync();
            await Assert.That(Field(plan, "join")).IsEqualTo("row");
        }
        finally
        {
            SqlVectorization.Enabled = enabled;
        }
    }

    /// <summary>Rejects insufficient memory for either spill workspace and succeeds after reset.</summary>
    /// <param name="budget">Finite byte allowance.</param>
    /// <returns>Test completion.</returns>
    [Test]
    [Arguments(32)]
    [Arguments(224)]
    public async Task InsufficientSpillWorkspace(int budget)
    {
        var db = new Database();
        _ = await db.ExecuteSqlAsync($"SET query_memory_bytes = {budget}", default);
        var error = await Assert.That(async () => await db.Current.QuerySql(Multiplicity, default).AnyAsync()).Throws<InvalidOperationException>();
        await Assert.That(error!.Message).Contains("query_memory_bytes");
        _ = await db.ExecuteSqlAsync("RESET query_memory_bytes", default);
        await Assert.That((await db.Current.QuerySql(Multiplicity, default).SingleAsync())["n"]).IsEqualTo((long)CanonicalMatches);
    }

    /// <summary>Validates fixed-stride reads, including a requested block at the end of the stream.</summary>
    /// <returns>Test completion.</returns>
    [Test]
    public async Task FixedBlocksRejectMissingPayload()
    {
        using var account = new SqlQueryResources(long.MaxValue, long.MaxValue);
        using (var file = new SqlSpillFile(account, sizeof(int)))
        {
            byte[] expected = [1, 2, 3, 4];
            file.WriteBlock(expected);
            await Assert.That(file.ReadFixedBlock(0, sizeof(int), default)).IsEquivalentTo(expected);
            await Assert.That(() => file.ReadFixedBlock(1, sizeof(int), default)).Throws<InvalidDataException>();
        }

        await Assert.That(account.OwnedSpillFileCount).IsZero();
        await Assert.That(account.SpillReservedBytes).IsZero();
    }

    /// <summary>Binds an integer operator with two probe rows and the specified build input.</summary>
    /// <param name="build">Build-side rows.</param>
    /// <param name="token">Statement token.</param>
    /// <returns>The bound join.</returns>
    private static IAsyncEnumerable<SqlJoinPair> BindIntegerRows(IAsyncEnumerable<IReadOnlyDictionary<string, object?>> build, CancellationToken token)
    {
        IReadOnlyDictionary<string, object?> probe = new Dictionary<string, object?> { ["x"] = 1 };
        return SqlIntegerJoin.TryBind(
            new object[] { probe, probe }.ToAsyncEnumerable(),
            new(["y"], build),
            (["x"], [IntegerDeclaration], null),
            [IntegerDeclaration],
            ("x", "y", false),
            ("INNER", []),
            token)!;
    }

    /// <summary>Waits for release before supplying a build row.</summary>
    /// <param name="release">Test-provided read completion.</param>
    /// <returns>Build source with a controllable asynchronous read.</returns>
    private static async IAsyncEnumerable<IReadOnlyDictionary<string, object?>> WaitForBuild(Task release)
    {
        await release.ConfigureAwait(false);
        yield return new Dictionary<string, object?> { ["y"] = 1 };
    }

    /// <summary>Supplies a build row and waits for release on disposal.</summary>
    /// <param name="release">Test-provided disposal completion.</param>
    /// <returns>Build source with controllable asynchronous cleanup.</returns>
    private static async IAsyncEnumerable<IReadOnlyDictionary<string, object?>> DisposeAfter(Task release)
    {
        try
        {
            yield return new Dictionary<string, object?> { ["y"] = 1 };
        }
        finally
        {
            await release.ConfigureAwait(false);
        }
    }

    /// <summary>Reads one explain field without hiding absent instrumentation.</summary>
    /// <param name="rows">Explain output.</param>
    /// <param name="key">Requested field.</param>
    /// <returns>Rendered metric.</returns>
    private static string Field(IReadOnlyDictionary<string, object?>[] rows, string key) =>
        (string)Array.Find(rows, row => Equals(row["explain_key"], key))!["explain_value"]!;
}
