// Copyright (c) 2019-2026 Chris Pulman and contributors. All rights reserved.
// Chris Pulman and contributors licenses this file to you under the MIT license.
// See the LICENSE file in the project root for full license information.

using System.Globalization;
using System.Text;
using System.Threading.Channels;
using Row = System.Collections.Generic.IReadOnlyDictionary<string, object?>;

namespace ReactiveDB.Tests;

/// <summary>Checks the memory budget that statements and subscriptions share.</summary>
public sealed class MemoryBudgetTests
{
    /// <summary>Lease of one statement, small enough to make the test queries spill.</summary>
    private const long Statement = 262_144;

    /// <summary>Rows of the test table.</summary>
    private const int Rows = 600;

    /// <summary>Number of statements that wait together.</summary>
    private const int Three = 3;

    /// <summary>Query with one row for each input row and no retained memory.</summary>
    private const string Scan = "SELECT id FROM t";

    /// <summary>Query that sorts the complete table.</summary>
    private const string Sort = "SELECT id, v, s FROM t ORDER BY v DESC, id";

    /// <summary>Query without a table.</summary>
    private const string One = "SELECT 1 AS one";

    /// <summary>Statements with different operators.</summary>
    private static readonly string[] Queries =
    [
        Sort,
        "SELECT v, COUNT(*) AS n, SUM(id) AS total FROM t GROUP BY v ORDER BY v",
        "SELECT a.id, b.s FROM t a JOIN t b ON a.id = b.id WHERE b.v > 40 ORDER BY a.id",
        "SELECT DISTINCT s FROM t",
        "SELECT v FROM t INTERSECT SELECT id FROM t",
        "SELECT id, ROW_NUMBER() OVER (PARTITION BY id % 375 ORDER BY id) AS n FROM t",
    ];

    /// <summary>A budget needs a positive total that holds one statement.</summary>
    /// <returns>Test completion.</returns>
    [Test]
    public async Task ValidatesSizes()
    {
        await Assert.That(static () => new MemoryBudget(0, 1)).Throws<ArgumentOutOfRangeException>();
        await Assert.That(static () => new MemoryBudget(1, 0)).Throws<ArgumentOutOfRangeException>();
        await Assert.That(static () => new MemoryBudget(Statement, Statement + 1)).Throws<ArgumentOutOfRangeException>();
        var budget = new MemoryBudget(Statement, 1);
        await Assert.That((budget.TotalBytes, budget.StatementBytes)).IsEqualTo((Statement, 1L));
        await Assert.That((budget.UsedBytes, budget.PeakBytes, budget.WaitingStatements)).IsEqualTo((0L, 0L, 0));
    }

    /// <summary>A small request does not overtake a large one, and cancellation of the large one serves the next.</summary>
    /// <returns>Test completion.</returns>
    [Test]
    public async Task ServesRequestsInOrder()
    {
        const long total = 100;
        const long held = 60;
        const long large = 50;
        const long small = 10;
        var budget = new MemoryBudget(total, total);
        using var canceled = new CancellationTokenSource();
        var first = await budget.LeaseAsync(held, CancellationToken.None);
        var second = budget.LeaseAsync(large, canceled.Token).AsTask();
        var third = budget.LeaseAsync(small, CancellationToken.None).AsTask();
        var fourth = budget.LeaseAsync(large, CancellationToken.None).AsTask();
        await Assert.That((budget.WaitingStatements, third.IsCompleted)).IsEqualTo((Three, false));
        await canceled.CancelAsync();
        await Assert.That(async () => await second).Throws<OperationCanceledException>();
        var next = await third;
        await Assert.That((budget.UsedBytes, budget.WaitingStatements, fourth.IsCompleted)).IsEqualTo((held + small, 1, false));
        first.Leave(0);
        var last = await fourth;
        await Assert.That(budget.UsedBytes).IsEqualTo(large + small);
        next.Leave(0);
        last.Leave(0);
        await Assert.That((budget.UsedBytes, budget.PeakBytes, budget.WaitingStatements)).IsEqualTo((0L, held + small, 0));
        await Assert.That(async () => await budget.LeaseAsync(small, canceled.Token)).Throws<OperationCanceledException>();
        await Assert.That(budget.UsedBytes).IsEqualTo(0L);
    }

    /// <summary>A cancellation that comes after the grant changes nothing. The statement still owns its lease.</summary>
    /// <returns>Test completion.</returns>
    [Test]
    public async Task LateCancellationKeepsGrant()
    {
        var budget = new MemoryBudget(1, 1);
        await Assert.That(budget.Enqueue(1)).IsNull();
        var request = budget.Enqueue(1)!;
        budget.Release(1);
        budget.Cancel(request, new(true));
        await request.Value.Granted.Task;
        await Assert.That((budget.UsedBytes, budget.WaitingStatements)).IsEqualTo((1L, 0));
        budget.Release(1);
        await Assert.That(budget.UsedBytes).IsEqualTo(0L);
    }

    /// <summary>Two statements with one lease cannot reserve more than the lease, and the last one returns it.</summary>
    /// <returns>Test completion.</returns>
    [Test]
    public async Task SharedLeaseBoundsAllItsStatements()
    {
        const long part = 60;
        const long size = 100;
        var budget = new MemoryBudget(size, size);
        var lease = await budget.LeaseAsync(size, CancellationToken.None);
        var first = new SqlQueryResources(size, 0, lease: lease);
        await Assert.That(lease.TryJoin()).IsTrue();
        var second = new SqlQueryResources(size, 0, lease: lease);
        await Assert.That(first.TryReserve(part)).IsTrue();
        await Assert.That(second.TryReserve(part)).IsFalse();
        await Assert.That((second.MemoryReservedBytes, second.AvailableMemoryBytes)).IsEqualTo((0L, size - part));
        await Assert.That(second.TryReserve(size - part)).IsTrue();
        first.Release(part);
        await Assert.That(second.AvailableMemoryBytes).IsEqualTo(part);
        first.Dispose();
        first.Dispose();
        await Assert.That((budget.UsedBytes, lease.AvailableBytes)).IsEqualTo((size, part));
        second.Dispose();
        await Assert.That((budget.UsedBytes, lease.AvailableBytes, lease.TryJoin())).IsEqualTo((0L, size, false));
    }

    /// <summary>Many statements that start together stay inside the budget and return the results of unlimited statements.</summary>
    /// <param name="token">Test deadline.</param>
    /// <returns>Test completion.</returns>
    [Test]
    [Timeout(TestHangGuard.Milliseconds)]
    public async Task ParallelStatementsKeepBudgetAndResults(CancellationToken token)
    {
        const int copies = 4;
        const int parallel = 3;
        var database = await CreateAsync();
        var expected = new List<string>();
        foreach (var sql in Queries)
        {
            expected.Add(await ReadAsync(database, sql, token));
        }

        var budget = new MemoryBudget(parallel * Statement, Statement);
        database.MemoryBudget = budget;
        await Assert.That(database.MemoryBudget).IsSameReferenceAs(budget);
        var gate = await budget.LeaseAsync(budget.TotalBytes, token);
        var work = new List<Task<string>>();
        for (var copy = 0; copy < copies; copy++)
        {
            foreach (var sql in Queries)
            {
                work.Add(ReadAsync(database, sql, token));
            }
        }

        // Every statement asked for memory before the first one received it.
        await Assert.That(budget.WaitingStatements).IsEqualTo(work.Count);
        gate.Leave(0);
        var actual = await Task.WhenAll(work);
        for (var index = 0; index < actual.Length; index++)
        {
            await Assert.That(actual[index]).IsEqualTo(expected[index % expected.Count]);
        }

        await Assert.That((budget.UsedBytes, budget.PeakBytes, budget.WaitingStatements)).IsEqualTo((0L, budget.TotalBytes, 0));
    }

    /// <summary>Subscriptions, commits and statements share a budget that holds one of them at a time.</summary>
    /// <param name="token">Test deadline.</param>
    /// <returns>Test completion.</returns>
    [Test]
    [Timeout(TestHangGuard.Milliseconds)]
    public async Task SubscriptionsAndCommitsShareBudget(CancellationToken token)
    {
        const int commits = 2;
        var database = await CreateAsync();
        var plain = await CreateAsync();
        var budget = new MemoryBudget(Statement, Statement);
        database.MemoryBudget = budget;
        var sinks = new List<Sink>();
        var subscriptions = new List<IDisposable>();
        foreach (var sql in Queries)
        {
            var sink = new Sink();
            sinks.Add(sink);
            subscriptions.Add(database.ObserveQuery(sql, token).Subscribe(sink));
        }

        for (var commit = 0; commit < commits; commit++)
        {
            var insert = $"INSERT INTO t SELECT id + {(commit + 1) * Rows}, v + 1, s FROM t WHERE id < 100 ORDER BY v";
            var others = Task.WhenAll(ReadAsync(database, Sort, token), ReadAsync(database, Scan, token));
            await Assert.That(await database.ExecuteSqlAsync(insert, token)).IsEqualTo(await plain.ExecuteSqlAsync(insert, token));
            _ = await others;
            for (var index = 0; index < sinks.Count; index++)
            {
                QueryObservation observation;
                do
                {
                    observation = await sinks[index].Values.Reader.ReadAsync(token);
                }
                while (observation.Version != database.Current.Version);

                await Assert.That(Render(observation.Rows)).IsEqualTo(await ReadAsync(plain, Queries[index], token));
            }
        }

        foreach (var subscription in subscriptions)
        {
            subscription.Dispose();
        }

        var idle = await budget.LeaseAsync(Statement, token);
        idle.Leave(0);
        await Assert.That((budget.UsedBytes, budget.PeakBytes)).IsEqualTo((0L, Statement));
    }

    /// <summary>A caller that reads an open result shares its lease with further statements. Another caller waits until all of them end.</summary>
    /// <param name="token">Test deadline.</param>
    /// <returns>Test completion.</returns>
    [Test]
    [Timeout(TestHangGuard.Milliseconds)]
    public async Task CallerDoesNotWaitForItsOwnMemory(CancellationToken token)
    {
        const long changed = 10;
        var database = await CreateAsync();
        var expected = await ReadAsync(database, Sort, token);
        var budget = new MemoryBudget(Statement, Statement);
        database.MemoryBudget = budget;
        var outer = database.Current.QuerySql(Scan, token).GetAsyncEnumerator(token);
        await Assert.That(await outer.MoveNextAsync()).IsTrue();
        await Assert.That(await ReadAsync(database, Sort, token)).IsEqualTo(expected);
        await Assert.That(await database.ExecuteSqlAsync($"UPDATE t SET v = v WHERE id < {changed}", token)).IsEqualTo(changed);
        var inner = database.Current.QuerySql(Scan, token).GetAsyncEnumerator(token);
        await Assert.That(await inner.MoveNextAsync()).IsTrue();
        Task<string> other;
        using (ExecutionContext.SuppressFlow())
        {
            other = Task.Run(() => ReadAsync(database, Sort, token), token);
        }

        await outer.DisposeAsync();
        await Assert.That((budget.UsedBytes, other.IsCompleted)).IsEqualTo((Statement, false));
        await inner.DisposeAsync();
        await Assert.That(await other).IsEqualTo(expected);
        await Assert.That(await database.ExecuteSqlAsync($"DELETE FROM t WHERE id < {changed}", token)).IsEqualTo(changed);
        await Assert.That((budget.UsedBytes, budget.PeakBytes)).IsEqualTo((0L, Statement));
    }

    /// <summary>The lease is also found when the result comes through a session, a pooled connection or a transaction.</summary>
    /// <param name="token">Test deadline.</param>
    /// <returns>Test completion.</returns>
    [Test]
    [Timeout(TestHangGuard.Milliseconds)]
    public async Task LayeredReadersShareTheirLease(CancellationToken token)
    {
        var database = await CreateAsync();
        var expected = await ReadAsync(database, Sort, token);
        var budget = new MemoryBudget(Statement, Statement);
        database.MemoryBudget = budget;
        await AssertNestedAsync(database.OpenSqlSession(DatabaseSqlSession.LocalOwner).QuerySql, database, expected, token);
        await using (var pool = new DatabaseConnectionPool(database, 1))
        {
            await using var pooled = await pool.RentAsync(token);
            await AssertNestedAsync(pooled.QuerySql, database, expected, token);
        }

        await using var connection = new DatabaseConnection(database);
        _ = await connection.ExecuteSqlAsync("BEGIN", token);
        await AssertNestedAsync(connection.QuerySql, database, expected, token);
        _ = await connection.ExecuteSqlAsync("ROLLBACK", token);
        await Assert.That((budget.UsedBytes, budget.PeakBytes)).IsEqualTo((0L, Statement));
    }

    /// <summary>A connection shows the lease of a selected borrowed database, although its primary database has no budget.</summary>
    /// <param name="pooling">Whether a pool owns the connection.</param>
    /// <param name="token">Test deadline.</param>
    /// <returns>Test completion.</returns>
    [Test]
    [Arguments(false)]
    [Arguments(true)]
    [Timeout(TestHangGuard.Milliseconds)]
    public async Task SelectedDatabaseSharesItsLease(bool pooling, CancellationToken token)
    {
        var primary = new Database();
        var borrowed = await CreateAsync();
        var budget = new MemoryBudget(Statement, Statement);
        borrowed.MemoryBudget = budget;
        await using var pool = new DatabaseConnectionPool(primary, 1);
        await using var pooled = await pool.RentAsync(token);
        await using var single = new DatabaseConnection(primary);
        var connection = pooling ? (DatabaseConnection)pooled.Physical.Executor : single;
        await connection.AttachAsync("other", borrowed, false, token);
        _ = await connection.ExecuteSqlAsync("USE other", token);
        await AssertSharedAsync(pooling ? pooled.QuerySql(Scan, token) : single.QuerySql(Scan, token), borrowed, budget, token);

        // The primary database is selected again, so that its statements need no lease.
        _ = await connection.ExecuteSqlAsync("USE reactivedb", token);
        await Assert.That(await (pooling ? pooled.QuerySql(One, token) : single.QuerySql(One, token)).CountAsync(token)).IsEqualTo(1);
        await Assert.That((primary.MemoryBudget, budget.UsedBytes, budget.PeakBytes)).IsEqualTo(((MemoryBudget?)null, 0L, Statement));
    }

    /// <summary>A pooled query binds at its first step. It then also shows the lease of a budget that was assigned after the query was created.</summary>
    /// <param name="token">Test deadline.</param>
    /// <returns>Test completion.</returns>
    [Test]
    [Timeout(TestHangGuard.Milliseconds)]
    public async Task PooledReaderSharesLeaseOfLaterBudget(CancellationToken token)
    {
        var database = await CreateAsync();
        await using var pool = new DatabaseConnectionPool(database, 1);
        await using var pooled = await pool.RentAsync(token);
        var rows = pooled.QuerySql(Scan, token);
        var budget = new MemoryBudget(Statement, Statement);
        database.MemoryBudget = budget;
        await AssertSharedAsync(rows, database, budget, token);
        await Assert.That((budget.UsedBytes, budget.PeakBytes)).IsEqualTo((0L, Statement));
    }

    /// <summary>Prepared queries and file queries show their lease to the caller, although the engine reads them through its own iterators.</summary>
    /// <param name="token">Test deadline.</param>
    /// <returns>Test completion.</returns>
    [Test]
    [Timeout(TestHangGuard.Milliseconds)]
    public async Task PreparedAndFileReadersShareTheirLease(CancellationToken token)
    {
        var database = await CreateAsync();
        var expected = await ReadAsync(database, Sort, token);
        var budget = new MemoryBudget(Statement, Statement);
        database.MemoryBudget = budget;
        var bound = SqlParameters.Prepare("SELECT id FROM t WHERE id >= ?").Bind(0L);
        await AssertNestedAsync((_, stop) => bound.Query(database.Current, stop), database, expected, token);
        _ = await database.WriteAsync(
            async (transaction, stop) => await AssertNestedAsync((_, inner) => bound.Query(transaction, inner), database, expected, stop),
            token);
        var directory = Directory.CreateTempSubdirectory("reactivedb-budget-");
        try
        {
            await File.WriteAllTextAsync(Path.Combine(directory.FullName, "rows.csv"), "id\n1\n2\n3\n", token);
            await AssertNestedAsync(
                (_, stop) => database.Current.QueryFilesSqlAsync("SELECT id FROM read_csv('rows.csv')", directory.FullName, stop),
                database,
                expected,
                token);
        }
        finally
        {
            directory.Delete(true);
        }

        await Assert.That((budget.UsedBytes, budget.PeakBytes)).IsEqualTo((0L, Statement));
    }

    /// <summary>A statement that starts while a pooled result is still opening does not replace the lease of that result.</summary>
    /// <param name="token">Test deadline.</param>
    /// <returns>Test completion.</returns>
    [Test]
    [Timeout(TestHangGuard.Milliseconds)]
    public async Task OverlappingReadersKeepTheirOwnLeases(CancellationToken token)
    {
        var database = await CreateAsync();
        var expected = await ReadAsync(database, Sort, token);
        var budget = new MemoryBudget(Statement + Statement, Statement);
        database.MemoryBudget = budget;
        await using var pool = new DatabaseConnectionPool(database, 1);
        await using var pooled = await pool.RentAsync(token);
        var turn = pooled.Physical.Gate;
        var signal = await turn.Reader.ReadAsync(token);
        await using var slow = pooled.QuerySql(Scan, token).GetAsyncEnumerator(token);
        var opening = slow.MoveNextAsync().AsTask();
        var fast = database.Current.QuerySql(Scan, token).GetAsyncEnumerator(token);
        await Assert.That(await fast.MoveNextAsync()).IsTrue();
        await Assert.That(turn.Writer.TryWrite(signal)).IsTrue();
        await Assert.That(await opening).IsTrue();
        await Assert.That(budget.UsedBytes).IsEqualTo(budget.TotalBytes);
        await fast.DisposeAsync();
        var stranger = await budget.LeaseAsync(Statement, token);
        await Assert.That(budget.UsedBytes).IsEqualTo(budget.TotalBytes);
        await Assert.That(await ReadAsync(database, Sort, token)).IsEqualTo(expected);
        stranger.Leave(0);
    }

    /// <summary>Results that overlap without nesting do not keep the earlier ones alive.</summary>
    /// <returns>Test completion.</returns>
    [Test]
    public async Task ClosedResultsAreForgotten()
    {
        var first = MemoryFlow.Enter();
        var second = MemoryFlow.Enter();
        await Assert.That(second.Depth).IsEqualTo(1 + first.Depth);
        first.Close();
        var third = MemoryFlow.Enter();
        await Assert.That((second.Depth, third.Depth)).IsEqualTo((1, 1 + 1));
        second.Close();
        third.Close();
        await Assert.That(MemoryFlow.Enter().Depth).IsEqualTo(1);
    }

    /// <summary>Writes also lease memory when a statement may use all of it.</summary>
    /// <returns>Test completion.</returns>
    [Test]
    public async Task UnlimitedWritesLeaseMemory()
    {
        var budget = new MemoryBudget(long.MaxValue, long.MaxValue);
        var database = new Database { MemoryBudget = budget };
        _ = await database.ExecuteSqlAsync("CREATE TABLE t (id BIGINT PRIMARY KEY)", CancellationToken.None);
        await Assert.That((budget.UsedBytes, budget.PeakBytes)).IsEqualTo((0L, long.MaxValue));
    }

    /// <summary>Requests that are cancelled while others are granted return every byte.</summary>
    /// <param name="token">Test deadline.</param>
    /// <returns>Test completion.</returns>
    [Test]
    [Timeout(TestHangGuard.Milliseconds)]
    public async Task ParallelCancellationReturnsMemory(CancellationToken token)
    {
        const int workers = 8;
        const int steps = 500;
        const long total = 5;
        var budget = new MemoryBudget(total, total);
        var work = new Task[workers];
        for (var worker = 0; worker < workers; worker++)
        {
            var offset = worker;
            work[worker] = Task.Run(
                async () =>
                {
                    for (var step = 0; step < steps; step++)
                    {
                        using var canceled = CancellationTokenSource.CreateLinkedTokenSource(token);
                        var request = budget.LeaseAsync(((offset + step) % total) + 1, canceled.Token).AsTask();
                        await Task.Yield();
                        await canceled.CancelAsync();
                        try
                        {
                            (await request).Leave(0);
                        }
                        catch (OperationCanceledException) when (canceled.IsCancellationRequested)
                        {
                            await Task.Yield();
                        }
                    }
                },
                token);
        }

        await Task.WhenAll(work);
        await Assert.That((budget.UsedBytes, budget.WaitingStatements)).IsEqualTo((0L, 0));
        await Assert.That(budget.PeakBytes).IsLessThanOrEqualTo(total);
    }

    /// <summary>Attachments that a connection opens itself use the budget of its primary database. Borrowed databases keep their own.</summary>
    /// <param name="token">Test deadline.</param>
    /// <returns>Test completion.</returns>
    [Test]
    [Timeout(TestHangGuard.Milliseconds)]
    public async Task OwnedAttachmentsUsePrimaryBudget(CancellationToken token)
    {
        var budget = new MemoryBudget(Statement, Statement);
        var primary = new Database { MemoryBudget = budget };
        var borrowed = new Database();
        await using var connection = new DatabaseConnection(primary);
        await connection.AttachAsync("own", ":memory:", false, token);
        await connection.AttachAsync("other", borrowed, false, token);
        await Assert.That(borrowed.MemoryBudget).IsNull();
        _ = await connection.ExecuteSqlAsync("CREATE TABLE own.t (id BIGINT PRIMARY KEY)", token);
        await Assert.That((budget.UsedBytes, budget.PeakBytes)).IsEqualTo((0L, Statement));

        // A later change of the primary database also applies to the attachment.
        var later = new MemoryBudget(Statement, 1);
        primary.MemoryBudget = later;
        _ = await connection.ExecuteSqlAsync("DROP TABLE own.t", token);
        await Assert.That((later.UsedBytes, later.PeakBytes, budget.PeakBytes)).IsEqualTo((0L, 1L, Statement));
    }

    /// <summary>A lower session limit makes the lease smaller. A file database has the same property.</summary>
    /// <param name="token">Test deadline.</param>
    /// <returns>Test completion.</returns>
    [Test]
    [Timeout(TestHangGuard.Milliseconds)]
    public async Task SessionLimitReducesLease(CancellationToken token)
    {
        const long limit = 100_000;
        var directory = Directory.CreateTempSubdirectory("reactivedb-budget-");
        try
        {
            await using var database = await DatabaseFile.OpenAsync(Path.Combine(directory.FullName, "budget.dbrx"), new(), token);
            var budget = new MemoryBudget(Statement, Statement);
            database.MemoryBudget = budget;
            await Assert.That(database.MemoryBudget).IsSameReferenceAs(budget);
            _ = await database.ExecuteSqlAsync($"SET query_memory_bytes = {limit}", token);
            await using var cursor = database.Current.QuerySql(One, token).GetAsyncEnumerator(token);
            await Assert.That(await cursor.MoveNextAsync()).IsTrue();
            await Assert.That(budget.UsedBytes).IsEqualTo(limit);
            _ = await database.ExecuteSqlAsync("RESET query_memory_bytes", token);
            await cursor.DisposeAsync();
            await Assert.That(budget.UsedBytes).IsEqualTo(0L);
            await Assert.That(await database.Current.QuerySql(One, token).CountAsync(token)).IsEqualTo(1);
            await Assert.That(budget.PeakBytes).IsEqualTo(Statement);
        }
        finally
        {
            directory.Delete(true);
        }
    }

    /// <summary>A failed, cancelled or unread statement leaves nothing in the budget.</summary>
    /// <param name="token">Test deadline.</param>
    /// <returns>Test completion.</returns>
    [Test]
    [Timeout(TestHangGuard.Milliseconds)]
    public async Task FailureAndCancellationReturnMemory(CancellationToken token)
    {
        var database = await CreateAsync();
        var budget = new MemoryBudget(Statement, Statement);
        database.MemoryBudget = budget;
        await using (database.Current.QuerySql(Scan, token).GetAsyncEnumerator(token))
        {
            await Assert.That(budget.PeakBytes).IsEqualTo(0L);
        }

        await using (database.OpenSqlSession(DatabaseSqlSession.LocalOwner).QuerySql(Scan, token).GetAsyncEnumerator(token))
        {
            await Assert.That(budget.PeakBytes).IsEqualTo(0L);
        }

        // The sort has to spill, but may not use the disk.
        _ = await database.ExecuteSqlAsync("SET query_spill_bytes = 1", token);
        await Assert.That(async () => await ReadAsync(database, Sort, token)).Throws<Exception>();
        await Assert.That(budget.UsedBytes).IsEqualTo(0L);
        _ = await database.ExecuteSqlAsync("RESET query_spill_bytes", token);

        var gate = await budget.LeaseAsync(Statement, token);
        using var canceled = new CancellationTokenSource();
        var query = ReadAsync(database, Sort, canceled.Token);
        var write = database.ExecuteSqlAsync("DELETE FROM t", canceled.Token).AsTask();
        var cursor = database.Current.QuerySql(Scan, CancellationToken.None).GetAsyncEnumerator(canceled.Token);
        var step = cursor.MoveNextAsync().AsTask();
        await Assert.That(budget.WaitingStatements).IsEqualTo(Three);
        await canceled.CancelAsync();
        await Assert.That(async () => await query).Throws<OperationCanceledException>();
        await Assert.That(async () => await write).Throws<OperationCanceledException>();
        await Assert.That(async () => await step).Throws<OperationCanceledException>();
        await cursor.DisposeAsync();
        await Assert.That((budget.UsedBytes, budget.WaitingStatements)).IsEqualTo((Statement, 0));
        gate.Leave(0);
        await Assert.That(await database.Current.QuerySql(Scan, token).CountAsync(token)).IsEqualTo(Rows);
        await Assert.That((budget.UsedBytes, budget.PeakBytes)).IsEqualTo((0L, Statement));
    }

    /// <summary>A source that cannot be opened returns the lease when its cursor is closed.</summary>
    /// <returns>Test completion.</returns>
    [Test]
    public async Task UnopenedSourceReturnsLease()
    {
        var budget = new MemoryBudget(Statement, Statement);
        var limits = new SqlStatementLimits { SharedBudget = budget, QueryMemoryBytes = Statement };
        var cursor = new SqlLeasedCursor(new BrokenRows(), limits, CancellationToken.None, CancellationToken.None);
        await Assert.That(async () => await cursor.MoveNextAsync()).Throws<InvalidDataException>();
        await Assert.That(budget.UsedBytes).IsEqualTo(Statement);
        await cursor.DisposeAsync();
        await Assert.That(budget.UsedBytes).IsEqualTo(0L);
    }

    /// <summary>Statements inside an execution use the account of that execution.</summary>
    /// <param name="token">Test deadline.</param>
    /// <returns>Test completion.</returns>
    [Test]
    [Timeout(TestHangGuard.Milliseconds)]
    public async Task InnerStatementsUseOuterAccount(CancellationToken token)
    {
        var database = await CreateAsync();
        var expected = await ReadAsync(database, Sort, token);
        var budget = new MemoryBudget(Statement, Statement);
        database.MemoryBudget = budget;
        using var account = new SqlQueryResources(Statement, long.MaxValue);
        using (new SqlStatementLimits.AccountScope(account))
        {
            await Assert.That(await ReadAsync(database, Sort, token)).IsEqualTo(expected);
            await Assert.That(await database.ExecuteSqlAsync("DELETE FROM t WHERE id = 1", token)).IsEqualTo(1L);
        }

        await Assert.That(account.SpillBytesWritten).IsGreaterThan(0L);
        await Assert.That((account.MemoryReservedBytes, budget.PeakBytes)).IsEqualTo((0L, 0L));
    }

    /// <summary>The test table is large enough that every test query needs more than one lease and spills.</summary>
    /// <param name="token">Test deadline.</param>
    /// <returns>Test completion.</returns>
    [Test]
    [Timeout(TestHangGuard.Milliseconds)]
    public async Task EveryTestQuerySpills(CancellationToken token)
    {
        var database = await CreateAsync();
        database.MemoryBudget = new(Statement, Statement);
        foreach (var sql in Queries)
        {
            using var account = new SqlQueryResources(Statement, long.MaxValue);
            using var scope = new SqlStatementLimits.AccountScope(account);
            _ = await ReadAsync(database, sql, token);
            await Assert.That(account.SpillBytesWritten).IsGreaterThan(0L).Because(sql);
        }
    }

    /// <summary>Reads one row through a layer, then runs a statement that would wait forever for a lease of its own.</summary>
    /// <param name="query">Reads through the tested layer.</param>
    /// <param name="database">Shared database.</param>
    /// <param name="expected">Expected result of the inner statement.</param>
    /// <param name="token">Test deadline.</param>
    /// <returns>Assertion completion.</returns>
    private static async Task AssertNestedAsync(
        Func<string, CancellationToken, IAsyncEnumerable<Row>> query,
        Database database,
        string expected,
        CancellationToken token)
    {
        await using var cursor = query(Scan, token).GetAsyncEnumerator(token);
        await Assert.That(await cursor.MoveNextAsync()).IsTrue();
        await Assert.That(cursor.Current.Count).IsEqualTo(1);
        await Assert.That(database.MemoryBudget!.UsedBytes).IsEqualTo(Statement);
        await Assert.That(await ReadAsync(database, Sort, token)).IsEqualTo(expected);
        await Assert.That(await cursor.MoveNextAsync()).IsTrue();
    }

    /// <summary>Reads one row, then checks that a statement of the same caller does not queue for memory.</summary>
    /// <param name="rows">Rows of the tested layer.</param>
    /// <param name="database">Database of the second statement.</param>
    /// <param name="budget">Budget that holds one statement.</param>
    /// <param name="token">Test deadline.</param>
    /// <returns>Assertion completion.</returns>
    private static async Task AssertSharedAsync(IAsyncEnumerable<Row> rows, Database database, MemoryBudget budget, CancellationToken token)
    {
        await using var cursor = rows.GetAsyncEnumerator(token);
        await Assert.That(await cursor.MoveNextAsync()).IsTrue();
        await Assert.That(budget.UsedBytes).IsEqualTo(Statement);

        // A statement queues in its first call, so a missing lease shows here instead of in a blocked test.
        using var canceled = CancellationTokenSource.CreateLinkedTokenSource(token);
        var inner = ReadAsync(database, Scan, canceled.Token);
        var waiting = budget.WaitingStatements;
        if (waiting != 0)
        {
            await canceled.CancelAsync();
        }

        await Assert.That(waiting).IsEqualTo(0);
        _ = await inner;
        await Assert.That(await cursor.MoveNextAsync()).IsTrue();
    }

    /// <summary>Creates the test table without a budget.</summary>
    /// <returns>Database with rows in a mixed order.</returns>
    private static async Task<Database> CreateAsync()
    {
        var database = new Database();
        _ = await database.ExecuteSqlAsync("CREATE TABLE t (id BIGINT PRIMARY KEY, v BIGINT, s VARCHAR)", CancellationToken.None);
        _ = await database.ExecuteSqlAsync($"INSERT INTO t SELECT i, (i * 37) % 101, 'text ' || (i * 7919) % {Rows} FROM range({Rows}) r(i)", CancellationToken.None);
        return database;
    }

    /// <summary>Runs a query to its end.</summary>
    /// <param name="database">Database.</param>
    /// <param name="sql">Query.</param>
    /// <param name="token">Test deadline.</param>
    /// <returns>Comparable text.</returns>
    private static async Task<string> ReadAsync(Database database, string sql, CancellationToken token) =>
        Render(await database.Current.QuerySql(sql, token).ToArrayAsync(token));

    /// <summary>Renders rows independent of the column order in their maps.</summary>
    /// <param name="rows">Result rows.</param>
    /// <returns>One line for each row.</returns>
    private static string Render(IEnumerable<Row> rows)
    {
        var text = new StringBuilder();
        foreach (var row in rows)
        {
            foreach (var name in row.Keys.Order(StringComparer.Ordinal))
            {
                _ = text.Append(CultureInfo.InvariantCulture, $"{name}={row[name]};");
            }

            _ = text.Append('\n');
        }

        return text.ToString();
    }

    /// <summary>A source that fails when it is opened.</summary>
    private sealed class BrokenRows : IAsyncEnumerable<Row>
    {
        /// <inheritdoc/>
        public IAsyncEnumerator<Row> GetAsyncEnumerator(CancellationToken cancellationToken = default) => throw new InvalidDataException("Injected failure.");
    }

    /// <summary>Collects the results of one subscription.</summary>
    private sealed class Sink : IObserver<QueryObservation>
    {
        /// <summary>Gets the results in order.</summary>
        internal Channel<QueryObservation> Values { get; } = Channel.CreateUnbounded<QueryObservation>();

        /// <inheritdoc/>
        public void OnCompleted() => _ = Values.Writer.TryComplete();

        /// <inheritdoc/>
        public void OnError(Exception error) => _ = Values.Writer.TryComplete(error);

        /// <inheritdoc/>
        public void OnNext(QueryObservation value) => _ = Values.Writer.TryWrite(value);
    }
}
