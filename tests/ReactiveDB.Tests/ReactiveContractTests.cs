// Copyright (c) 2019-2026 Chris Pulman and contributors. All rights reserved.
// Chris Pulman and contributors licenses this file to you under the MIT license.
// See the LICENSE file in the project root for full license information.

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
        await Assert.That(await slow.MoveNextAsync()).IsTrue();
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
            await Assert.That(async () => await failed).Throws<OperationCanceledException>();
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
