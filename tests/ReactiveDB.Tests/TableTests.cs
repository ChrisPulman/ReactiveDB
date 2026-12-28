// Copyright (c) 2019-2026 Chris Pulman and contributors. All rights reserved.
// Chris Pulman and contributors licenses this file to you under the MIT license.
// See the LICENSE file in the project root for full license information.

namespace ReactiveDB.Tests;

/// <summary>Verifies atomic table snapshots.</summary>
public class TableTests
{
    /// <summary>The second key or version.</summary>
    private const int Second = 2;

    /// <summary>The third key or version.</summary>
    private const int Third = 3;

    /// <summary>The barrier timeout.</summary>
    private const int BarrierTimeoutSeconds = TestHangGuard.Seconds;

    /// <summary>Exercises mutations and immutable reads.</summary>
    /// <returns>The asynchronous test.</returns>
    [Test]
    public async Task MutationsPreserveSnapshots()
    {
        var table = new Table<int, int>(static x => x);
        await Assert.That(table.Version).IsEqualTo(0);
        await Assert.That(await table.InsertAsync([1, Second])).IsEqualTo(1);
        var read = table.ReadAsync();
        await Assert.That(await table.UpsertAsync([Second, Third], CancellationToken.None)).IsEqualTo(Second);
        var original = new List<int>();
        await foreach (var row in read)
        {
            original.Add(row);
        }

        await Assert.That(original.Count).IsEqualTo(Second);
        await Assert.That(await table.DeleteAsync(static x => x == 1, CancellationToken.None)).IsEqualTo(Third);
        await Assert.That(await table.DeleteAsync(static _ => false, CancellationToken.None)).IsEqualTo(Third);
        await Assert.That(await table.InsertAsync([])).IsEqualTo(Third);
        await foreach (var row in table.ReadAsync(CancellationToken.None))
        {
            await Assert.That(row > 1).IsTrue();
        }
    }

    /// <summary>Verifies input failures leave the table unchanged.</summary>
    /// <returns>The asynchronous test.</returns>
    [Test]
    public async Task FailuresAreAtomic()
    {
        var table = new Table<int, int>(static x => x);
        await Assert.ThrowsAsync<ArgumentNullException>(static () =>
        {
            _ = new Table<int, int>((Func<int, int>)null!);
            return Task.CompletedTask;
        });
        await Assert.ThrowsAsync<ArgumentNullException>(() => table.InsertAsync(null!).AsTask());
        await Assert.ThrowsAsync<ArgumentNullException>(() => table.DeleteAsync(null!, CancellationToken.None).AsTask());
        await Assert.ThrowsAsync<InvalidOperationException>(() => table.InsertAsync([1, 1]).AsTask());
        await Assert.That(table.Version).IsEqualTo(0);
        using var cancellation = new CancellationTokenSource();
        await cancellation.CancelAsync();
        await Assert.ThrowsAsync<OperationCanceledException>(() => table.InsertAsync([1], cancellation.Token).AsTask());
        await using var reader = table.ReadAsync(cancellation.Token).GetAsyncEnumerator();
        await Assert.ThrowsAsync<OperationCanceledException>(() => reader.MoveNextAsync().AsTask());
        await table.InsertAsync([1]);
        await Assert.ThrowsAsync<OperationCanceledException>(() => table.DeleteAsync(static _ => true, cancellation.Token).AsTask());
    }

    /// <summary>Verifies initial and updated watch snapshots and cancellation.</summary>
    /// <returns>The asynchronous test.</returns>
    [Test]
    public async Task WatchObservesCommits()
    {
        var table = new Table<int, int>(static x => x);
        using var cancellation = new CancellationTokenSource();
        await using var watcher = table.WatchAsync().GetAsyncEnumerator(cancellation.Token);
        await Assert.That(await watcher.MoveNextAsync()).IsTrue();
        var initial = watcher.Current;
        await Assert.That(initial.Version).IsEqualTo(0);
        await Assert.That(initial.Rows.Count).IsEqualTo(0);
        await table.InsertAsync([1]);
        await Assert.That(await watcher.MoveNextAsync()).IsTrue();
        await Assert.That(watcher.Current.Version).IsEqualTo(1);
        await Assert.That(watcher.Current.Rows[1]).IsEqualTo(1);
        await cancellation.CancelAsync();
        await Assert.ThrowsAsync<OperationCanceledException>(() => watcher.MoveNextAsync().AsTask());
    }

    /// <summary>Disposes readers suspended at a row and monitors waiting for a change.</summary>
    /// <returns>The asynchronous test.</returns>
    [Test]
    public async Task ReadersCanStopEarly()
    {
        var table = new Table<int, int>(static key => key);
        using var producer = new CancellationTokenSource();
        using var consumer = new CancellationTokenSource();
        await using var watcher = table.WatchAsync(producer.Token).GetAsyncEnumerator(consumer.Token);
        await Assert.That(await watcher.MoveNextAsync()).IsTrue();
        var pending = watcher.MoveNextAsync();
        _ = await table.InsertAsync([1, Second]);
        await Assert.That(await pending).IsTrue();
        await using var reader = table.ReadAsync(producer.Token).GetAsyncEnumerator(consumer.Token);
        await Assert.That(await reader.MoveNextAsync()).IsTrue();
        await Assert.That(watcher.Current.Rows.ContainsKey(reader.Current)).IsTrue();
    }

    /// <summary>Checks stable keys, swaps, duplicate rejection and rollback.</summary>
    /// <returns>The test task.</returns>
    [Test]
    public async Task UpdatesPreserveConstraints()
    {
        var table = new Table<int, (int Id, string Name)>(static row => row.Id);
        _ = await table.InsertAsync([(1, "one"), (Second, "two")]);
        var snapshot = table.Current;
        _ = await table.UpdateAsync(static row => row.Id == 1, static row => (row.Id, "changed"), CancellationToken.None);
        _ = await table.UpdateAsync(static _ => true, static row => (Third - row.Id, row.Name), CancellationToken.None);
        await Assert.That(table.Current.Rows[Second].Name).IsEqualTo("changed");
        await Assert.That(snapshot.Rows[1].Name).IsEqualTo("one");
        await Assert.That(async () => await table.UpdateAsync(static row => row.Id == 1, static row => (Second, row.Name), CancellationToken.None)).Throws<InvalidOperationException>();
        await Assert.That(table.Version).IsEqualTo(Third);
        await Assert.That(table.Current.Rows[1].Name).IsEqualTo("two");
    }

    /// <summary>Forces two optimistic updates against the same starting key.</summary>
    /// <returns>The test task.</returns>
    [Test]
    public async Task ConcurrentUpdates()
    {
        using var barrier = new Barrier(Second);
        var calls = 0;
        var table = new Table<int, int>(static _ => 0);
        _ = await table.InsertAsync([0]);
        int Increment(int row)
        {
            if (Interlocked.Increment(ref calls) <= Second)
            {
                _ = barrier.SignalAndWait(TimeSpan.FromSeconds(BarrierTimeoutSeconds));
            }

            return row + 1;
        }

        Task<long> RunAsync() => Task.Run(async () => await table.UpdateAsync(static _ => true, Increment, CancellationToken.None));
        _ = await Task.WhenAll(RunAsync(), RunAsync());
        await Assert.That(table.Current.Rows[0]).IsEqualTo(Second);
    }

    /// <summary>Forces concurrent writes and deletes to retry their commits.</summary>
    /// <returns>The asynchronous test.</returns>
    [Test]
    public async Task ContendedMutationsRetry()
    {
        using var barrier = new Barrier(Second);
        var calls = 0;
        var table = new Table<int, int>(row =>
        {
            if (Interlocked.Increment(ref calls) <= Second)
            {
                _ = barrier.SignalAndWait(TimeSpan.FromSeconds(BarrierTimeoutSeconds));
            }

            return row;
        });
        await Task.WhenAll(Task.Run(async () => await table.InsertAsync([1])), Task.Run(async () => await table.InsertAsync([Second])));
        await Assert.That(table.Version).IsEqualTo(Second);
        var predicates = 0;
        bool Delete(int row)
        {
            if (Interlocked.Increment(ref predicates) <= Second)
            {
                _ = barrier.SignalAndWait(TimeSpan.FromSeconds(BarrierTimeoutSeconds));
            }

            return row > 0;
        }

        await Task.WhenAll(Task.Run(async () => await table.DeleteAsync(Delete, CancellationToken.None)), Task.Run(async () => await table.DeleteAsync(Delete, CancellationToken.None)));
        await Assert.That(table.Version).IsEqualTo(Third);
    }
}
