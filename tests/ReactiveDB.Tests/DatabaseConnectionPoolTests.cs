// Copyright (c) 2019-2026 Chris Pulman and contributors. All rights reserved.
// Chris Pulman and contributors licenses this file to you under the MIT license.
// See the LICENSE file in the project root for full license information.

namespace ReactiveDB.Tests;

/// <summary>Exercises bounded pool admission, FIFO handoff and shutdown.</summary>
public sealed class DatabaseConnectionPoolTests
{
    /// <summary>Number of cancellation races attempted.</summary>
    private const int RaceCount = 64;

    /// <summary>Concurrent worker count.</summary>
    private const int WorkerCount = 16;

    /// <summary>Rentals performed by each worker.</summary>
    private const int IterationCount = 16;

    /// <summary>Clearly unsupported wait duration.</summary>
    private const int ExcessiveWaitDays = 60;

    /// <summary>Bounds every individual admission during concurrency tests.</summary>
    private static readonly TimeSpan AdmissionTimeout = TimeSpan.FromSeconds(2);

    /// <summary>Bounds the complete concurrent worker run.</summary>
    private static readonly TimeSpan RunTimeout = TimeSpan.FromSeconds(5);

    /// <summary>Rejects invalid configuration before creating sessions.</summary>
    /// <returns>Assertion completion.</returns>
    [Test]
    public async Task ValidatesConfiguration()
    {
        await Assert.That(static () => new DatabaseConnectionPool((Database)null!, 1)).Throws<ArgumentNullException>();
        await Assert.That(static () => new DatabaseConnectionPool((DatabaseFile)null!, 1)).Throws<ArgumentNullException>();
        await Assert.That(static () => new DatabaseConnectionPool(new Database(), 0)).Throws<ArgumentOutOfRangeException>();
        await using var pool = new DatabaseConnectionPool(new Database(), 1);
        await Assert.That(async () => await pool.RentAsync(TimeSpan.FromTicks(-1))).Throws<ArgumentOutOfRangeException>();
        await Assert.That(async () => await pool.RentAsync(TimeSpan.FromDays(ExcessiveWaitDays))).Throws<ArgumentOutOfRangeException>();
        using var canceled = new CancellationTokenSource();
        await canceled.CancelAsync();
        await Assert.That(async () => await pool.RentAsync(canceled.Token)).Throws<OperationCanceledException>();
    }

    /// <summary>Exhaustion times out without consuming capacity.</summary>
    /// <returns>Assertion completion.</returns>
    [Test]
    public async Task ExhaustionTimesOutAndCapacityRecovers()
    {
        await using var pool = new DatabaseConnectionPool(new Database(), 1);
        var first = await pool.RentAsync();
        await Assert.That(async () => await pool.RentAsync(TimeSpan.Zero)).Throws<TimeoutException>();
        await Assert.That(async () => await pool.RentAsync(TimeSpan.FromMilliseconds(1))).Throws<TimeoutException>();
        await first.DisposeAsync();
        await using var second = await pool.RentAsync(TimeSpan.Zero);
        await Assert.That(second).IsNotNull();
    }

    /// <summary>Canceling an earlier waiter allows subsequent waiters to progress in order.</summary>
    /// <returns>Assertion completion.</returns>
    [Test]
    public async Task CancellationPreservesFifoOrder()
    {
        await using var pool = new DatabaseConnectionPool(new Database(), 1);
        var first = await pool.RentAsync();
        using var canceled = new CancellationTokenSource();
        var removed = pool.RentAsync(canceled.Token).AsTask();
        var next = pool.RentAsync(AdmissionTimeout).AsTask();
        var last = pool.RentAsync(AdmissionTimeout).AsTask();
        await canceled.CancelAsync();
        await Assert.That(async () => await removed).Throws<OperationCanceledException>();
        await Assert.That(next.IsCompleted).IsFalse();
        await first.DisposeAsync();
        var second = await next;
        await Assert.That(last.IsCompleted).IsFalse();
        await second.DisposeAsync();
        await using var third = await last;
        await Assert.That(third).IsNotNull();
    }

    /// <summary>Returning a lease twice cannot grant the same session to two borrowers.</summary>
    /// <returns>Assertion completion.</returns>
    [Test]
    public async Task DoubleReturnDoesNotIncreaseCapacity()
    {
        await using var pool = new DatabaseConnectionPool(new Database(), 1);
        var first = await pool.RentAsync();
        var physical = first.Physical;
        await first.DisposeAsync();
        await first.DisposeAsync();
        await using var second = await pool.RentAsync();
        await Assert.That(ReferenceEquals(physical, second.Physical)).IsTrue();
        await Assert.That(async () => await pool.RentAsync(TimeSpan.Zero)).Throws<TimeoutException>();
    }

    /// <summary>Admission failures release the slot and fail every queued borrower.</summary>
    /// <returns>Assertion completion.</returns>
    [Test]
    public async Task RevokedPrincipalFailsQueuedAdmissionWithoutLeakingCapacity()
    {
        var database = new Database();
        _ = await database.ExecuteSqlAsync("CREATE ROLE reader", CancellationToken.None);
        _ = await database.ExecuteSqlAsync("GRANT CONNECT ON DATABASE reactivedb TO reader", CancellationToken.None);
        await using var pool = new DatabaseConnectionPool(database, 1, "reader");
        var lease = await pool.RentAsync();
        var first = pool.RentAsync().AsTask();
        var second = pool.RentAsync().AsTask();
        _ = await database.ExecuteSqlAsync("REVOKE CONNECT ON DATABASE reactivedb FROM reader", CancellationToken.None);
        await lease.DisposeAsync();
        await Assert.That(async () => await first).Throws<UnauthorizedAccessException>();
        await Assert.That(async () => await second).Throws<UnauthorizedAccessException>();
        await Assert.That(async () => await pool.RentAsync()).Throws<UnauthorizedAccessException>();
        _ = await database.ExecuteSqlAsync("GRANT CONNECT ON DATABASE reactivedb TO reader", CancellationToken.None);
        await using var recovered = await pool.RentAsync(TimeSpan.Zero);
        await Assert.That(recovered).IsNotNull();
    }

    /// <summary>Cancellation racing with handoff always releases the abandoned logical session.</summary>
    /// <returns>Assertion completion.</returns>
    [Test]
    public async Task CancellationHandoffRaceDoesNotLeakCapacity()
    {
        await using var pool = new DatabaseConnectionPool(new Database(), 1);
        for (var iteration = 0; iteration < RaceCount; iteration++)
        {
            var lease = await pool.RentAsync(AdmissionTimeout);
            using var cancellation = new CancellationTokenSource();
            var pending = pool.RentAsync(cancellation.Token).AsTask();
            var returning = Task.Run(async () => await lease.DisposeAsync());
            await cancellation.CancelAsync();
            try
            {
                await using var assigned = await pending;
            }
            catch (OperationCanceledException)
            {
                await Assert.That(cancellation.IsCancellationRequested).IsTrue();
            }

            await returning;
            await using var recovered = await pool.RentAsync(AdmissionTimeout);
            await Assert.That(recovered).IsNotNull();
        }
    }

    /// <summary>Shutdown fails all queued callers while allowing outstanding leases to return.</summary>
    /// <returns>Assertion completion.</returns>
    [Test]
    public async Task ShutdownFailsWaitersAndRejectsNewRentals()
    {
        var pool = new DatabaseConnectionPool(new Database(), 1);
        var first = await pool.RentAsync();
        var waiting = pool.RentAsync().AsTask();
        await pool.DisposeAsync();
        await pool.DisposeAsync();
        await Assert.That(async () => await waiting).Throws<ObjectDisposedException>();
        await Assert.That(async () => await pool.RentAsync()).Throws<ObjectDisposedException>();
        await first.DisposeAsync();
        await first.DisposeAsync();
        await using var idlePool = new DatabaseConnectionPool(new Database(), 1);
        var idle = await idlePool.RentAsync();
        await idle.DisposeAsync();
        await idlePool.DisposeAsync();
    }

    /// <summary>Concurrent yield-driven workers stay within capacity without rendezvous barriers.</summary>
    /// <returns>Assertion completion.</returns>
    [Test]
    public async Task ConcurrentRentalsStayBounded()
    {
        const int capacity = 3;
        await using var pool = new DatabaseConnectionPool(new Database(), capacity);
        var active = 0;
        var maximum = 0;
        var completions = 0;
        var workers = new Task[WorkerCount];
        for (var i = 0; i < workers.Length; i++)
        {
            workers[i] = WorkAsync();
        }

        await Task.WhenAll(workers).WaitAsync(RunTimeout);
        await Assert.That(maximum <= capacity).IsTrue();
        await Assert.That(active).IsEqualTo(0);
        await Assert.That(completions).IsEqualTo(WorkerCount * IterationCount);

        async Task WorkAsync()
        {
            for (var iteration = 0; iteration < IterationCount; iteration++)
            {
                await using var lease = await pool.RentAsync(AdmissionTimeout);
                var count = Interlocked.Increment(ref active);
                int observed;
                do
                {
                    observed = Volatile.Read(ref maximum);
                }
                while (count > observed && Interlocked.CompareExchange(ref maximum, count, observed) != observed);
                var clean = await lease.QuerySql("SELECT getvariable('pool_worker') AS value", CancellationToken.None).SingleAsync();
                await Assert.That(clean["value"]).IsNull();
                _ = await lease.ExecuteSqlAsync("SET VARIABLE pool_worker=1", CancellationToken.None);
                await Task.Yield();
                var owned = await lease.QuerySql("SELECT getvariable('pool_worker') AS value", CancellationToken.None).SingleAsync();
                await Assert.That(Convert.ToInt64(owned["value"], System.Globalization.CultureInfo.InvariantCulture)).IsEqualTo(1L);
                _ = Interlocked.Decrement(ref active);
                _ = Interlocked.Increment(ref completions);
            }
        }
    }
}
