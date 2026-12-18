// Copyright (c) 2019-2026 Chris Pulman and contributors. All rights reserved.
// Chris Pulman and contributors licenses this file to you under the MIT license.
// See the LICENSE file in the project root for full license information.

namespace ReactiveDB.Tests;

/// <summary>Checks shared serial SQL admission.</summary>
public sealed class SqlWriteQueueTests
{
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
            _ = await queue.ExecuteSqlAsync("CREATE TABLE item AS SELECT 0 AS n", CancellationToken.None);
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
        _ = await queue.ExecuteSqlAsync("CREATE TABLE item AS SELECT 0 AS n", CancellationToken.None);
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
