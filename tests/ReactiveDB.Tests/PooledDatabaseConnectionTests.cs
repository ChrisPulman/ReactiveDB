// Copyright (c) 2019-2026 Chris Pulman and contributors. All rights reserved.
// Chris Pulman and contributors licenses this file to you under the MIT license.
// See the LICENSE file in the project root for full license information.

using System.Runtime.CompilerServices;

namespace ReactiveDB.Tests;

/// <summary>Exercises lease boundaries across failures, deferred reads and grants.</summary>
public sealed class PooledDatabaseConnectionTests
{
    /// <summary>Fixture profile.</summary>
    private const string Profile = "private";

    /// <summary>Fixture items.</summary>
    private const string Items = "SELECT * FROM items";

    /// <summary>Fixture begin.</summary>
    private const string Begin = "BEGIN";

    /// <summary>Read-only stream capability.</summary>
    private const string Attach = "ATTACH 'live:source' AS remote (READ_ONLY)";

    /// <summary>Timeout for a pending watch to observe shutdown.</summary>
    private static readonly TimeSpan Deadline = TimeSpan.FromSeconds(5);

    /// <summary>HOST-03 returns a failed transaction with a watch, credentials and a session variable.</summary>
    /// <returns>Assertion completion.</returns>
    [Test]
    public async Task Host03ReturnAfterException()
    {
        var database = new Database();
        var token = CancellationToken.None;
        _ = await database.ExecuteSqlAsync("CREATE TABLE items (id INTEGER PRIMARY KEY)", token);
        await using var pool = new DatabaseConnectionPool(database, 1);
        var first = await pool.RentAsync();
        first.RegisterParquetEncryption(Profile, new() { KeyResolver = static _ => null }, null);
        await Assert.That(first.SessionState.Session.ParquetReadEncryption(Profile)).IsNotNull();
        await using var watch = first.WatchQueryAsync(Items, token).GetAsyncEnumerator();
        await Assert.That(await watch.MoveNextAsync()).IsTrue();
        var pending = watch.MoveNextAsync().AsTask();
        _ = await first.ExecuteSqlAsync(Begin, token);
        _ = await first.ExecuteSqlAsync("INSERT INTO items VALUES (1)", token);
        _ = await first.ExecuteSqlAsync("SET VARIABLE secret = 1", token);
        _ = await first.ExecuteSqlAsync("SET VARIABLE staged = (SELECT count(*) FROM items)", token);
        await Assert.That((await first.QuerySql("SELECT getvariable('staged') AS n", token).SingleAsync())["n"]).IsEqualTo(1L);
        _ = await first.ExecuteSqlAsync("SAVEPOINT started", token);
        await Assert.That(first.InTransaction).IsTrue();
        await Assert.That(await first.QuerySql(Items, token).CountAsync()).IsEqualTo(1);
        await Assert.That(async () => await first.ExecuteSqlAsync("INSERT INTO items VALUES (2), (1)", token)).Throws<InvalidOperationException>();
        await first.DisposeAsync();
        await Assert.That(async () => await pending.WaitAsync(Deadline)).Throws<OperationCanceledException>();
        await using var next = await pool.RentAsync(Deadline);
        await Assert.That(ReferenceEquals(first.Physical, next.Physical)).IsTrue();
        await Assert.That(next.InTransaction).IsFalse();
        await Assert.That(await next.QuerySql(Items, token).CountAsync()).IsEqualTo(0);
        var row = await next.QuerySql("SELECT getvariable('secret') AS value", token).SingleAsync();
        await Assert.That(row["value"]).IsNull();
        await Assert.That(() => next.SessionState.Session.ParquetReadEncryption(Profile)).Throws<UnauthorizedAccessException>();
    }

    /// <summary>Old handles and delayed enumeration cannot use a new generation.</summary>
    /// <returns>Assertion completion.</returns>
    [Test]
    public async Task ReturnInvalidatesOpenAndDeferredReaders()
    {
        const string query = "SELECT * FROM range(3)";
        await using var pool = new DatabaseConnectionPool(new Database(), 1);
        var first = await pool.RentAsync();
        var deferred = first.QuerySql(query, default);
        await using var cursor = deferred.GetAsyncEnumerator();
        await Assert.That(await cursor.MoveNextAsync()).IsTrue();
        await first.DisposeAsync();
        await using var next = await pool.RentAsync();
        await Assert.That(async () => await cursor.MoveNextAsync()).Throws<ObjectDisposedException>();
        await Assert.That(async () => await deferred.ToListAsync()).Throws<ObjectDisposedException>();
        await Assert.That(() => first.QuerySql(query, default)).Throws<ObjectDisposedException>();
        await Assert.That(async () => await first.ExecuteSqlAsync(Begin, default)).Throws<ObjectDisposedException>();
        await Assert.That(next.InTransaction).IsFalse();
    }

    /// <summary>Canceling a statement does not prevent rollback or leak earlier work.</summary>
    /// <returns>Assertion completion.</returns>
    [Test]
    public async Task CanceledStatementReturnsCleanSession()
    {
        await using var pool = new DatabaseConnectionPool(new Database(), 1);
        var lease = await pool.RentAsync();
        _ = await lease.ExecuteSqlAsync(Begin, default);
        _ = await lease.ExecuteSqlAsync("CREATE TABLE abandoned (id INTEGER)", default);
        using var canceled = new CancellationTokenSource();
        await canceled.CancelAsync();
        await Assert.That(async () => await lease.ExecuteSqlAsync("COMMIT", canceled.Token)).Throws<OperationCanceledException>();
        await lease.DisposeAsync();
        await using var next = await pool.RentAsync();
        _ = await next.ExecuteSqlAsync("CREATE TABLE abandoned (id INTEGER)", default);
    }

    /// <summary>Suspended live scans are disposed before handoff and grants are forgotten.</summary>
    /// <returns>Assertion completion.</returns>
    [Test]
    public async Task ReturnClosesLiveReaderAndRevokesStream()
    {
        await using var pool = new DatabaseConnectionPool(new Database(), 1);
        var lease = await pool.RentAsync();
        var closed = false;
        var function = new ApplicationTableFunction("app_rows", [], [new("id", typeof(int))], (_, token) => Rows(() => closed = true, token));
        await lease.RegisterLiveDatabaseAsync("source", new([new("items", function)]), default);
        _ = await lease.ExecuteSqlAsync(Attach, default);
        await using var reader = lease.QuerySql("SELECT * FROM remote.items", default).GetAsyncEnumerator();
        await Assert.That(await reader.MoveNextAsync()).IsTrue();
        await Assert.That(closed).IsFalse();
        await lease.DisposeAsync();
        await Assert.That(closed).IsTrue();
        await using var next = await pool.RentAsync();
        await Assert.That(async () => await next.ExecuteSqlAsync(Attach, default)).Throws<KeyNotFoundException>();
    }

    /// <summary>Even a failing cursor cannot leak a slot or prevent cleanup of its siblings.</summary>
    /// <returns>Assertion completion.</returns>
    [Test]
    public async Task FailedResetDiscardsPhysicalSession()
    {
        await using var pool = new DatabaseConnectionPool(new Database(), 1);
        var lease = await pool.RentAsync();
        var waiting = pool.RentAsync(Deadline).AsTask();
        var cursor = Rows(static () => throw new IOException(), default).GetAsyncEnumerator();
        _ = await cursor.MoveNextAsync();
        _ = lease.Physical.Readers.Add(cursor);
        _ = await lease.ExecuteSqlAsync(Begin, default);
        await Assert.That(async () => await lease.DisposeAsync()).Throws<AggregateException>();
        await using var next = await waiting;
        await Assert.That(ReferenceEquals(lease.Physical, next.Physical)).IsFalse();
        await Assert.That(next.InTransaction).IsFalse();
    }

    /// <summary>Revalidates role access and denies owner operations.</summary>
    /// <returns>Assertion completion.</returns>
    [Test]
    public async Task PrincipalAndPolicyBoundRents()
    {
        var database = new Database();
        _ = await database.ExecuteSqlAsync("CREATE TABLE items (id INTEGER)", default);
        _ = await database.ExecuteSqlAsync("CREATE ROLE reader", default);
        _ = await database.ExecuteSqlAsync("GRANT CONNECT ON DATABASE reactivedb TO reader", default);
        _ = await database.ExecuteSqlAsync("GRANT USAGE ON SCHEMA main TO reader", default);
        _ = await database.ExecuteSqlAsync("GRANT SELECT ON TABLE items TO reader", default);
        await using var pool = new DatabaseConnectionPool(database, 1, "reader");
        var lease = await pool.RentAsync();
        await Assert.That(lease.Principal).IsEqualTo("reader");
        await Assert.That(lease.InTransaction).IsFalse();
        await Assert.That(await lease.QuerySql(Items, default).CountAsync()).IsEqualTo(0);
        await Assert.That(() => lease.AttachedDatabases).Throws<UnauthorizedAccessException>();
        await lease.DisposeAsync();
        _ = await database.ExecuteSqlAsync("REVOKE SELECT ON TABLE items FROM reader", default);
        await using var next = await pool.RentAsync();
        await Assert.That(ReferenceEquals(lease.Physical, next.Physical)).IsFalse();
        await Assert.That(async () => await next.QuerySql(Items, default).ToListAsync()).Throws<UnauthorizedAccessException>();
    }

    /// <summary>Returning a watch after a refresh releases the subscription.</summary>
    /// <returns>Assertion completion.</returns>
    [Test]
    public async Task WatchRefreshAndEarlyDisposal()
    {
        var database = new Database();
        _ = await database.ExecuteSqlAsync("CREATE TABLE items (id INTEGER)", default);
        await using var pool = new DatabaseConnectionPool(database, 1);
        await using var lease = await pool.RentAsync();
        await using var watch = lease.WatchQueryAsync(Items, default).GetAsyncEnumerator();
        await Assert.That(await watch.MoveNextAsync()).IsTrue();
        _ = await database.ExecuteSqlAsync("INSERT INTO items VALUES (1)", default);
        await Assert.That(await watch.MoveNextAsync().AsTask().WaitAsync(Deadline)).IsTrue();
        await Assert.That(watch.Current.Count).IsEqualTo(1);
    }

    /// <summary>Distinct caller and consumer tokens cancel a pending watch and a partially read cursor.</summary>
    /// <returns>Assertion completion.</returns>
    [Test]
    public async Task EnumerationCancellationStopsDelivery()
    {
        await using var pool = new DatabaseConnectionPool(new Database(), 1);
        await using var lease = await pool.RentAsync();
        using var command = new CancellationTokenSource();
        using var consumer = new CancellationTokenSource();
        const string sql = "SELECT * FROM range(4)";
        await using var watch = lease.WatchQueryAsync(sql, command.Token).GetAsyncEnumerator(consumer.Token);
        await using var rows = lease.QuerySql(sql, command.Token).GetAsyncEnumerator(consumer.Token);
        await Assert.That(await watch.MoveNextAsync()).IsTrue();
        await Assert.That(await rows.MoveNextAsync()).IsTrue();
        var pending = watch.MoveNextAsync().AsTask();
        await consumer.CancelAsync();
        await Assert.That(async () => await pending.WaitAsync(Deadline)).Throws<OperationCanceledException>();
        await Assert.That(async () => await rows.MoveNextAsync()).Throws<OperationCanceledException>();
    }

    /// <summary>Early exit also releases linked consumer and command registrations without cancellation.</summary>
    /// <returns>Assertion completion.</returns>
    [Test]
    public async Task EarlyExitWithDistinctTokens()
    {
        await using var pool = new DatabaseConnectionPool(new Database(), 1);
        await using var lease = await pool.RentAsync();
        using var command = new CancellationTokenSource();
        using var consumer = new CancellationTokenSource();
        const string sql = "SELECT 1 AS id";
        await using var watch = lease.WatchQueryAsync(sql, command.Token).GetAsyncEnumerator(consumer.Token);
        await Assert.That(await watch.MoveNextAsync()).IsTrue();
        await Assert.That(await lease.QuerySql(sql, command.Token).CountAsync(consumer.Token)).IsEqualTo(1);
    }

    /// <summary>Cancellation callbacks can fail without skipping transaction cleanup or losing a slot.</summary>
    /// <returns>Assertion completion.</returns>
    [Test]
    public async Task CancellationFailureRetiresSlot()
    {
        await using var pool = new DatabaseConnectionPool(new Database(), 1);
        var lease = await pool.RentAsync();
        await using var registration = lease.Lifetime.Register(static () => throw new IOException());
        await Assert.That(async () => await lease.DisposeAsync()).Throws<AggregateException>();
        await using var next = await pool.RentAsync(TimeSpan.Zero);
        await Assert.That(ReferenceEquals(lease.Physical, next.Physical)).IsFalse();
    }

    /// <summary>Live scan with observable disposal.</summary>
    /// <param name="close">Provider cleanup.</param>
    /// <param name="token">Read cancellation.</param>
    /// <returns>One batch per advance.</returns>
    private static async IAsyncEnumerable<IReadOnlyList<object?[]>> Rows(Action close, [EnumeratorCancellation] CancellationToken token)
    {
        try
        {
            await Task.Yield();
            token.ThrowIfCancellationRequested();
            yield return [[1]];
            yield return [[1]];
        }
        finally
        {
            close();
        }
    }
}
