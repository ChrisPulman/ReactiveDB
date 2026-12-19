// Copyright (c) 2019-2026 Chris Pulman and contributors. All rights reserved.
// Chris Pulman and contributors licenses this file to you under the MIT license.
// See the LICENSE file in the project root for full license information.

namespace ReactiveDB.Tests;

/// <summary>Exercises typed cache identity, bounds, cancellation and concurrency.</summary>
public sealed class LocalTableCacheTests
{
    /// <summary>Test boundary value 2.</summary>
    private const int Second = 2;

    /// <summary>Test boundary value 3.</summary>
    private const int Third = 3;

    /// <summary>Test boundary value 4.</summary>
    private const int Fourth = 4;

    /// <summary>Test boundary value 5.</summary>
    private const int Fifth = 5;

    /// <summary>Test boundary value 6.</summary>
    private const int Sixth = 6;

    /// <summary>Test boundary value 7.</summary>
    private const int Seventh = 7;

    /// <summary>Test boundary value 8.</summary>
    private const int Eighth = 8;

    /// <summary>Test boundary value 16.</summary>
    private const int ReaderCount = 16;

    /// <summary>Test boundary value 4096.</summary>
    private const int LargeRowCount = 4096;

    /// <summary>Shared schema used with independent databases.</summary>
    private static readonly TableDefinition<int, int> Definition = new("cached", static row => row);

    /// <summary>Checks publication freshness, pinned reads and detached table writes.</summary>
    /// <returns>The test task.</returns>
    [Test]
    public async Task WritesAndHistoricalSnapshotsRemainCoherent()
    {
        var database = await CreateAsync(1);
        var snapshot = database.Current;
        var cache = database.WithLocalCache(Definition);
        var first = await cache.ReadAllAsync();
        await Assert.That((await cache.ReadAllAsync()).Equals(first)).IsTrue();
        var stream = cache.ReadAsync();
        _ = await database.WriteAsync(
            static async (transaction, token) =>
        {
            _ = await transaction.Open(Definition).InsertAsync([Second], token);
        },
            CancellationToken.None);
        await Assert.That((await cache.ReadAllAsync()).Length).IsEqualTo(Second);
        await Assert.That((await cache.ReadAllAsync(snapshot)).Equals(first)).IsTrue();
        var seen = 0;
        await foreach (var row in stream)
        {
            await Assert.That(row).IsEqualTo(1);
            seen++;
        }

        await Assert.That(seen).IsEqualTo(1);
        var pinned = snapshot.WithLocalCache(Definition);
        _ = await snapshot.Open(Definition).InsertAsync([Third]);
        await Assert.That((await pinned.ReadAllAsync()).Length).IsEqualTo(1);
        var other = await CreateAsync(Fourth);
        await Assert.That(other.Current.Version).IsEqualTo(snapshot.Version);
        await Assert.That((await cache.ReadAllAsync(other.Current))[0]).IsEqualTo(Fourth);
        await Assert.That((await cache.ReadAllAsync()).Length).IsEqualTo(Second);
        cache.Clear();
        await Assert.That((await cache.ReadAllAsync(snapshot)).Equals(first)).IsFalse();
    }

    /// <summary>Checks version-count and total-row bounds with LRU promotion.</summary>
    /// <returns>The test task.</returns>
    [Test]
    public async Task EvictionRespectsBothBoundsAndOversizedBypass()
    {
        var one = (await CreateAsync(1)).Current;
        var two = (await CreateAsync(Second)).Current;
        var three = (await CreateAsync(Third)).Current;
        var cache = one.WithLocalCache(Definition, maxSnapshots: Second, maxRows: Second);
        var first = await cache.ReadAllAsync();
        var second = await cache.ReadAllAsync(two);
        await Assert.That((await cache.ReadAllAsync(one)).Equals(first)).IsTrue();
        _ = await cache.ReadAllAsync(three);
        await Assert.That((await cache.ReadAllAsync(one)).Equals(first)).IsTrue();
        await Assert.That((await cache.ReadAllAsync(two)).Equals(second)).IsFalse();
        var larger = (await CreateAsync(Fourth, Fifth)).Current;
        _ = await cache.ReadAllAsync(larger);
        await Assert.That((await cache.ReadAllAsync(one)).Equals(first)).IsFalse();
        var oversized = (await CreateAsync(Sixth, Seventh, Eighth)).Current;
        var bypass = oversized.WithLocalCache(Definition, maxRows: Second);
        var result = await bypass.ReadAllAsync();
        await Assert.That((await bypass.ReadAllAsync()).Equals(result)).IsFalse();
        var count = 0;
        await foreach (var row in bypass.ReadAsync())
        {
            await Assert.That(row).IsGreaterThan(Fifth);
            count++;
        }

        await Assert.That(count).IsEqualTo(Third);
        var empty = (await CreateAsync()).Current.WithLocalCache(Definition);
        await Assert.That((await empty.ReadAllAsync()).IsEmpty).IsTrue();
        await Assert.That((await empty.ReadAllAsync()).IsEmpty).IsTrue();
    }

    /// <summary>Checks shared hits after simultaneous large misses and streaming yield boundaries.</summary>
    /// <returns>The test task.</returns>
    [Test]
    public async Task ConcurrentReadersSharePublishedArrays()
    {
        const int size = LargeRowCount;
        var input = new int[size];
        for (var i = 0; i < input.Length; i++)
        {
            input[i] = i;
        }

        var database = await CreateAsync(input);
        var cache = database.WithLocalCache(Definition);
        var reads = new Task<System.Collections.Immutable.ImmutableArray<int>>[ReaderCount];
        for (var i = 0; i < reads.Length; i++)
        {
            reads[i] = cache.ReadAllAsync().AsTask();
        }

        var results = await Task.WhenAll(reads);
        var index = database.Current.Open(Definition).Current.Rows;
        var late = System.Collections.Immutable.ImmutableArray.CreateRange(input);
        var winner = cache.Publish(index, late, CancellationToken.None);
        await Assert.That(winner.Equals(results[0])).IsTrue();
        await Assert.That(winner.Equals(late)).IsFalse();
        foreach (var result in results)
        {
            await Assert.That(result.Length).IsEqualTo(size);
            await Assert.That(result.Equals(results[0])).IsTrue();
        }

        var count = 0;
        await foreach (var row in cache.ReadAsync())
        {
            await Assert.That(row).IsGreaterThanOrEqualTo(0);
            count++;
        }

        await Assert.That(count).IsEqualTo(size);
        using var method = new CancellationTokenSource();
        using var enumeration = new CancellationTokenSource();
        var combinedCount = 0;
        await foreach (var row in cache.ReadAsync(method.Token).WithCancellation(enumeration.Token))
        {
            await Assert.That(row).IsGreaterThanOrEqualTo(0);
            combinedCount++;
        }

        await Assert.That(combinedCount).IsEqualTo(size);
        await using var abandoned = cache.ReadAsync().GetAsyncEnumerator();
        await Assert.That(await abandoned.MoveNextAsync()).IsTrue();
    }

    /// <summary>Checks cancellation before cold and hot reads and during enumeration.</summary>
    /// <returns>The test task.</returns>
    [Test]
    public async Task CancellationAndValidation()
    {
        var database = await CreateAsync(1, Second);
        var cache = database.WithLocalCache(Definition);
        using var cancelled = new CancellationTokenSource();
        await cancelled.CancelAsync();
        await Assert.ThrowsAsync<OperationCanceledException>(() => cache.ReadAllAsync(cancelled.Token).AsTask());
        _ = await cache.ReadAllAsync();
        await Assert.ThrowsAsync<OperationCanceledException>(() => cache.ReadAllAsync(cancelled.Token).AsTask());
        await using var cold = cache.ReadAsync().GetAsyncEnumerator(cancelled.Token);
        await Assert.ThrowsAsync<OperationCanceledException>(() => cold.MoveNextAsync().AsTask());
        await using var methodCancelled = cache.ReadAsync(cancelled.Token).GetAsyncEnumerator();
        await Assert.ThrowsAsync<OperationCanceledException>(() => methodCancelled.MoveNextAsync().AsTask());
        using var method = new CancellationTokenSource();
        using var enumeration = new CancellationTokenSource();
        await using var cursor = cache.ReadAsync(method.Token).GetAsyncEnumerator(enumeration.Token);
        await Assert.That(await cursor.MoveNextAsync()).IsTrue();
        await enumeration.CancelAsync();
        await Assert.ThrowsAsync<OperationCanceledException>(() => cursor.MoveNextAsync().AsTask());
        await Assert.ThrowsAsync<ArgumentNullException>(() => cache.ReadAllAsync(null!).AsTask());
        await Assert.ThrowsAsync<ArgumentNullException>(static () =>
        {
            _ = ((Database)null!).WithLocalCache(Definition);
            return Task.CompletedTask;
        });
        await Assert.ThrowsAsync<ArgumentNullException>(static () =>
        {
            _ = ((DatabaseSnapshot)null!).WithLocalCache(Definition);
            return Task.CompletedTask;
        });
        await Assert.ThrowsAsync<ArgumentNullException>(() =>
        {
            _ = database.WithLocalCache<int, int>(null!);
            return Task.CompletedTask;
        });
        await Assert.ThrowsAsync<ArgumentOutOfRangeException>(() =>
        {
            _ = database.WithLocalCache(Definition, maxSnapshots: 0, maxRows: Second);
            return Task.CompletedTask;
        });
        await Assert.ThrowsAsync<ArgumentOutOfRangeException>(() =>
        {
            _ = database.WithLocalCache(Definition, maxRows: 0);
            return Task.CompletedTask;
        });
        await Assert.ThrowsAsync<KeyNotFoundException>(static () => new Database().WithLocalCache(Definition).ReadAllAsync().AsTask());
        await Assert.ThrowsAsync<InvalidCastException>(() => database.WithLocalCache(new TableDefinition<int, string>(Definition.Name, static row => row.Length)).ReadAllAsync().AsTask());
    }

    /// <summary>Checks unrelated commits, rollback and table replacement.</summary>
    /// <returns>The test task.</returns>
    [Test]
    public async Task CatalogChangesUseOnlyCommittedIndexes()
    {
        var database = await CreateAsync(1);
        var cache = database.WithLocalCache(Definition);
        var original = await cache.ReadAllAsync();
        _ = await database.WriteAsync(
            static (transaction, token) =>
        {
            token.ThrowIfCancellationRequested();
            _ = transaction.Create(new TableDefinition<int, int>("unrelated", static row => row));
            return ValueTask.CompletedTask;
        },
            CancellationToken.None);
        await Assert.That((await cache.ReadAllAsync()).Equals(original)).IsTrue();
        await Assert.ThrowsAsync<InvalidOperationException>(() => database.WriteAsync(
            static async (transaction, token) =>
        {
            _ = await transaction.Open(Definition).InsertAsync([Second], token);
            throw new InvalidOperationException("Abort staged changes.");
        },
            CancellationToken.None).AsTask());
        await Assert.That((await cache.ReadAllAsync()).Equals(original)).IsTrue();
        _ = await database.WriteAsync(
            static (transaction, token) =>
        {
            token.ThrowIfCancellationRequested();
            transaction.Drop(Definition.Name);
            _ = transaction.Create(Definition);
            return ValueTask.CompletedTask;
        },
            CancellationToken.None);
        await Assert.That((await cache.ReadAllAsync()).IsEmpty).IsTrue();
        await using var empty = cache.ReadAsync().GetAsyncEnumerator();
        await Assert.That(await empty.MoveNextAsync()).IsFalse();
        var bypass = (await CreateAsync(1, Second)).Current.WithLocalCache(Definition, maxRows: 1);
        await using (var abandoned = bypass.ReadAsync().GetAsyncEnumerator())
        {
            await Assert.That(await abandoned.MoveNextAsync()).IsTrue();
        }

        using var cancel = new CancellationTokenSource();
        await using var cursor = bypass.ReadAsync().GetAsyncEnumerator(cancel.Token);
        await Assert.That(await cursor.MoveNextAsync()).IsTrue();
        await cancel.CancelAsync();
        await Assert.ThrowsAsync<OperationCanceledException>(() => cursor.MoveNextAsync().AsTask());
    }

    /// <summary>Builds one committed immutable table.</summary>
    /// <param name="rows">Initial rows.</param>
    /// <returns>A database.</returns>
    private static async Task<Database> CreateAsync(params int[] rows)
    {
        var database = new Database();
        _ = await database.WriteAsync(
            async (transaction, token) =>
        {
            _ = await transaction.Create(Definition).InsertAsync(rows, token);
        },
            CancellationToken.None);
        return database;
    }
}
