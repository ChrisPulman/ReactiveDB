// Copyright (c) 2019-2026 Chris Pulman and contributors. All rights reserved.
// Chris Pulman and contributors licenses this file to you under the MIT license.
// See the LICENSE file in the project root for full license information.

namespace ReactiveDB.Tests;

/// <summary>Checks shared serial SQL admission.</summary>
public sealed class SqlWriteQueueTests
{
    /// <summary>Initial table.</summary>
    private const string Create = "CREATE TABLE item AS SELECT 0 AS n";

    /// <summary>Command that blocks.</summary>
    private const string First = "first";

    /// <summary>Shared increment statement.</summary>
    private const string Increment = "UPDATE item SET n = n + 1";

    /// <summary>Expected successful writes.</summary>
    private const int Successful = 2;

    /// <summary>Concurrent producers preserve every file commit and borrowed ownership.</summary>
    /// <returns>Completion.</returns>
    [Test]
    public async Task ConcurrentFileWrites()
    {
        const int count = 32;
        var path = Path.Combine(Path.GetTempPath(), Guid.NewGuid() + DatabaseFile.FileExtension);
        try
        {
            await using var file = await DatabaseFile.OpenAsync(path, new(), CancellationToken.None);
            var queue = new SqlWriteQueue(file, 1);
            _ = await queue.ExecuteSqlAsync(Create, CancellationToken.None);
            var writes = new Task<long>[count];
            for (var index = 0; index < count; index++)
            {
                writes[index] = queue.ExecuteSqlAsync(Increment, CancellationToken.None).AsTask();
            }

            var results = await Task.WhenAll(writes);
            await queue.DisposeAsync();
            foreach (var result in results)
            {
                await Assert.That(result).IsEqualTo(1L);
            }

            await Assert.That(file.Current.Version).IsEqualTo((long)count + 1);
            _ = await file.ExecuteSqlAsync(Increment, CancellationToken.None);
        }
        finally
        {
            foreach (var artifact in Directory.GetFiles(Path.GetDirectoryName(path)!, $"{Path.GetFileName(path)}*"))
            {
                File.Delete(artifact);
            }
        }
    }

    /// <summary>Errors and canceled commands do not prevent subsequent commits.</summary>
    /// <returns>Completion.</returns>
    [Test]
    public async Task IndependentResults()
    {
        var database = new Database();
        await using var queue = new SqlWriteQueue(database, 1);
        _ = await queue.ExecuteSqlAsync(Create, CancellationToken.None);
        await Assert.That(async () => await queue.ExecuteSqlAsync("INVALID", CancellationToken.None)).Throws<Exception>();
        using var canceled = new CancellationTokenSource();
        await canceled.CancelAsync();
        await Assert.That(async () => await queue.ExecuteSqlAsync(Increment, canceled.Token)).Throws<OperationCanceledException>();
        await Assert.That(await queue.ExecuteSqlAsync(Increment, CancellationToken.None)).IsEqualTo(1L);
        await queue.DisposeAsync();
        await Assert.That(async () => await queue.ExecuteSqlAsync(Increment, CancellationToken.None)).Throws<ObjectDisposedException>();
        await Assert.That(database.Current.Version).IsEqualTo((long)Successful);
    }

    /// <summary>Rejects invalid construction and statements.</summary>
    /// <returns>Completion.</returns>
    [Test]
    public async Task InvalidArguments()
    {
        await Assert.That(static () => new SqlWriteQueue(null!, 1)).Throws<ArgumentNullException>();
        await Assert.That(static () => new SqlWriteQueue(new Database(), 0)).Throws<ArgumentOutOfRangeException>();
        await using var queue = new SqlWriteQueue(new Database(), 1);
        await Assert.That(async () => await queue.ExecuteSqlAsync(null!, CancellationToken.None)).Throws<ArgumentNullException>();
        await Assert.That(async () => await queue.ExecuteSqlAsync(" ", CancellationToken.None)).Throws<ArgumentException>();
    }

    /// <summary>A blocked executor makes cancellation and admission ordering deterministic.</summary>
    /// <returns>Completion.</returns>
    [Test]
    public async Task PendingCancellationAndBackpressure()
    {
        var executor = new BlockingExecutor();
        await using var queue = new SqlWriteQueue(executor, 1);
        var first = queue.ExecuteSqlAsync(First, CancellationToken.None).AsTask();
        await executor.Entered.Task;
        using var cancellation = new CancellationTokenSource();
        var canceled = queue.ExecuteSqlAsync("canceled", cancellation.Token).AsTask();
        var last = queue.ExecuteSqlAsync("last", CancellationToken.None).AsTask();
        await Assert.That(last.IsCompleted).IsFalse();
        await cancellation.CancelAsync();
        await Assert.That(async () => await canceled).Throws<OperationCanceledException>();
        executor.Release.SetResult();
        await Assert.That(await first).IsEqualTo(1L);
        await Assert.That(async () => await canceled).Throws<OperationCanceledException>();
        await Assert.That(await last).IsEqualTo((long)Successful);
        await Assert.That(executor.Calls).IsEqualTo(Successful);
    }

    /// <summary>Running cancellation is reported by the executor and draining continues.</summary>
    /// <returns>Completion.</returns>
    [Test]
    public async Task RunningCancellation()
    {
        var executor = new BlockingExecutor();
        await using var queue = new SqlWriteQueue(executor, 1);
        using var cancellation = new CancellationTokenSource();
        var first = queue.ExecuteSqlAsync(First, cancellation.Token).AsTask();
        await executor.Entered.Task;
        await cancellation.CancelAsync();
        await Assert.That(async () => await first).Throws<OperationCanceledException>();
        await Assert.That(await queue.ExecuteSqlAsync("last", CancellationToken.None)).IsEqualTo((long)Successful);
    }

    /// <summary>Queued statements can join the lease of their caller even with diagnostic logging.</summary>
    /// <param name="logging">Enable SQL logging.</param>
    /// <param name="token">Test deadline.</param>
    /// <returns>Completion.</returns>
    [Test]
    [Arguments(false)]
    [Arguments(true)]
    [Timeout(TestHangGuard.Milliseconds)]
    public async Task OpenReader(bool logging, CancellationToken token)
    {
        const long bytes = 262_144;
        var db = new Database();
        _ = await db.ExecuteSqlAsync(Create, token);
        if (logging)
        {
            _ = await db.ExecuteSqlAsync("SET enable_logging=true", token);
        }

        var budget = new MemoryBudget(bytes, bytes);
        db.MemoryBudget = budget;
        await using var queue = new SqlWriteQueue(db, 1);
        await foreach (var row in db.Current.QuerySql("SELECT n FROM item", token))
        {
            await Assert.That(row["n"]).IsEqualTo(0);
            await Assert.That(budget.UsedBytes).IsEqualTo(bytes);
            await Assert.That(await queue.ExecuteSqlAsync(Increment, token)).IsEqualTo(1L);
        }

        await Assert.That(budget.UsedBytes).IsEqualTo(0L);
        await Assert.That(await queue.ExecuteSqlAsync(Increment, token)).IsEqualTo(1L);
    }

    /// <summary>Disposal drains accepted commands while cancellation releases a blocked executor.</summary>
    /// <returns>Completion.</returns>
    [Test]
    public async Task DisposeWhileWaiting()
    {
        var executor = new BlockingExecutor();
        await using var queue = new SqlWriteQueue(executor, 1);
        using var cancellation = new CancellationTokenSource();
        var first = queue.ExecuteSqlAsync(First, cancellation.Token).AsTask();
        await executor.Entered.Task;
        var pending = queue.ExecuteSqlAsync("pending", CancellationToken.None).AsTask();
        var waiting = queue.ExecuteSqlAsync("waiting", CancellationToken.None).AsTask();
        var drain = queue.DisposeAsync().AsTask();
        await Assert.That(drain.IsCompleted).IsFalse();
        await cancellation.CancelAsync();
        await drain;
        await Assert.That(async () => await first).Throws<OperationCanceledException>();
        await Assert.That(await pending).IsEqualTo((long)Successful);
        await Assert.That(async () => await waiting).Throws<ObjectDisposedException>();
    }

    /// <summary>Each invocation sees its own context, including a caller that suppresses flow.</summary>
    /// <returns>Completion.</returns>
    [Test]
    public async Task CallerContext()
    {
        var local = new AsyncLocal<long> { Value = Successful };
        await using var queue = new SqlWriteQueue(new ContextExecutor(local), 1);
        local.Value = 1;
        await Assert.That(await queue.ExecuteSqlAsync(Increment, CancellationToken.None)).IsEqualTo(1L);
        ValueTask<long> suppressed;
        using (ExecutionContext.SuppressFlow())
        {
            suppressed = queue.ExecuteSqlAsync(Increment, CancellationToken.None);
        }

        await Assert.That(await suppressed).IsEqualTo(0L);
        await Assert.That(local.Value).IsEqualTo(1L);
    }

    /// <summary>Reads the caller value and changes it inside the invocation.</summary>
    /// <param name="local">Caller value.</param>
    private sealed class ContextExecutor(AsyncLocal<long> local) : ISqlExecutor
    {
        /// <inheritdoc/>
        public ValueTask<long> ExecuteSqlAsync(string sql, CancellationToken cancellationToken)
        {
            var value = local.Value;
            local.Value++;
            return new(value);
        }
    }

    /// <summary>Controlled write execution.</summary>
    private sealed class BlockingExecutor : ISqlExecutor
    {
        /// <summary>Gets the first invocation signal.</summary>
        public TaskCompletionSource Entered { get; } = new(TaskCreationOptions.RunContinuationsAsynchronously);

        /// <summary>Gets the first invocation release.</summary>
        public TaskCompletionSource Release { get; } = new(TaskCreationOptions.RunContinuationsAsynchronously);

        /// <summary>Gets the number of executions.</summary>
        public int Calls { get; private set; }

        /// <inheritdoc/>
        public async ValueTask<long> ExecuteSqlAsync(string sql, CancellationToken cancellationToken)
        {
            Calls++;
            if (Calls == 1)
            {
                Entered.SetResult();
                await Release.Task.WaitAsync(cancellationToken);
            }

            return Calls;
        }
    }
}
