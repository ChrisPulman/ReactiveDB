// Copyright (c) 2019-2026 Chris Pulman and contributors. All rights reserved.
// Chris Pulman and contributors licenses this file to you under the MIT license.
// See the LICENSE file in the project root for full license information.

namespace ReactiveDB.Tests;

/// <summary>Checks that long in-memory statements release the caller, observe cancellation and stay atomic (R10).</summary>
public sealed class SqlMutationHandoffTests
{
    /// <summary>Rows of the large table.</summary>
    private const int Rows = 5_000;

    /// <summary>Rows of the small table.</summary>
    private const int Few = 40;

    /// <summary>Rows that may run on the caller.</summary>
    private const int Batch = 1_024;

    /// <summary>Evaluations for 32 rows, and for each further attempt, with a subquery that reads the small table for each row.</summary>
    private const int Nested = (32 + AsyncWork.Departure.Attempts) * (Few + 1);

    /// <summary>Whether the current thread is the dedicated caller.</summary>
    [ThreadStatic]
    private static bool _onCallerThread;

    /// <summary>A long statement evaluates at most one batch on the caller and all other rows on the thread pool.</summary>
    /// <param name="sql">Statement that reads the probe for each row or pair.</param>
    /// <param name="limit">Greatest number of evaluations on the caller.</param>
    /// <returns>Test completion.</returns>
    [Test]
    [Arguments("INSERT INTO target SELECT app_probe(i) AS id, i AS v FROM range(5000) t(i)", Batch)]
    [Arguments("INSERT INTO target SELECT app_probe(i) AS id, i AS v FROM range(5000) t(i) WHERE i BETWEEN 0 AND 4999", Batch)]
    [Arguments("INSERT INTO target SELECT p AS id, id AS v FROM big", Batch)]
    [Arguments("INSERT INTO target SELECT a.id * 100 + b.id AS id, 1 AS v FROM small a JOIN small b ON a.p + b.id > -1", Batch)]
    [Arguments("UPDATE big SET v = p", 0)]
    [Arguments("UPDATE big SET v = 1 WHERE p < 0", 0)]
    [Arguments("DELETE FROM big WHERE p >= 0", 0)]
    [Arguments("UPDATE small SET v = 1 FROM big b WHERE small.p + b.id < 0", Batch)]
    [Arguments("DELETE FROM small USING big b WHERE small.p + b.id < 0", Batch)]
    [Arguments("UPDATE big SET v = 1 WHERE p < (SELECT max(s.v) FROM small s WHERE s.id < big.id)", Nested)]
    [Arguments("DELETE FROM small USING small s WHERE small.id = s.id AND small.p < (SELECT max(x.v) FROM small x WHERE x.id < small.id)", Nested)]
    [Arguments("MERGE INTO big USING target ON big.id = target.id WHEN NOT MATCHED BY SOURCE THEN UPDATE SET v = p", 0)]
    [Arguments("MERGE INTO big USING small ON big.id + small.id = 7 AND big.p >= 0 WHEN MATCHED THEN DELETE", Batch)]
    public async Task LongStatementReleasesTheCaller(string sql, int limit)
    {
        var probe = new Probe();
        var database = await CreateAsync(probe);
        _ = await OnDedicatedThread(() => database.ExecuteSqlAsync(sql, CancellationToken.None).AsTask());
        await Assert.That(probe.OnCaller).IsLessThanOrEqualTo(limit + AsyncWork.Departure.Attempts);
        await Assert.That(probe.Elsewhere).IsGreaterThan(0);
    }

    /// <summary>A short statement completes on the caller without a thread switch.</summary>
    /// <param name="sql">Statement over few rows.</param>
    /// <returns>Test completion.</returns>
    [Test]
    [Arguments("INSERT INTO target SELECT p AS id, v FROM small")]
    [Arguments("UPDATE small SET v = p")]
    [Arguments("DELETE FROM small WHERE p >= 0")]
    [Arguments("MERGE INTO small USING target ON small.id + 90 = target.id AND small.p > 0 WHEN MATCHED THEN DELETE")]
    public async Task ShortStatementStaysOnTheCaller(string sql)
    {
        var probe = new Probe();
        var database = await CreateAsync(probe);
        _ = await database.ExecuteSqlAsync("INSERT INTO target VALUES (100, 1)", CancellationToken.None);
        _ = await OnDedicatedThread(() => database.ExecuteSqlAsync(sql, CancellationToken.None).AsTask());
        await Assert.That(probe.OnCaller).IsGreaterThan(0);
        await Assert.That(probe.Elsewhere).IsEqualTo(0);
    }

    /// <summary>Cancellation during a long statement stops it within one row and changes nothing.</summary>
    /// <param name="sql">Statement that reads the probe for each row.</param>
    /// <param name="calls">Reads before the request.</param>
    /// <returns>Test completion.</returns>
    [Test]
    [Arguments("INSERT INTO target SELECT app_probe(i) AS id, i AS v FROM range(5000) t(i)", 2_000)]
    [Arguments("INSERT INTO target SELECT app_probe(i) AS id, i AS v FROM range(5000) t(i)", 10)]
    [Arguments("UPDATE big SET v = 1 WHERE p < 0", 2_000)]
    [Arguments("DELETE FROM big WHERE p >= 0", 2_000)]
    [Arguments("UPDATE big SET v = 1 WHERE p < (SELECT max(s.v) FROM small s WHERE s.id < big.id)", 100)]
    public async Task CancellationLeavesTheTablesUnchanged(string sql, int calls)
    {
        using var cancellation = new CancellationTokenSource();
        var probe = new Probe();
        var database = await CreateAsync(probe);
        probe.CancelAt(calls, cancellation);
        var before = database.Current;
        await Assert.That(async () => await database.ExecuteSqlAsync(sql, cancellation.Token)).Throws<OperationCanceledException>();
        await Assert.That(probe.OnCaller + probe.Elsewhere).IsLessThanOrEqualTo(calls + 1);
        await Assert.That(ReferenceEquals(database.Current, before)).IsTrue();
    }

    /// <summary>A token that is cancelled while the statement waits for the thread pool stops it before the first row.</summary>
    /// <returns>Test completion.</returns>
    [Test]
    public async Task HandoffObservesCancellation()
    {
        using var cancellation = new CancellationTokenSource();
        var departure = AsyncWork.BeforeScan(AsyncWork.ScanBatch, cancellation.Token);
        await Assert.That(departure.IsCompleted).IsFalse();
        await cancellation.CancelAsync();
        await Assert.That(async () => await departure).Throws<OperationCanceledException>();
        await AsyncWork.BeforeScan(AsyncWork.ScanBatch - 1, cancellation.Token);
    }

    /// <summary>A handoff that follows failed ones gives the caller time to return before the work continues, and then leaves it.</summary>
    /// <returns>Test completion.</returns>
    [Test]
    public async Task RepeatedHandoffWaitsForTheCaller()
    {
        var started = System.Diagnostics.Stopwatch.GetTimestamp();
        var onCaller = await OnDedicatedThread(static async () =>
        {
            await new AsyncWork.PoolDeparture(false, CancellationToken.None, AsyncWork.Departure.Attempts);
            return _onCallerThread;
        });
        await Assert.That(onCaller).IsFalse();
        await Assert.That(System.Diagnostics.Stopwatch.GetElapsedTime(started)).IsGreaterThan(TimeSpan.FromMilliseconds(1));
    }

    /// <summary>Work that is still on the caller after the limit leaves it again, up to a bound. Work on another thread stays there.</summary>
    /// <returns>Test completion.</returns>
    [Test]
    public async Task DepartureRepeatsOnTheSameThread()
    {
        const int limit = 3;
        var caller = await OnDedicatedThread(static () => Task.FromResult(Count(new(limit))));
        await Assert.That(caller).IsEqualTo(AsyncWork.Departure.Attempts + 1);

        var departure = new AsyncWork.Departure(1);
        var first = departure.Visit(CancellationToken.None).IsCompleted;
        var moved = await OnDedicatedThread(() => Task.FromResult(departure.Visit(CancellationToken.None).IsCompleted));
        await Assert.That(first).IsFalse();
        await Assert.That(moved).IsTrue();

        static int Count(AsyncWork.Departure departure)
        {
            var left = 0;
            for (var index = 0; index < Few; index++)
            {
                left += departure.Visit(CancellationToken.None).IsCompleted ? 0 : 1;
            }

            return left;
        }
    }

    /// <summary>A failure after the handoff changes nothing.</summary>
    /// <returns>Test completion.</returns>
    [Test]
    public async Task FailureAfterHandoffLeavesTheTableUnchanged()
    {
        var database = await CreateAsync(new());
        await Assert.That(async () => await database.ExecuteSqlAsync("INSERT INTO target SELECT i % 4999 AS id, i AS v FROM range(5000) t(i)", CancellationToken.None))
            .Throws<InvalidOperationException>();
        var row = await database.Current.QuerySql("SELECT count(*) AS n FROM target", CancellationToken.None).SingleAsync();
        await Assert.That(row["n"]).IsEqualTo(0L);
    }

    /// <summary>A long statement that stops in a transaction keeps earlier work, savepoints, indexes and references.</summary>
    /// <param name="sql">Long statement.</param>
    /// <param name="calls">Probe calls before the request.</param>
    /// <returns>Test completion.</returns>
    [Test]
    [Arguments("INSERT INTO items SELECT app_probe(i) + 10000 AS id, i + 10000 AS v, 1 AS parent FROM range(5000) t(i)", 2_000)]
    [Arguments("UPDATE items SET v = v + 10000 WHERE (SELECT app_probe(items.id)) >= 0", 10)]
    [Arguments("UPDATE items SET v = v + 10000 WHERE (SELECT app_probe(items.id)) >= 0", 2_000)]
    [Arguments("UPDATE items SET v = v + 10000 FROM (SELECT app_probe(i) AS k FROM range(5000) t(i)) s WHERE items.id = s.k", 2_000)]
    [Arguments("DELETE FROM items WHERE (SELECT app_probe(items.id)) >= 0", 2_000)]
    [Arguments("MERGE INTO items USING (SELECT app_probe(i) AS k FROM range(5000) t(i)) s ON items.id = s.k WHEN MATCHED THEN DELETE", 2_000)]
    [Arguments("UPDATE big SET v = p + 10000", 4_999)]
    [Arguments("DELETE FROM big WHERE p >= 0", 4_999)]
    public async Task CancelledStatementKeepsTheTransaction(string sql, int calls)
    {
        const string state = "SELECT count(*) || ':' || sum(v) || ':' || min(v) || ':' || (SELECT count(*) || ':' || sum(v) FROM big) FROM items";
        const string probed = "SELECT id FROM items WHERE v = 4999";
        var token = CancellationToken.None;
        using var cancellation = new CancellationTokenSource();
        var probe = new Probe();
        var database = await CreateAsync(probe);
        await SqlCatalogTestHelpers.SetupAsync(
            database,
            "CREATE TABLE keys (id BIGINT PRIMARY KEY); INSERT INTO keys VALUES (1), (2); "
            + "CREATE TABLE items (id BIGINT PRIMARY KEY, v BIGINT UNIQUE, parent BIGINT REFERENCES keys (id)); CREATE INDEX by_parent ON items (parent)");
        await using var connection = new DatabaseConnection(database);
        _ = await connection.ExecuteScriptAsync(
            "BEGIN; INSERT INTO items SELECT i AS id, i AS v, 1 AS parent FROM range(5000) t(i); SAVEPOINT s; UPDATE items SET v = -1 WHERE id = 0; SAVEPOINT child",
            token);
        var before = await ReadAsync(state);
        probe.CancelAt(calls, cancellation);
        await Assert.That(async () => await OnDedicatedThread(() => connection.ExecuteSqlAsync(sql, cancellation.Token).AsTask())).Throws<OperationCanceledException>();
        _ = await connection.ExecuteSqlAsync("ROLLBACK TO child", token);
        await Assert.That(await ReadAsync(state)).IsEqualTo(before);
        await Assert.That(await ReadAsync(probed)).IsEqualTo("4999");
        await Assert.That(await ReadAsync("SELECT count(*) FROM items WHERE parent = 1")).IsEqualTo("5000");

        // The same statement succeeds now, and the savepoint before it still restores the first state.
        _ = await OnDedicatedThread(() => connection.ExecuteSqlAsync(sql, token).AsTask());
        await Assert.That(await ReadAsync(state)).IsNotEqualTo(before);
        _ = await connection.ExecuteScriptAsync("ROLLBACK TO s; COMMIT", token);
        await Assert.That(await SqlCatalogTestHelpers.ReadAsync(database.Current, state)).IsEqualTo("5000:12497500:0:5000:12497500");
        await Assert.That(await SqlCatalogTestHelpers.ReadAsync(database.Current, probed)).IsEqualTo("4999");
        await Assert.That(async () => await database.ExecuteSqlAsync("DELETE FROM keys WHERE id = 1", token)).Throws<InvalidOperationException>();

        async Task<string> ReadAsync(string query) => string.Join(',', (await connection.QuerySql(query, token).SingleAsync()).Values);
    }

    /// <summary>Every generated input releases the caller after one batch and keeps its values.</summary>
    /// <param name="source">Table function with one column and 5,000 rows.</param>
    /// <returns>Test completion.</returns>
    [Test]
    [Arguments("range(5000) t(i)")]
    [Arguments("generate_series(1, 5000) t(i)")]
    [Arguments("range(TIMESTAMP '2025-01-01 00:00:00', TIMESTAMP '2025-01-04 11:20:00', INTERVAL '1 minute') t(i)")]
    [Arguments("repeat(7, 5000) t(i)")]
    [Arguments("(SELECT 5000 AS n) s CROSS JOIN LATERAL range(0, s.n, 1) t(i)")]
    public async Task GeneratedInputReleasesTheCaller(string source)
    {
        var probe = new Probe();
        var database = await CreateAsync(probe);
        var counted = await OnDedicatedThread(() => database.Current
            .QuerySql($"SELECT count(*) AS n FROM {source} WHERE app_probe(CAST(i IS NULL AS BIGINT)) = 0", CancellationToken.None).ToArrayAsync().AsTask());
        await Assert.That(counted[0]["n"]).IsEqualTo((long)Rows);
        await Assert.That(probe.OnCaller).IsLessThanOrEqualTo(Batch + AsyncWork.Departure.Attempts);
        await Assert.That(probe.OnCaller + probe.Elsewhere).IsEqualTo(Rows);
    }

    /// <summary>Creates the tables and registers the probe.</summary>
    /// <param name="probe">Receives each evaluated row.</param>
    /// <returns>Database with a large, a small and an empty table.</returns>
    private static async Task<Database> CreateAsync(Probe probe)
    {
        var function = ApplicationScalarFunction.Create<long, long>("app_probe", probe.Visit);
        var database = new Database([new ApplicationScalarExtension(nameof(probe), "1.0.0", [function])]);
        string[] statements =
        [
            "LOAD probe",
            "CREATE TABLE target (id BIGINT PRIMARY KEY, v BIGINT)",
        ];
        foreach (var statement in statements)
        {
            _ = await database.ExecuteSqlAsync(statement, CancellationToken.None);
        }

        await database.WriteAsync(
            async (transaction, token) =>
            {
                _ = await transaction.Create(Define("big", probe)).InsertAsync(Items(Rows), token);
                _ = await transaction.Create(Define("small", probe)).InsertAsync(Items(Few), token);
            },
            CancellationToken.None);
        return database;
    }

    /// <summary>Declares a table whose column p records the reading thread.</summary>
    /// <param name="name">Table name.</param>
    /// <param name="probe">Receives each read.</param>
    /// <returns>Table definition.</returns>
    [System.Runtime.CompilerServices.MethodImpl(System.Runtime.CompilerServices.MethodImplOptions.AggressiveInlining)]
    private static TableDefinition<long, Item> Define(string name, Probe probe) =>
        new TableDefinition<long, Item>(name, static row => row.Id)
            .WithRowFactory(static row => new((long)row["id"]!, Convert.ToInt64(row["v"], System.Globalization.CultureInfo.InvariantCulture)))
            .WithKeyColumn("id", static row => row.Id)
            .WithColumn("v", static row => row.V)
            .WithColumn("p", row => probe.Visit(row.Id));

    /// <summary>Creates rows with ascending keys.</summary>
    /// <param name="count">Number of rows.</param>
    /// <returns>Rows.</returns>
    private static IEnumerable<Item> Items(int count)
    {
        for (var index = 0; index < count; index++)
        {
            yield return new(index, index);
        }
    }

    /// <summary>Runs the synchronous prefix of an operation on a dedicated thread.</summary>
    /// <typeparam name="T">Result type.</typeparam>
    /// <param name="start">Asynchronous operation.</param>
    /// <returns>Operation result.</returns>
    private static async Task<T> OnDedicatedThread<T>(Func<Task<T>> start)
    {
        var started = new TaskCompletionSource<Task<T>>(TaskCreationOptions.RunContinuationsAsynchronously);
        var thread = new Thread(() =>
        {
            _onCallerThread = true;
            try
            {
                started.SetResult(start());
            }
            catch (Exception error)
            {
                started.SetException(error);
            }
        }) { IsBackground = true };
        thread.Start();
        return await await started.Task;
    }

    /// <summary>Counts evaluated rows by thread.</summary>
    private sealed class Probe
    {
        /// <summary>Evaluations on the caller.</summary>
        private int _onCaller;

        /// <summary>Evaluations on other threads.</summary>
        private int _elsewhere;

        /// <summary>Evaluation that requests cancellation.</summary>
        private int _limit;

        /// <summary>Source to cancel.</summary>
        private CancellationTokenSource? _cancellation;

        /// <summary>Gets the evaluations on the caller.</summary>
        internal int OnCaller => Volatile.Read(ref _onCaller);

        /// <summary>Gets the evaluations on other threads.</summary>
        internal int Elsewhere => Volatile.Read(ref _elsewhere);

        /// <summary>Requests cancellation at a later evaluation.</summary>
        /// <param name="limit">Number of the evaluation, counted from now.</param>
        /// <param name="cancellation">Source to cancel.</param>
        internal void CancelAt(int limit, CancellationTokenSource cancellation) => (_limit, _cancellation) = (OnCaller + Elsewhere + limit, cancellation);

        /// <summary>Records one evaluation.</summary>
        /// <param name="value">SQL argument.</param>
        /// <returns>The same value.</returns>
        internal long Visit(long value)
        {
            _ = _onCallerThread ? Interlocked.Increment(ref _onCaller) : Interlocked.Increment(ref _elsewhere);
            if (OnCaller + Elsewhere == _limit)
            {
                _cancellation?.Cancel();
            }

            return value;
        }
    }

    /// <summary>Typed row.</summary>
    /// <param name="Id">Key.</param>
    /// <param name="V">Value.</param>
    private sealed record Item(long Id, long V);
}
