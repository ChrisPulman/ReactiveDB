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
        await entered.Task.WaitAsync(TimeSpan.FromMinutes(1));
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
