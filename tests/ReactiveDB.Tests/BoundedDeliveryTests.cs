// Copyright (c) 2019-2026 Chris Pulman and contributors. All rights reserved.
// Chris Pulman and contributors licenses this file to you under the MIT license.
// See the LICENSE file in the project root for full license information.

using ReactiveUI.Primitives;

namespace ReactiveDB.Tests;

/// <summary>Checks notification backlog independently of commit burst size.</summary>
public sealed class BoundedDeliveryTests
{
    /// <summary>A suspended observer consumes one current snapshot after each burst.</summary>
    /// <returns>Completion.</returns>
    [Test]
    public async Task BurstCoalescing()
    {
        var database = new Database();
        _ = await database.ExecuteSqlAsync("CREATE TABLE item AS SELECT 0 AS n", CancellationToken.None);
        using var deadline = new CancellationTokenSource(TimeSpan.FromMinutes(1));
        await using var watch = database.WatchAsync(deadline.Token).GetAsyncEnumerator();
        await Assert.That(await watch.MoveNextAsync()).IsTrue();
        const int maximum = 1024;
        const int growth = 2;
        for (var burst = 1; burst <= maximum; burst *= growth)
        {
            for (var index = 0; index < burst; index++)
            {
                _ = await database.ExecuteSqlAsync("UPDATE item SET n = n + 1", deadline.Token);
            }

            await Assert.That(await watch.MoveNextAsync()).IsTrue();
            await Assert.That(watch.Current.Version).IsEqualTo(database.Current.Version);
            var pending = watch.MoveNextAsync().AsTask();
            await Assert.That(pending.IsCompleted).IsFalse();
            _ = await database.ExecuteSqlAsync("UPDATE item SET n = n + 1", deadline.Token);
            await Assert.That(await pending.WaitAsync(deadline.Token)).IsTrue();
            await Assert.That(watch.Current.Version).IsEqualTo(database.Current.Version);
        }
    }

    /// <summary>Each subscription executes once and failures leave the other subscriber committed.</summary>
    /// <param name="returning">Use projected mutation results.</param>
    /// <returns>Completion.</returns>
    [Test]
    [Arguments(true)]
    [Arguments(false)]
    public async Task OverlappingCommands(bool returning)
    {
        var database = new Database();
        _ = await database.ExecuteSqlAsync("CREATE TABLE item (id INTEGER PRIMARY KEY)", CancellationToken.None);
        using var deadline = new CancellationTokenSource(TimeSpan.FromMinutes(1));
        var executor = new PairedExecutor(database, deadline.Token);
        if (returning)
        {
            var signal = executor.ExecuteReturningSignal("INSERT INTO item VALUES (1) RETURNING id");
            var first = signal.CollectArrayAsync();
            var second = signal.CollectArrayAsync();
            await CheckAsync(first, second, deadline.Token);
        }
        else
        {
            var signal = executor.ExecuteSqlSignal("INSERT INTO item VALUES (1)");
            var first = signal.CollectArrayAsync();
            var second = signal.CollectArrayAsync();
            await CheckAsync(first, second, deadline.Token);
        }

        var rows = await database.Current.QuerySql("SELECT id FROM item", deadline.Token).ToArrayAsync();
        await Assert.That(rows.Length).IsEqualTo(1);
        await Assert.That(rows[0]["id"]).IsEqualTo(1);
    }

    /// <summary>Accepts one committed command and one failed duplicate command.</summary>
    /// <typeparam name="T">Result element.</typeparam>
    /// <param name="first">First command.</param>
    /// <param name="second">Second command.</param>
    /// <param name="token">Deadline.</param>
    /// <returns>Completion.</returns>
    private static async Task CheckAsync<T>(Task<T[]> first, Task<T[]> second, CancellationToken token)
    {
        var successes = 0;
        foreach (var task in new[] { first, second })
        {
            try
            {
                await Assert.That((await task.WaitAsync(token)).Length).IsEqualTo(1);
                successes++;
            }
            catch (InvalidOperationException)
            {
                await Assert.That(task.IsFaulted).IsTrue();
            }
        }

        await Assert.That(successes).IsEqualTo(1);
    }

    /// <summary>Holds the first command until the second subscription enters its executor.</summary>
    /// <param name="database">Backing database.</param>
    /// <param name="deadline">Deadline for the pair.</param>
    private sealed class PairedExecutor(Database database, CancellationToken deadline) : ISqlReturningExecutor
    {
        /// <summary>Releases both subscriptions on the second arrival.</summary>
        private readonly TaskCompletionSource _ready = new(TaskCreationOptions.RunContinuationsAsynchronously);

        /// <summary>Counts entries across subscriptions.</summary>
        private int _entries;

        /// <inheritdoc/>
        public async ValueTask<long> ExecuteSqlAsync(string sql, CancellationToken cancellationToken)
        {
            await WaitForPairAsync();
            return await database.ExecuteSqlAsync(sql, cancellationToken);
        }

        /// <inheritdoc/>
        public async ValueTask<IReadOnlyList<IReadOnlyDictionary<string, object?>>> ExecuteReturningAsync(string sql, CancellationToken cancellationToken)
        {
            await WaitForPairAsync();
            return await database.ExecuteReturningAsync(sql, cancellationToken);
        }

        /// <summary>Waits until both commands have started.</summary>
        /// <returns>Completion of the rendezvous.</returns>
        private Task WaitForPairAsync()
        {
            const int pairSize = 2;
            if (Interlocked.Increment(ref _entries) == pairSize)
            {
                _ready.SetResult();
            }

            return _ready.Task.WaitAsync(deadline);
        }
    }
}
