// Copyright (c) 2019-2026 Chris Pulman and contributors. All rights reserved.
// Chris Pulman and contributors licenses this file to you under the MIT license.
// See the LICENSE file in the project root for full license information.

namespace ReactiveDB.Tests;

/// <summary>Checks shared serial SQL admission.</summary>
public sealed class SqlWriteQueueTests
{
    /// <summary>Shared increment statement.</summary>
    private const string Increment = "UPDATE item SET n = n + 1";

    /// <summary>Initial counter.</summary>
    private const string CreateItem = "CREATE TABLE item AS SELECT 0 AS n";

    /// <summary>Expected successful writes.</summary>
    private const int Successful = 2;

    /// <summary>A queued update joins the lease of its reader even when SQL diagnostics wrap the scan.</summary>
    /// <param name="logging">Whether to log SQL.</param>
    /// <returns>Completion.</returns>
    [Test]
    [Arguments(false)]
    [Arguments(true)]
    public async Task UpdateInsideReader(bool logging)
    {
        const long size = 262_144;
        var database = new Database();
        _ = await database.ExecuteSqlAsync(CreateItem, default);
        if (logging)
        {
            _ = await database.ExecuteSqlAsync("SET enable_logging=true", default);
        }

        var budget = new MemoryBudget(size, size);
        database.MemoryBudget = budget;
        var executor = new ObservedExecutor(database);
        await using var queue = new SqlWriteQueue(executor, 1);
        await using (var reader = database.Current.QuerySql("SELECT n FROM item", default).GetAsyncEnumerator())
        {
            await Assert.That(await reader.MoveNextAsync()).IsTrue();
            await Assert.That(budget.UsedBytes).IsEqualTo(size);
            var write = queue.ExecuteSqlAsync(Increment, default);
            await executor.Started.Task;
            await Assert.That(budget.WaitingStatements).IsZero();
            await Assert.That(await write).IsEqualTo(1L);
        }

        await Assert.That(budget.UsedBytes).IsEqualTo(0L);
    }

    /// <summary>Disposal drains an independent write that waits for memory until canceled.</summary>
    /// <returns>Completion.</returns>
    [Test]
    public async Task DisposeDuringLeaseWait()
    {
        var database = new Database();
        _ = await database.ExecuteSqlAsync(CreateItem, default);
        var budget = new MemoryBudget(1, 1);
        database.MemoryBudget = budget;
        await using var reader = database.Current.QuerySql("SELECT n FROM item", default).GetAsyncEnumerator();
        await Assert.That(await reader.MoveNextAsync()).IsTrue();
        var executor = new ObservedExecutor(database);
        await using var queue = new SqlWriteQueue(executor, 1);
        using var cancellation = new CancellationTokenSource();
        ValueTask<long> write;
        using (ExecutionContext.SuppressFlow())
        {
            write = queue.ExecuteSqlAsync(Increment, cancellation.Token);
        }

        await executor.Started.Task;
        var disposal = queue.DisposeAsync();
        var waiting = (budget.WaitingStatements, disposal.IsCompleted);
        await cancellation.CancelAsync();
        await disposal;
        await Assert.That(waiting).IsEqualTo((1, false));
        await Assert.That(async () => await write).Throws<OperationCanceledException>();
        await Assert.That(budget.WaitingStatements).IsZero();
    }

    /// <summary>Each call has its own ambient state, including when the caller suppresses flow.</summary>
    /// <returns>Completion.</returns>
    [Test]
    public async Task CallerContexts()
    {
        var executor = new AmbientExecutor();
        executor.Value.Value = Successful;
        await using var queue = new SqlWriteQueue(executor, 1);
        executor.Value.Value = 1;
        await Assert.That(await queue.ExecuteSqlAsync(Increment, default)).IsEqualTo(1L);
        ValueTask<long> suppressed;
        using (ExecutionContext.SuppressFlow())
        {
            suppressed = queue.ExecuteSqlAsync(Increment, default);
        }

        await Assert.That(await suppressed).IsEqualTo(0L);
        await Assert.That(await queue.ExecuteSqlAsync(Increment, default)).IsEqualTo(1L);
    }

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
            _ = await queue.ExecuteSqlAsync(CreateItem, CancellationToken.None);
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
        _ = await queue.ExecuteSqlAsync(CreateItem, CancellationToken.None);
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
        var first = queue.ExecuteSqlAsync("first", CancellationToken.None).AsTask();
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
        var first = queue.ExecuteSqlAsync("first", cancellation.Token).AsTask();
        await executor.Entered.Task;
        await cancellation.CancelAsync();
        await Assert.That(async () => await first).Throws<OperationCanceledException>();
        await Assert.That(await queue.ExecuteSqlAsync("last", CancellationToken.None)).IsEqualTo((long)Successful);
    }

    /// <summary>Signals after the database has requested its lease.</summary>
    /// <param name="database">Write target.</param>
    private sealed class ObservedExecutor(Database database) : ISqlExecutor
    {
        /// <summary>Gets the statement start signal.</summary>
        public TaskCompletionSource Started { get; } = new(TaskCreationOptions.RunContinuationsAsynchronously);

        /// <inheritdoc/>
        public ValueTask<long> ExecuteSqlAsync(string sql, CancellationToken cancellationToken)
        {
            var result = database.ExecuteSqlAsync(sql, cancellationToken);
            Started.SetResult();
            return result;
        }
    }

    /// <summary>Reads ambient state after an asynchronous handoff.</summary>
    private sealed class AmbientExecutor : ISqlExecutor
    {
        /// <summary>Gets the caller marker.</summary>
        public AsyncLocal<long> Value { get; } = new();

        /// <inheritdoc/>
        public async ValueTask<long> ExecuteSqlAsync(string sql, CancellationToken cancellationToken)
        {
            await Task.Yield();
            return Value.Value;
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
