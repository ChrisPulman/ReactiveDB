// Copyright (c) 2019-2026 Chris Pulman and contributors. All rights reserved.
// Chris Pulman and contributors licenses this file to you under the MIT license.
// See the LICENSE file in the project root for full license information.

using ReactiveUI.Primitives;
using ReactiveUI.Primitives.Async;

namespace ReactiveDB.Tests;

/// <summary>Checks independent observers across a burst of commits.</summary>
public sealed class ReactiveContractTests
{
    /// <summary>Number of commits while an observer is suspended.</summary>
    private const int Commits = 16;

    /// <summary>Checks coalescing and stable historical snapshots.</summary>
    /// <returns>Completion.</returns>
    [Test]
    public async Task SlowTableObserverCoalesces()
    {
        var table = new Table<int, int>(static value => value);
        await using var slow = table.WatchAsync().GetAsyncEnumerator();
        await using var fast = table.WatchAsync().GetAsyncEnumerator();
        await Assert.That(await slow.MoveNextAsync().AsTask().WaitAsync(TimeSpan.FromMinutes(1))).IsTrue();
        await Assert.That(await fast.MoveNextAsync()).IsTrue();
        var initial = slow.Current;
        for (var i = 0; i < Commits; i++)
        {
            var pending = fast.MoveNextAsync().AsTask();
            _ = await table.InsertAsync([i]);
            await Assert.That(await pending.WaitAsync(TimeSpan.FromMinutes(1))).IsTrue();
            await Assert.That(fast.Current.Rows.Count).IsEqualTo(i + 1);
        }

        await Assert.That(await slow.MoveNextAsync()).IsTrue();
        await Assert.That(slow.Current.Rows.Count).IsEqualTo(Commits);
        await Assert.That(initial.Rows.Count).IsEqualTo(0);
    }

    /// <summary>Shows that a blocked callback limits upstream requests to one row per subscriber.</summary>
    /// <returns>Completion.</returns>
    [Test]
    public async Task CallbackBackpressure()
    {
        var entered = new TaskCompletionSource(TaskCreationOptions.RunContinuationsAsynchronously);
        var resume = new TaskCompletionSource(TaskCreationOptions.RunContinuationsAsynchronously);
        var requested = 0;
        using var timeout = new CancellationTokenSource(TimeSpan.FromMinutes(1));
        var slow = ConsumeAsync();
        await entered.Task.WaitAsync(timeout.Token);
        await Assert.That(Volatile.Read(ref requested)).IsEqualTo(1);
        var independent = await Rows().ToSignal(timeout.Token).CollectArrayAsync();
        await Assert.That(independent.Length).IsEqualTo(Commits);
        await Assert.That(Volatile.Read(ref requested)).IsEqualTo(Commits + 1);
        resume.SetResult();
        await Assert.That(async () => await slow.WaitAsync(timeout.Token)).Throws<InvalidOperationException>();
        await Assert.That(Volatile.Read(ref requested)).IsEqualTo(Commits + 1);

        async Task ConsumeAsync() =>
            _ = await Rows().ForEachSignal(async (_, token) =>
            {
                entered.SetResult();
                await resume.Task.WaitAsync(token);
                throw new InvalidOperationException("Observer failed.");
            }).AsSignal().CollectArrayAsync();

        async IAsyncEnumerable<int> Rows()
        {
            await Task.Yield();
            for (var i = 0; i < Commits; i++)
            {
                _ = Interlocked.Increment(ref requested);
                yield return i;
            }
        }
    }

    /// <summary>Checks a failed observer does not prevent durable notifications.</summary>
    /// <returns>Completion.</returns>
    [Test]
    public async Task CancelledObserverDoesNotAffectOthers()
    {
        var directory = Directory.CreateTempSubdirectory();
        var path = Path.Combine(directory.FullName, "watch.dbrx");
        try
        {
            await using var database = await DatabaseFile.OpenAsync(path, new(), CancellationToken.None);
            using var cancellation = new CancellationTokenSource();
            await using var cancelled = database.WatchAsync(cancellation.Token).GetAsyncEnumerator();
            await using var healthy = database.WatchAsync(CancellationToken.None).GetAsyncEnumerator();
            await Assert.That(await cancelled.MoveNextAsync()).IsTrue();
            await Assert.That(await healthy.MoveNextAsync()).IsTrue();
            var failed = cancelled.MoveNextAsync().AsTask();
            var pending = healthy.MoveNextAsync().AsTask();
            await cancellation.CancelAsync();
            await Assert.That(async () => await failed.WaitAsync(TimeSpan.FromMinutes(1))).Throws<OperationCanceledException>();
            _ = await database.ExecuteSqlAsync("CREATE TABLE items (id INTEGER)", CancellationToken.None);
            await Assert.That(await pending.WaitAsync(TimeSpan.FromMinutes(1))).IsTrue();
            await Assert.That(healthy.Current.Version).IsEqualTo(database.Current.Version);
        }
        finally
        {
            Directory.Delete(directory.FullName, true);
        }
    }
}
