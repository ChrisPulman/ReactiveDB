// Copyright (c) 2019-2026 Chris Pulman and contributors. All rights reserved.
// Chris Pulman and contributors licenses this file to you under the MIT license.
// See the LICENSE file in the project root for full license information.

using System.Runtime.CompilerServices;

namespace ReactiveDB.Tests;

/// <summary>Exercises merge shapes and failures at deterministic ownership boundaries.</summary>
public sealed class SqlExternalSortMergeTests
{
    /// <summary>Small enough to form many runs from the test inputs.</summary>
    private const int Budget = 8_192;

    /// <summary>Disk quota that holds all merge inputs and outputs in the tests.</summary>
    private const int DiskBudget = 4_000_000;

    /// <summary>Inputs used to force an intermediate merge.</summary>
    private const int RowCount = 512;

    /// <summary>Number of distinct sort keys.</summary>
    private const int KeyCount = 7;

    /// <summary>The default unlimited setting retains the existing in-memory query route.</summary>
    /// <returns>Assertion completion.</returns>
    [Test]
    public async Task UnlimitedSqlOrderDoesNotCreateSpillDirectory()
    {
        var database = new Database();
        var root = Path.Combine(Path.GetTempPath(), $"reactivedb-unused-sort-{Guid.NewGuid():N}");
        var literal = root.Replace("'", "''", StringComparison.Ordinal);
        _ = await database.ExecuteSqlAsync($"SET query_spill_directory = '{literal}'", default);
        var rows = await database.Current.QuerySql("SELECT i FROM range(512) t(i) ORDER BY i DESC", default).ToArrayAsync();
        await Assert.That(rows.Length).IsEqualTo(RowCount);
        for (var i = 0; i < rows.Length; i++)
        {
            await Assert.That((long)rows[i]["i"]!).IsEqualTo(RowCount - i - 1L);
        }

        await Assert.That(Directory.Exists(root)).IsFalse();
        await Assert.That(async () => await database.Current.QuerySql("SELECT i FROM range(512) t(i) ORDER BY missing", default).ToArrayAsync()).Throws<ArgumentException>();
        await Assert.That(Directory.Exists(root)).IsFalse();
    }

    /// <summary>Checks empty, memory-only and uneven merge trees, stable peers and offset exhaustion.</summary>
    /// <param name="count">Input row count.</param>
    /// <param name="offset">Rows skipped by the page.</param>
    /// <param name="limit">Requested page length.</param>
    /// <param name="ties">Whether boundary peers are included.</param>
    /// <returns>Assertion completion.</returns>
    [Test]
    [Arguments(0, 0, 10, false)]
    [Arguments(3, 1, 1, false)]
    [Arguments(512, 3, 4, true)]
    [Arguments(137, 0, 137, false)]
    [Arguments(231, 300, 2, false)]
    [Arguments(347, 0, 2, false)]
    public async Task StablePagesMatchReference(int count, int offset, int limit, bool ties)
    {
        using var resources = new SqlQueryResources(Budget, DiskBudget);
        var sort = new SqlExternalSort(resources, [new("key", false, false)], count);
        var actual = await sort.PageAsync(Input(count), offset, limit, ties, default).Select(static row => row.Position).ToArrayAsync();
        var ordered = new List<long>();
        for (var key = 0; key < KeyCount; key++)
        {
            for (var position = key; position < count; position += KeyCount)
            {
                ordered.Add(position);
            }
        }

        var skip = Math.Min(offset, ordered.Count);
        var end = Math.Min(skip + limit, ordered.Count);
        if (ties && end > skip)
        {
            while (end < ordered.Count && ordered[end] % KeyCount == ordered[end - 1] % KeyCount)
            {
                end++;
            }
        }

        await Assert.That(actual.SequenceEqual(ordered.GetRange(skip, end - skip))).IsTrue();
        await Clean(resources);
    }

    /// <summary>Cancels only after an intermediate output and both decoded input heads exist.</summary>
    /// <returns>Assertion completion.</returns>
    [Test]
    public async Task IntermediateMergeCancellationReleasesEveryRun()
    {
        const int mergeFileCount = 3;
        using var resources = new SqlQueryResources(Budget, DiskBudget);
        using var cancellation = new CancellationTokenSource();
        var observedFiles = 0;
        var mergeCount = 0;
        var sort = new SqlExternalSort(resources, [new("key", false, false)], RowCount, () =>
        {
            mergeCount++;
            observedFiles = resources.OwnedSpillFileCount;
            cancellation.Cancel();
        });
        await using var page = sort.PageAsync(Input(RowCount), 0, RowCount, false, cancellation.Token).GetAsyncEnumerator();
        await Assert.That(async () => await page.MoveNextAsync()).Throws<OperationCanceledException>();
        await Assert.That(mergeCount).IsEqualTo(1);
        await Assert.That(observedFiles).IsEqualTo(mergeFileCount);
        await Assert.That(resources.SpillBytesWritten).IsGreaterThan(0L);
        await Clean(resources);
    }

    /// <summary>A competing reservation fails before the sort retains its pending row.</summary>
    /// <returns>Assertion completion.</returns>
    [Test]
    public async Task SharedMemoryExhaustionLeavesOnlyCallerReservation()
    {
        using var resources = new SqlQueryResources(Budget, DiskBudget);
        await Assert.That(resources.TryReserve(Budget)).IsTrue();
        var sort = new SqlExternalSort(resources, [new("key", false, false)], 1);
        await using var page = sort.PageAsync(Input(1), 0, 1, false, default).GetAsyncEnumerator();
        var error = await Assert.That(async () => await page.MoveNextAsync()).Throws<InvalidOperationException>();
        await Assert.That(error!.Message).Contains("query_memory_bytes");
        await Assert.That(resources.MemoryReservedBytes).IsEqualTo((long)Budget);
        resources.Release(Budget);
        await Clean(resources);
    }

    /// <summary>Quota exhaustion while flushing returns pending and retained row reservations.</summary>
    /// <returns>Assertion completion.</returns>
    [Test]
    public async Task FlushQuotaFailureReleasesPendingRow()
    {
        const int headerBytes = 24;
        using var resources = new SqlQueryResources(Budget, headerBytes);
        var sort = new SqlExternalSort(resources, [new("key", false, false)], RowCount);
        await using var page = sort.PageAsync(Input(RowCount), 0, RowCount, false, default).GetAsyncEnumerator();
        var error = await Assert.That(async () => await page.MoveNextAsync()).Throws<InvalidOperationException>();
        await Assert.That(error!.Message).Contains("query_spill_bytes");
        await Clean(resources);
    }

    /// <summary>Waits for an asynchronous input teardown before reporting the memory failure.</summary>
    /// <returns>Assertion completion.</returns>
    [Test]
    public async Task MemoryFailureAwaitsSourceDisposal()
    {
        const int memory = 256;
        const int timeoutSeconds = TestHangGuard.Seconds;
        using var resources = new SqlQueryResources(memory, DiskBudget);
        var closing = new TaskCompletionSource(TaskCreationOptions.RunContinuationsAsynchronously);
        var closed = new TaskCompletionSource(TaskCreationOptions.RunContinuationsAsynchronously);
        var sort = new SqlExternalSort(resources, [new("key", false, false)], 1);
        await using var page = sort.PageAsync(WithAsyncDisposal(closing, closed.Task), 0, 1, false, default).GetAsyncEnumerator();
        var move = page.MoveNextAsync().AsTask();
        try
        {
            await closing.Task.WaitAsync(TimeSpan.FromSeconds(timeoutSeconds));
            await Assert.That(move.IsCompleted).IsFalse();
        }
        finally
        {
            _ = closed.TrySetResult();
        }

        var error = await Assert.That(async () => await move).Throws<InvalidOperationException>();
        await Assert.That(error!.Message).Contains("query_memory_bytes");
        await Clean(resources);
    }

    /// <summary>Produces a row and waits for asynchronous source cleanup.</summary>
    /// <param name="closing">Signal that disposal has begun.</param>
    /// <param name="closed">Completion of disposal.</param>
    /// <returns>The source row.</returns>
    private static async IAsyncEnumerable<SqlSortEntry> WithAsyncDisposal(TaskCompletionSource closing, Task closed)
    {
        try
        {
            yield return new(0, [0], 0);
        }
        finally
        {
            _ = closing.TrySetResult();
            await closed.ConfigureAwait(false);
        }
    }

    /// <summary>Produces a repeatable mixture of keys and stable encounter positions.</summary>
    /// <param name="count">Number of entries.</param>
    /// <param name="token">Enumeration cancellation.</param>
    /// <returns>Candidate entries.</returns>
    private static async IAsyncEnumerable<SqlSortEntry> Input(int count, [EnumeratorCancellation] CancellationToken token = default)
    {
        await Task.Yield();
        for (var position = 0; position < count; position++)
        {
            token.ThrowIfCancellationRequested();
            yield return new(position, [position % KeyCount], position);
        }
    }

    /// <summary>Verifies cleanup before the resource manager's disposal can mask ownership leaks.</summary>
    /// <param name="resources">Account under test.</param>
    /// <returns>Assertion completion.</returns>
    private static async Task Clean(SqlQueryResources resources)
    {
        await Assert.That(resources.MemoryReservedBytes).IsEqualTo(0L);
        await Assert.That(resources.SpillReservedBytes).IsEqualTo(0L);
        await Assert.That(resources.OwnedSpillFileCount).IsEqualTo(0);
        await Assert.That(resources.CleanupFailures).IsEmpty()
            .Because(string.Join(Environment.NewLine, resources.CleanupFailures));
        await Assert.That(Directory.Exists(resources.SpillDirectory)).IsFalse()
            .Because($"All runs must be removed before returning from the sort at {resources.SpillDirectory}.");
    }
}
