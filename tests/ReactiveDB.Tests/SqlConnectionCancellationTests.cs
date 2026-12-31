// Copyright (c) 2019-2026 Chris Pulman and contributors. All rights reserved.
// Chris Pulman and contributors licenses this file to you under the MIT license.
// See the LICENSE file in the project root for full license information.

namespace ReactiveDB.Tests;

/// <summary>Execution cancellation and exclusive operation boundaries.</summary>
public sealed class SqlConnectionCancellationTests
{
    /// <summary>Version of the test extensions.</summary>
    private const string ExtensionVersion = "1.0.0";

    /// <summary>Cancellation after binding invalidates the frame but keeps a savepoint usable.</summary>
    /// <returns>The test task.</returns>
    [Test]
    public async Task CancelDeferredRead()
    {
        var token = CancellationToken.None;
        await using var connection = new DatabaseConnection(new Database());
        _ = await connection.ExecuteScriptAsync("BEGIN; SAVEPOINT before_read", token);
        using var stop = new CancellationTokenSource();
        var rows = connection.QuerySql("SELECT * FROM range(10)", stop.Token);
        await stop.CancelAsync();
        await Assert.That(async () => await rows.ToArrayAsync()).Throws<OperationCanceledException>();
        await Assert.That(async () => await connection.ExecuteSqlAsync("COMMIT", token)).Throws<InvalidOperationException>();
        var results = await connection.ExecuteScriptAsync("ROLLBACK TO before_read; SELECT 1 AS x; COMMIT", token);
        await Assert.That(results.Count).IsEqualTo(1);
    }

    /// <summary>Reentrant commands cannot acquire the running script's gate.</summary>
    /// <returns>The test task.</returns>
    [Test]
    public async Task RejectOverlap()
    {
        var token = CancellationToken.None;
        DatabaseConnection? owner = null;
        var probe = ApplicationScalarFunction.Create<long, long>(
            "app_overlap",
            value =>
            {
                _ = owner!.QuerySql("SELECT 1", token);
                return value;
            },
            ScalarVolatility.Immutable);
        var db = new Database([new ApplicationScalarExtension(nameof(probe), ExtensionVersion, [probe])]);
        _ = await db.ExecuteSqlAsync("LOAD probe", token);
        await using var connection = new DatabaseConnection(db);
        owner = connection;
        _ = await connection.ExecuteSqlAsync("BEGIN", token);
        await Assert.That(async () => await connection.ExecuteScriptAsync("SELECT app_overlap(i) FROM range(2) r(i)", token)).Throws<InvalidOperationException>();
        _ = await connection.ExecuteSqlAsync("ROLLBACK", token);
        await Assert.That(connection.InTransaction).IsFalse();
    }

    /// <summary>Writes outside a transaction wait for the running write, and a waiting write can be canceled.</summary>
    /// <returns>The test task.</returns>
    [Test]
    public async Task QueueAutocommitWrites()
    {
        var token = CancellationToken.None;
        using var entered = new SemaphoreSlim(0);
        using var release = new ManualResetEventSlim();
        var probe = ApplicationScalarFunction.Create<long, long>(
            "app_wait",
            value =>
            {
                _ = entered.Release();
                release.Wait(token);
                return value;
            },
            ScalarVolatility.Volatile);
        var db = new Database([new ApplicationScalarExtension("waiter", ExtensionVersion, [probe])]);
        _ = await db.ExecuteSqlAsync("LOAD waiter", token);
        await using var connection = new DatabaseConnection(db);
        _ = await connection.ExecuteSqlAsync("CREATE TABLE t (id BIGINT)", token);
        var first = Task.Run(async () => await connection.ExecuteSqlAsync("INSERT INTO t SELECT app_wait(i) FROM range(1) r(i)", token), token);
        await entered.WaitAsync(token);
        var second = connection.ExecuteSqlAsync("INSERT INTO t VALUES (1)", token).AsTask();
        using var stop = new CancellationTokenSource();
        var third = connection.ExecuteSqlAsync("INSERT INTO t VALUES (2)", stop.Token).AsTask();
        await stop.CancelAsync();
        await Assert.That(async () => await third).Throws<OperationCanceledException>();
        await Assert.That(second.IsCompleted).IsFalse();
        release.Set();
        await Assert.That(await first).IsEqualTo(1L);
        await Assert.That(await second).IsEqualTo(1L);
        await Assert.That(await SqlCriterionRows.ReadAsync(db.Current, "SELECT id FROM t ORDER BY id")).IsEqualTo("0;1");
    }

    /// <summary>Cancellation while staging discards the command and requires rollback.</summary>
    /// <returns>The test task.</returns>
    [Test]
    public async Task CancelStagedMutation()
    {
        using var stop = new CancellationTokenSource();
        var probe = ApplicationScalarFunction.Create<long, long>(
            "app_cancel",
            value =>
            {
                stop.Cancel();
                return value;
            },
            ScalarVolatility.Immutable);
        var db = new Database([new ApplicationScalarExtension("stopper", ExtensionVersion, [probe])]);
        var token = CancellationToken.None;
        _ = await db.ExecuteSqlAsync("LOAD stopper", token);
        await using var connection = new DatabaseConnection(db);
        _ = await connection.ExecuteScriptAsync("BEGIN; CREATE TABLE t (id BIGINT); SAVEPOINT s", token);
        await Assert.That(async () => await connection.ExecuteSqlAsync("INSERT INTO t SELECT app_cancel(i) FROM range(10) r(i)", stop.Token)).Throws<OperationCanceledException>();
        await Assert.That(async () => await connection.ExecuteSqlAsync("COMMIT", token)).Throws<InvalidOperationException>();
        _ = await connection.ExecuteScriptAsync("ROLLBACK TO s; COMMIT", token);
        await Assert.That(await SqlCriterionRows.ReadAsync(db.Current, "SELECT count(*) FROM t")).IsEqualTo("0");
    }

    /// <summary>Cancellation reaches the running scalar before control returns to the mutation loop.</summary>
    /// <param name="statement">Mutation that reads the test column inside a built-in scalar.</param>
    /// <param name="evaluator">Evaluator expected to observe cancellation.</param>
    /// <returns>The test task.</returns>
    [Test]
    [Arguments("UPDATE t SET id = id WHERE ST_Contains(p, p)", nameof(GeometryPredicates))]
    [Arguments("DELETE FROM t WHERE ST_Intersects(p, p)", nameof(GeometryPredicates))]
    [Arguments("MERGE INTO t USING (VALUES (1)) s(id) ON t.id = s.id WHEN MATCHED AND ST_Within(t.p, t.p) THEN DELETE", nameof(GeometryPredicates))]
    [Arguments("UPDATE t SET id = id WHERE regexp_matches(p, 'a+')", nameof(SqlNamePattern))]
    [Arguments("DELETE FROM t WHERE p SIMILAR TO 'a+'", nameof(SqlNamePattern))]
    [Arguments("MERGE INTO t USING (VALUES (1)) s(id) ON t.id = s.id WHEN MATCHED AND format('{}', t.p) = 'a' THEN DELETE", nameof(SqlTextPadding))]
    public async Task MutationCancelsRunningScalar(string statement, string evaluator)
    {
        const string id = "id";
        const int patternWorkLength = 1_024;
        using var stop = new CancellationTokenSource();
        var value = evaluator switch
        {
            nameof(GeometryPredicates) => (object)WktGeometry.Parse("POLYGON ((0 0,1 0,1 1,0 1,0 0))", CancellationToken.None),
            nameof(SqlNamePattern) => new string('a', patternWorkLength),
            _ => "a",
        };
        var table = new TableDefinition<long, long>("t", static row => row)
            .WithKeyColumn(id, static row => row)
            .WithRowFactory(static fields => (long)fields[id]!)
            .WithColumn("p", _ =>
            {
                stop.Cancel();
                return value;
            });
        var db = new Database();
        _ = await db.ExecuteSqlAsync("LOAD spatial", CancellationToken.None);
        _ = await db.WriteAsync(async (transaction, token) => await transaction.Create(table).InsertAsync([1L], token), CancellationToken.None);

        var error = await Assert.That(async () => await db.ExecuteSqlAsync(statement, stop.Token)).Throws<OperationCanceledException>();
        await Assert.That(error!.StackTrace!).Contains(evaluator);
        await Assert.That(stop.IsCancellationRequested).IsTrue();
        await Assert.That(db.Current.Open(table).Current.Rows[1]).IsEqualTo(1L);
    }

    /// <summary>Cancels inside an insert input expression after the source scan has delivered a row.</summary>
    /// <param name="statement">Insert with a direct or CTE source.</param>
    /// <param name="spatial">Whether to exercise the spatial predicate or sleep evaluator.</param>
    /// <returns>The test task.</returns>
    [Test]
    [Arguments("INSERT INTO t SELECT i FROM range(1) r(i) WHERE app_probe(i)", true)]
    [Arguments("WITH input AS (SELECT i FROM range(1) r(i) WHERE app_probe(i)) INSERT INTO t SELECT i FROM input", false)]
    public async Task InsertSourceCancelsRunningScalar(string statement, bool spatial)
    {
        using var stop = new CancellationTokenSource();
        var shape = WktGeometry.Parse("POLYGON ((0 0,1 0,1 1,0 1,0 0))", CancellationToken.None);
        var evaluate = spatial
            ? SqlSpatialPredicates.Bind<long>("ST_Contains", [_ => shape, _ => shape])!
            : SqlUtilityFunctions.Bind<long>("SLEEP_MS", [static _ => 0L])!;
        var entered = false;
        var finished = false;
        var probe = ApplicationScalarFunction.Create<long, bool>(
            "app_probe",
            id =>
            {
                entered = true;
                stop.Cancel();
                _ = evaluate(id);
                finished = true;
                return true;
            },
            ScalarVolatility.Volatile);
        var db = new Database([new ApplicationScalarExtension(nameof(probe), ExtensionVersion, [probe])]);
        _ = await db.ExecuteSqlAsync("LOAD probe", CancellationToken.None);
        _ = await db.ExecuteSqlAsync("CREATE TABLE t (id BIGINT)", CancellationToken.None);

        await Assert.That(async () => await db.ExecuteSqlAsync(statement, stop.Token)).Throws<OperationCanceledException>();
        await Assert.That(entered).IsTrue();
        await Assert.That(finished).IsFalse();
        await Assert.That(await SqlCriterionRows.ReadAsync(db.Current, "SELECT count(*) FROM t")).IsEqualTo("0");
    }

    /// <summary>Disposal cancels the owned script and waits for transaction cleanup.</summary>
    /// <returns>The test task.</returns>
    [Test]
    public async Task DisposeRunningScript()
    {
        var token = CancellationToken.None;
        var entered = new TaskCompletionSource(TaskCreationOptions.RunContinuationsAsynchronously);
        var signal = ApplicationScalarFunction.Create<long, long>(
            "app_signal",
            value =>
            {
                _ = entered.TrySetResult();
                return value;
            },
            ScalarVolatility.Immutable);
        var db = new Database([new ApplicationScalarExtension("signals", ExtensionVersion, [signal])]);
        _ = await db.ExecuteSqlAsync("LOAD signals", token);
        await using var connection = new DatabaseConnection(db);
        var running = Task.Run(async () => await connection.ExecuteScriptAsync("BEGIN; CREATE TABLE pending (id INT); SELECT app_signal(i), sleep_ms(60000) FROM range(1) r(i)", token));
        await entered.Task.WaitAsync(TestHangGuard.Duration);
        await connection.DisposeAsync();
        await Assert.That(async () => await running).Throws<OperationCanceledException>();
        await Assert.That(connection.InTransaction).IsFalse();
        await Assert.That(db.Current.Version).IsEqualTo(0L);
    }

    /// <summary>Enumeration can supply its own cancellation token.</summary>
    /// <returns>The test task.</returns>
    [Test]
    public async Task LinkedReadCancellation()
    {
        using var query = new CancellationTokenSource();
        using var reader = new CancellationTokenSource();
        await using var connection = new DatabaseConnection(new Database());
        _ = await connection.ExecuteSqlAsync("BEGIN", query.Token);
        await using var rows = connection.QuerySql("SELECT * FROM range(100)", query.Token).GetAsyncEnumerator(reader.Token);
        await Assert.That(await rows.MoveNextAsync()).IsTrue();
        await reader.CancelAsync();
        await Assert.That(async () => await rows.MoveNextAsync()).Throws<OperationCanceledException>();
        _ = await connection.ExecuteSqlAsync("ROLLBACK", query.Token);
    }
}
