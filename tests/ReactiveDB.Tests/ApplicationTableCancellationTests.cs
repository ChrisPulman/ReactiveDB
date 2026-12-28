// Copyright (c) 2019-2026 Chris Pulman and contributors. All rights reserved.
// Chris Pulman and contributors licenses this file to you under the MIT license.
// See the LICENSE file in the project root for full license information.

using System.Runtime.CompilerServices;

namespace ReactiveDB.Tests;

/// <summary>Checks cancellation and disposal of application table SQL scans.</summary>
public sealed class ApplicationTableCancellationTests
{
    /// <summary>The public SQL scan.</summary>
    private const string Query = "SELECT id FROM app_waiting()";

    /// <summary>The bounded diagnostic timeout for deterministic gates.</summary>
    private static readonly TimeSpan GateTimeout = TestHangGuard.Duration;

    /// <summary>Column validation waits for dynamic category discovery before publishing a compatible edit.</summary>
    /// <returns>Test completion.</returns>
    [Test]
    public async Task DeferredColumnValidation()
    {
        var release = Task.CompletedTask;
        var function = new ApplicationTableFunction("app_keys", [], [new ApplicationTableColumn("id", typeof(int))], Read);
        var db = new Database([], [new ApplicationTableExtension("categories", "1.0.0", [function])]);
        _ = await db.ExecuteSqlAsync("LOAD categories", CancellationToken.None);
        await SqlCatalogTestHelpers.SetupAsync(db, "CREATE TABLE data (n INTEGER, unused INTEGER); INSERT INTO data VALUES (1, 2); "
            + "CREATE VIEW totals AS PIVOT (SELECT id, n FROM data CROSS JOIN app_keys()) d ON id USING SUM(n)");
        var gate = new TaskCompletionSource<bool>(TaskCreationOptions.RunContinuationsAsynchronously);
        release = gate.Task;
        var edit = db.ExecuteSqlAsync("ALTER TABLE data DROP COLUMN unused", CancellationToken.None);
        gate.SetResult(true);
        _ = await edit;
        await Assert.That(await SqlCatalogTestHelpers.ReadAsync(db.Current, "SELECT * FROM totals")).IsEqualTo("1");

        async IAsyncEnumerable<IReadOnlyList<object?[]>> Read(ApplicationTableScan scan, [EnumeratorCancellation] CancellationToken token)
        {
            _ = scan;
            await release.WaitAsync(GateTimeout, token);
            yield return [[1]];
        }
    }

    /// <summary>A budget failure also awaits the asynchronous cleanup of the first batch.</summary>
    /// <returns>Test completion.</returns>
    [Test]
    public async Task MembershipBudgetDisposesSource()
    {
        var source = new WaitingSource();
        var db = await CreateAsync(source);
        using var resources = new SqlQueryResources(1, 0);
        using var account = new SqlStatementLimits.AccountScope(resources);
        await Assert.That(async () => await db.Current.QuerySql($"SELECT 1 WHERE 1 IN ({Query})", CancellationToken.None).ToArrayAsync()).Throws<InvalidOperationException>();
        await Assert.That(source.Finished.Task.IsCompletedSuccessfully).IsTrue();
        await Assert.That(resources.MemoryReservedBytes).IsEqualTo(0L);
    }

    /// <summary>Cancels a pending asynchronous source read through statement or consumer tokens.</summary>
    /// <param name="consumerCancellation">Whether cancellation comes from the enumerator token.</param>
    /// <returns>Test completion.</returns>
    [Test]
    [Arguments(false)]
    [Arguments(true)]
    public async Task CancellationDuringAsyncWaitRunsFinally(bool consumerCancellation)
    {
        var source = new WaitingSource();
        var db = await CreateAsync(source);
        using var statement = new CancellationTokenSource();
        using var consumer = new CancellationTokenSource();
        await using var cursor = db.Current.QuerySql(Query, statement.Token).GetAsyncEnumerator(consumer.Token);
        await Assert.That(await cursor.MoveNextAsync()).IsTrue();
        await Assert.That(cursor.Current["id"]).IsEqualTo(1);
        var pending = cursor.MoveNextAsync().AsTask();
        await source.Waiting.Task.WaitAsync(GateTimeout);
        await (consumerCancellation ? consumer : statement).CancelAsync();
        await Assert.That(async () => await pending.WaitAsync(GateTimeout)).Throws<OperationCanceledException>();
        await source.Finished.Task.WaitAsync(GateTimeout);
        await Assert.That(source.Finished.Task.IsCompletedSuccessfully).IsTrue();
    }

    /// <summary>Cancelling an incomplete membership scan releases its previously retained keys.</summary>
    /// <returns>Test completion.</returns>
    [Test]
    public async Task CancelMembershipScan()
    {
        const int budget = 4096;
        var source = new WaitingSource();
        var db = await CreateAsync(source);
        using var resources = new SqlQueryResources(budget, 0);
        using var account = new SqlStatementLimits.AccountScope(resources);
        using var statement = new CancellationTokenSource();
        var pending = db.Current.QuerySql($"SELECT 1 WHERE 1 IN ({Query})", statement.Token).ToArrayAsync().AsTask();
        await source.Waiting.Task.WaitAsync(GateTimeout);
        await Assert.That(resources.MemoryReservedBytes).IsGreaterThan(0L);
        await statement.CancelAsync();
        await Assert.That(async () => await pending.WaitAsync(GateTimeout)).Throws<OperationCanceledException>();
        await Assert.That(resources.MemoryReservedBytes).IsEqualTo(0L);
    }

    /// <summary>Disposing a partially consumed SQL iterator disposes the underlying source.</summary>
    /// <returns>Test completion.</returns>
    [Test]
    public async Task PartialDisposalRunsFinally()
    {
        var source = new WaitingSource();
        var db = await CreateAsync(source);
        var cursor = db.Current.QuerySql(Query, CancellationToken.None).GetAsyncEnumerator();
        try
        {
            await Assert.That(await cursor.MoveNextAsync()).IsTrue();
        }
        finally
        {
            await cursor.DisposeAsync();
        }

        await source.Finished.Task.WaitAsync(GateTimeout);
        await Assert.That(source.Finished.Task.IsCompletedSuccessfully).IsTrue();
    }

    /// <summary>Breaking out of await foreach disposes the source without requesting its next batch.</summary>
    /// <returns>Test completion.</returns>
    [Test]
    public async Task EarlyBreakRunsFinally()
    {
        var source = new WaitingSource();
        var db = await CreateAsync(source);
        var observed = false;
        await foreach (var row in db.Current.QuerySql(Query, CancellationToken.None))
        {
            await Assert.That(row["id"]).IsEqualTo(1);
            observed = true;
            if (row["id"] is int id && id == 1)
            {
                break;
            }
        }

        await source.Finished.Task.WaitAsync(GateTimeout);
        await Assert.That(observed).IsTrue();
        await Assert.That(source.Waiting.Task.IsCompleted).IsFalse();
    }

    /// <summary>Activates the gated table reader through the public extension API.</summary>
    /// <param name="source">Reader lifetime tracker.</param>
    /// <returns>The activated database.</returns>
    private static async Task<Database> CreateAsync(WaitingSource source)
    {
        var function = new ApplicationTableFunction("app_waiting", [], [new ApplicationTableColumn("id", typeof(int))], source.Read);
        var db = new Database([], [new ApplicationTableExtension("waiting", "1.0.0", [function])]);
        _ = await db.ExecuteSqlAsync("LOAD waiting", CancellationToken.None);
        return db;
    }

    /// <summary>Yields one row, then awaits cancellation while tracking cleanup.</summary>
    private sealed class WaitingSource
    {
        /// <summary>Gets the signal that the asynchronous read is pending.</summary>
        internal TaskCompletionSource<bool> Waiting { get; } = new(TaskCreationOptions.RunContinuationsAsynchronously);

        /// <summary>Gets the signal that the iterator finally block has executed.</summary>
        internal TaskCompletionSource<bool> Finished { get; } = new(TaskCreationOptions.RunContinuationsAsynchronously);

        /// <summary>Supplies a first batch followed by a cancellation-aware wait.</summary>
        /// <param name="scan">Advisory scan request.</param>
        /// <param name="token">Combined SQL and consumer cancellation.</param>
        /// <returns>The source batches.</returns>
        internal async IAsyncEnumerable<IReadOnlyList<object?[]>> Read(ApplicationTableScan scan, [EnumeratorCancellation] CancellationToken token)
        {
            _ = scan;
            try
            {
                yield return [[1]];
                _ = Waiting.TrySetResult(true);
                await Task.Delay(Timeout.Infinite, token);
            }
            finally
            {
                await Task.Yield();
                _ = Finished.TrySetResult(true);
            }
        }
    }
}
