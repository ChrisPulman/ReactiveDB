// Copyright (c) 2019-2026 Chris Pulman and contributors. All rights reserved.
// Chris Pulman and contributors licenses this file to you under the MIT license.
// See the LICENSE file in the project root for full license information.

namespace ReactiveDB.Tests;

/// <summary>Checks batch scans against scalar rows, including pagination and cancellation.</summary>
public sealed class SqlVectorizedSelectTests
{
    /// <summary>Unordered single-row page.</summary>
    private const string FirstQuery = "SELECT a FROM t LIMIT 1";

    /// <summary>Unordered direct keys are deduplicated before projection.</summary>
    private const string DistinctProjection = "scan, distinct, projection";

    /// <summary>Single-column input.</summary>
    private const string Schema = "a INTEGER";

    /// <summary>Two batches plus a partial tail.</summary>
    private const int RecordCount = 4099;

    /// <summary>Cancellation point inside a batch.</summary>
    private const int CancelAt = 17;

    /// <summary>Direct projections preserve values, nulls, aliases and input order across batch boundaries.</summary>
    /// <param name="count">Input records.</param>
    /// <returns>Test completion.</returns>
    [Test]
    [Arguments(0)]
    [Arguments(1)]
    [Arguments(2048)]
    [Arguments(RecordCount)]
    public async Task Equivalent(int count)
    {
        var db = await SqlVectorizedFixture.CreateAsync(count);
        string[] queries =
        [
            "SELECT * FROM t",
            "SELECT a FROM t WHERE s = 'x'",
            "SELECT a FROM t WHERE s IS NULL",
            "SELECT a FROM t WHERE a IS NULL",
            "SELECT a, b FROM t WHERE a > 0 AND b IS NOT NULL",
            "SELECT d FROM t WHERE d IS NULL OR (k IS NOT NULL AND a IS NULL)",
            "SELECT g FROM t WHERE a > 999999 AND g IS NULL",
            "SELECT a FROM t WHERE d > 0.5",
            "SELECT b AS big, a, s, d FROM t",
            "SELECT a, b FROM t WHERE a BETWEEN -10 AND 20 AND (b > 0 OR b < -100)",
            "SELECT s FROM t WHERE 0 < a OR b = 9223372036854775807 LIMIT 19 OFFSET 7",
            "SELECT a FROM t WHERE a > 999",
            "SELECT a FROM t LIMIT 0",
            "SELECT b FROM t LIMIT 9 OFFSET 2047",
            "SELECT b FROM t LIMIT 2 OFFSET 2147483647",
        ];
        foreach (var sql in queries)
        {
            _ = await SqlVectorizedFixture.AssertEquivalentAsync(db, sql, sql.Contains("WHERE", StringComparison.Ordinal) ? "scan, filter, projection" : "scan, projection");
        }
    }

    /// <summary>Completing a scan releases linked statement and consumer cancellation sources.</summary>
    /// <returns>Test completion.</returns>
    [Test]
    public async Task LinkedCompletion()
    {
        var layout = new SqlLayout(Schema);
        using var query = new CancellationTokenSource();
        using var enumeration = new CancellationTokenSource();
        var plan = new SqlVectorizedPlan(layout, VectorExecution.Vector);
        var projector = new SqlRowProjector<SqlRecord>(["a"], new(layout.Selectors, StringComparer.OrdinalIgnoreCase));
        var page = plan.ScanAsync(projector, null, Pull(layout, new int[1]), 1, 0, query.Token);
        await Assert.That((await page.ToArrayAsync(enumeration.Token)).Length).IsEqualTo(1);

        foreach (var sql in new[] { FirstQuery, "SELECT a FROM t ORDER BY a LIMIT 1" })
        {
            var result = SqlExtensions.Bind(Pull(layout, new int[1]), SqlGrammar.Parse(sql), layout.Selectors, query.Token, scan: (layout, false));
            await Assert.That((await result.Rows.ToArrayAsync(enumeration.Token)).Length).IsEqualTo(1);
        }
    }

    /// <summary>Releasing mixed numeric scan columns more than once cannot return the same arrays twice.</summary>
    /// <returns>Test completion.</returns>
    [Test]
    public async Task ColumnLifetime()
    {
        var scan = new SqlVectorizedScan([(0, SqlVectorizedKind.Int32), (1, SqlVectorizedKind.Double)]);
        Parallel.Invoke(scan.Dispose, scan.Dispose);
        await Assert.That(scan.Count).IsEqualTo(0);
    }

    /// <summary>Point lookups retain result types without allocating full scan buffers.</summary>
    /// <returns>Test completion.</returns>
    [Test]
    public async Task IndexedPoint()
    {
        var database = new Database();
        _ = await database.ExecuteSqlAsync("CREATE TABLE points (id INTEGER PRIMARY KEY, v DOUBLE)", CancellationToken.None);
        _ = await database.ExecuteSqlAsync("INSERT INTO points VALUES (1, 1.0)", CancellationToken.None);
        const string query = "SELECT v FROM points WHERE id = 1";
        _ = await SqlVectorizedFixture.AssertEquivalentAsync(database, query, SqlVectorizedFixture.None);
        var row = await database.Current.QuerySql(query, CancellationToken.None).SingleAsync();
        await Assert.That(row["v"]).IsEqualTo(1D);
    }

    /// <summary>Consumers may stop after one row with open batches or scalar cursors.</summary>
    /// <returns>Test completion.</returns>
    [Test]
    public async Task EarlyDisposal()
    {
        var db = await SqlVectorizedFixture.CreateAsync(RecordCount);
        var direct = await db.Current.QuerySql("SELECT a FROM t", CancellationToken.None).FirstAsync();
        var ordered = await db.Current.QuerySql("SELECT a FROM t WHERE a > 0 OR a IS NULL ORDER BY a LIMIT 10", CancellationToken.None).FirstAsync();
        await Assert.That(ordered.ContainsKey("a")).IsTrue();
        var computed = await db.Current.QuerySql("SELECT a + 1 AS n FROM t", CancellationToken.None).FirstAsync();
        await Assert.That(direct.ContainsKey("a")).IsTrue();
        await Assert.That(computed.ContainsKey("n")).IsTrue();
    }

    /// <summary>Bounded scans must await the source's asynchronous cleanup before completing.</summary>
    /// <param name="direct">Supply the layout for a vectorized scan.</param>
    /// <param name="ordered">Request an ordered page.</param>
    /// <returns>Test completion.</returns>
    [Test]
    [Arguments(true, false)]
    [Arguments(false, false)]
    [Arguments(true, true)]
    public async Task WaitsForSourceDisposal(bool direct, bool ordered)
    {
        var layout = new SqlLayout(Schema);
        var gate = new TaskCompletionSource(TaskCreationOptions.RunContinuationsAsynchronously);
        var query = SqlGrammar.Parse(ordered ? "SELECT a FROM t ORDER BY a LIMIT 1" : FirstQuery);
        var result = SqlExtensions.Bind(GatedSource(), query, layout.Selectors, CancellationToken.None, scan: (direct ? layout : null, false));
        var completion = result.Rows.ToArrayAsync().AsTask();
        await Assert.That(completion.IsCompleted).IsFalse();
        gate.SetResult();
        await Assert.That((await completion).Length).IsEqualTo(1);

        async IAsyncEnumerable<SqlRecord> GatedSource()
        {
            try
            {
                yield return layout.Build([1], 0);
            }
            finally
            {
                await gate.Task;
            }
        }
    }

    /// <summary>Unsupported DISTINCT keys and ordering keep scalar semantics while supported operations lower.</summary>
    /// <returns>Test completion.</returns>
    [Test]
    public async Task Fallbacks()
    {
        const int sampleRows = 25;
        var db = await SqlVectorizedFixture.CreateAsync(sampleRows);
        string[] queries =
        [
            "SELECT DISTINCT a FROM t ORDER BY a",
            "SELECT DISTINCT a FROM t ORDER BY a LIMIT 20%",
        ];
        foreach (var sql in queries)
        {
            _ = await SqlVectorizedFixture.AssertEquivalentAsync(db, sql, "scan, distinct, sort, projection");
        }

        _ = await SqlVectorizedFixture.AssertEquivalentAsync(db, "SELECT DISTINCT a FROM t ORDER BY s COLLATE NOCASE", SqlVectorizedFixture.None);
        _ = await SqlVectorizedFixture.AssertEquivalentAsync(db, "SELECT DISTINCT a + 1 AS n FROM t", "scan, distinct, computed projection");
        _ = await SqlVectorizedFixture.AssertEquivalentAsync(db, "SELECT DISTINCT d FROM t", DistinctProjection);
        _ = await SqlVectorizedFixture.AssertEquivalentAsync(db, "SELECT DISTINCT s FROM t", DistinctProjection);
        _ = await SqlVectorizedFixture.AssertEquivalentAsync(db, "SELECT DISTINCT a FROM t", DistinctProjection);
        _ = await SqlVectorizedFixture.AssertEquivalentAsync(db, "SELECT a % 2 AS n FROM t", "scan, computed projection");
        _ = await SqlVectorizedFixture.AssertEquivalentAsync(db, "SELECT a + 1 AS n FROM t", "scan, computed projection");
        _ = await SqlVectorizedFixture.AssertEquivalentAsync(db, "SELECT a FROM t ORDER BY a", "scan, sort, projection");
        _ = await SqlVectorizedFixture.AssertEquivalentAsync(db, "SELECT a FROM t UNION ALL SELECT b FROM t", "scan, projection");
    }

    /// <summary>Pagination stops before touching records beyond the requested page.</summary>
    /// <param name="filtered">Whether a predicate removes initial records.</param>
    /// <returns>Test completion.</returns>
    [Test]
    [Arguments(false)]
    [Arguments(true)]
    public async Task PageDoesNotReadAhead(bool filtered)
    {
        var layout = new SqlLayout(Schema);
        var pulled = new int[1];
        var filter = filtered ? "WHERE a >= 3" : string.Empty;
        var result = SqlExtensions.Bind(Pull(layout, pulled), SqlGrammar.Parse($"SELECT a FROM t {filter} LIMIT 2 OFFSET 1"), layout.Selectors, CancellationToken.None, scan: (layout, false));
        var rows = await result.Rows.ToArrayAsync();
        const int pageSize = 2;
        const int filteredFirst = 4;
        const int filteredReads = 6;
        const int unfilteredReads = 3;
        await Assert.That(rows.Length).IsEqualTo(pageSize);
        await Assert.That(rows[0]["a"]).IsEqualTo(filtered ? filteredFirst : 1);
        await Assert.That(pulled[0]).IsEqualTo(filtered ? filteredReads : unfilteredReads);
    }

    /// <summary>Cancellation is checked before reading and before returning buffered output.</summary>
    /// <param name="prefix">Whether to first consume a buffered result.</param>
    /// <param name="producer">Whether the query token is canceled.</param>
    /// <returns>Test completion.</returns>
    [Test]
    [Arguments(false, false)]
    [Arguments(false, true)]
    [Arguments(true, false)]
    [Arguments(true, true)]
    public async Task Cancellation(bool prefix, bool producer)
    {
        var layout = new SqlLayout(Schema);
        var pulled = new int[1];
        using var query = new CancellationTokenSource();
        using var enumeration = new CancellationTokenSource();
        var result = SqlExtensions.Bind(Pull(layout, pulled), SqlGrammar.Parse("SELECT a FROM t WHERE a >= 0"), layout.Selectors, query.Token, scan: (layout, false));
        await using var cursor = result.Rows.GetAsyncEnumerator(enumeration.Token);
        if (prefix)
        {
            await Assert.That(await cursor.MoveNextAsync()).IsTrue();
        }

        var before = pulled[0];
        await (producer ? query : enumeration).CancelAsync();
        await Assert.That(async () => await cursor.MoveNextAsync()).Throws<OperationCanceledException>();
        await Assert.That(pulled[0]).IsEqualTo(before);
    }

    /// <summary>Execution instrumentation counts only nonempty batches.</summary>
    /// <returns>Test completion.</returns>
    [Test]
    public async Task ExplainCountsBatches()
    {
        var db = await SqlVectorizedFixture.CreateAsync(RecordCount);
        await Assert.That(await SqlVectorizedFixture.PlanAsync(db, "EXPLAIN ANALYZE SELECT a FROM t", "vectorized_batches")).IsEqualTo("3");
        await Assert.That(await SqlVectorizedFixture.PlanAsync(db, "EXPLAIN ANALYZE SELECT a FROM t LIMIT 2", "vectorized_batches")).IsEqualTo("1");
    }

    /// <summary>Input cancellation interrupts a fill before its first result can be published.</summary>
    /// <param name="sql">Direct scan or bounded ordered page.</param>
    /// <returns>Test completion.</returns>
    [Test]
    [Arguments("SELECT a FROM t")]
    [Arguments("SELECT a FROM t ORDER BY a DESC LIMIT 10")]
    public async Task CancellationDuringFill(string sql)
    {
        var layout = new SqlLayout(Schema);
        var pulled = new int[1];
        using var cancellation = new CancellationTokenSource();
        var result = SqlExtensions.Bind(Pull(layout, pulled, cancellation), SqlGrammar.Parse(sql), layout.Selectors, cancellation.Token, scan: (layout, false));
        await Assert.That(async () => await result.Rows.ToArrayAsync()).Throws<OperationCanceledException>();
        await Assert.That(pulled[0]).IsEqualTo(CancelAt);
    }

    /// <summary>Mapped streams have no direct table layout and keep their scalar accessors.</summary>
    /// <returns>Test completion.</returns>
    [Test]
    public async Task MappedStreamFallback()
    {
        var layout = new SqlLayout(Schema);
        var pulled = new int[1];
        var result = SqlExtensions.Bind(Pull(layout, pulled), SqlGrammar.Parse(FirstQuery), layout.Selectors, CancellationToken.None);
        var rows = await result.Rows.ToArrayAsync();
        await Assert.That(rows[0]["a"]).IsEqualTo(0);
        await Assert.That(pulled[0]).IsEqualTo(1);
    }

    /// <summary>A predicate name outside the supplied bindings cannot be lowered.</summary>
    /// <returns>Test completion.</returns>
    [Test]
    public async Task UnresolvedPredicateFallsBack()
    {
        var layout = new SqlLayout(Schema);
        var columns = new Dictionary<string, Func<SqlRecord, object?>>(layout.Selectors, StringComparer.OrdinalIgnoreCase);
        await Assert.That(SqlVectorizedPlan.Select(layout, ["a"], columns, "missing > 0")).IsNull();
    }

    /// <summary>Offers records without observing cancellation so the scan must enforce it.</summary>
    /// <param name="layout">Input layout.</param>
    /// <param name="pulled">Record count.</param>
    /// <param name="cancel">Optional token source canceled during the first batch.</param>
    /// <returns>Source records.</returns>
    private static async IAsyncEnumerable<SqlRecord> Pull(SqlLayout layout, int[] pulled, CancellationTokenSource? cancel = null)
    {
        await Task.CompletedTask;
        for (var index = 0; index < RecordCount; index++)
        {
            pulled[0]++;
            if (pulled[0] == CancelAt && cancel is not null)
            {
                await cancel.CancelAsync();
            }

            yield return layout.Build([index], index);
        }
    }
}
