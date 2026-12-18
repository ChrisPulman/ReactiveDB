// Copyright (c) 2019-2026 Chris Pulman and contributors. All rights reserved.
// Chris Pulman and contributors licenses this file to you under the MIT license.
// See the LICENSE file in the project root for full license information.

namespace ReactiveDB.Tests;

/// <summary>Exercises execution service lifetime and asynchronous cleanup races.</summary>
public sealed class AsyncServiceLeaseManagerTests
{
    /// <summary>Readers survive retirement and final cleanup is shared.</summary>
    /// <returns>The test task.</returns>
    [Test]
    public async Task RetirementWaitsForReaders()
    {
        var count = 0;
        var service = new object();
        var cleanup = new TaskCompletionSource(TaskCreationOptions.RunContinuationsAsynchronously);
        var owner = new AsyncServiceLeaseManager<object>(service, async _ =>
        {
            _ = Interlocked.Increment(ref count);
            await cleanup.Task;
        });
        var first = owner.Acquire();
        var last = owner.Acquire();
        var retired = owner.DisposeAsync().AsTask();
        await Assert.That(retired.IsCompleted).IsFalse();
        await Assert.That(first.Service).IsSameReferenceAs(service);
        await Assert.That(() => owner.Acquire()).Throws<ObjectDisposedException>();
        await first.DisposeAsync();
        await first.DisposeAsync();
        await Assert.That(count).IsEqualTo(0);
        var release = last.DisposeAsync().AsTask();
        var duplicate = last.DisposeAsync().AsTask();
        await Assert.That(count).IsEqualTo(1);
        await Assert.That(release.IsCompleted).IsFalse();
        cleanup.SetResult();
        await Task.WhenAll(retired, release, duplicate, owner.DisposeAsync().AsTask());
        await Assert.That(count).IsEqualTo(1);
    }

    /// <summary>Released readers can reacquire a live service before final retirement.</summary>
    /// <returns>The test task.</returns>
    [Test]
    public async Task ReleaseBeforeRetirementAllowsReacquisition()
    {
        var count = 0;
        var service = new object();
        var owner = new AsyncServiceLeaseManager<object>(service, _ =>
        {
            count++;
            return ValueTask.CompletedTask;
        });

        var initial = owner.Acquire();
        await initial.DisposeAsync();
        await Assert.That(count).IsEqualTo(0);

        var first = owner.Acquire();
        var last = owner.Acquire();
        await Assert.That(first.Service).IsSameReferenceAs(service);
        var retirement = owner.DisposeAsync().AsTask();
        await Assert.That(retirement.IsCompleted).IsFalse();
        await first.DisposeAsync();
        await Assert.That(count).IsEqualTo(0);
        await Assert.That(retirement.IsCompleted).IsFalse();
        await last.DisposeAsync();
        await retirement;
        await Assert.That(count).IsEqualTo(1);
    }

    /// <summary>Cleanup failure remains separate from successful reader execution.</summary>
    /// <returns>The test task.</returns>
    [Test]
    public async Task CleanupFailureIsObservable()
    {
        var failure = new InvalidOperationException("cleanup failed");
        var owner = new AsyncServiceLeaseManager<object>(new object(), _ => ValueTask.FromException(failure));
        var lease = owner.Acquire();
        var retirement = owner.DisposeAsync().AsTask();
        await Assert.That(async () => await lease.DisposeAsync()).Throws<InvalidOperationException>();
        await Assert.That(async () => await retirement).Throws<InvalidOperationException>();
        await Assert.That(async () => await owner.DisposeAsync()).Throws<InvalidOperationException>();
    }

    /// <summary>Empty retirement destroys immediately and constructor inputs are checked.</summary>
    /// <returns>The test task.</returns>
    [Test]
    public async Task EmptyRetirementAndArguments()
    {
        await Assert.That(static () => new AsyncServiceLeaseManager<object>(null!, static _ => ValueTask.CompletedTask)).Throws<ArgumentNullException>();
        await Assert.That(static () => new AsyncServiceLeaseManager<object>(new object(), null!)).Throws<ArgumentNullException>();
        var count = 0;
        var owner = new AsyncServiceLeaseManager<object>(new object(), _ =>
        {
            count++;
            return ValueTask.CompletedTask;
        });
        await owner.DisposeAsync();
        await owner.DisposeAsync();
        await Assert.That(count).IsEqualTo(1);
    }

    /// <summary>Concurrent acquisitions, retirement, and duplicate releases destroy once.</summary>
    /// <returns>The test task.</returns>
    [Test]
    public async Task ConcurrentRetirement()
    {
        const int iterations = 100;
        const int readers = 16;
        for (var iteration = 0; iteration < iterations; iteration++)
        {
            var count = 0;
            var owner = new AsyncServiceLeaseManager<object>(new object(), async _ =>
            {
                await Task.Yield();
                _ = Interlocked.Increment(ref count);
            });
            var leases = new AsyncServiceLeaseManager<object>.Lease[readers];
            for (var index = 0; index < readers; index++)
            {
                leases[index] = owner.Acquire();
            }

            var retire = Task.Run(async () => await owner.DisposeAsync());
            var releases = new Task[readers];
            for (var index = 0; index < readers; index++)
            {
                var lease = leases[index];
                releases[index] = Task.Run(async () =>
                {
                    await lease.DisposeAsync();
                    await lease.DisposeAsync();
                });
            }

            await Task.WhenAll(releases);
            await retire;
            await Assert.That(count).IsEqualTo(1);
        }
    }

    /// <summary>A suspended enumeration retains the service through retirement.</summary>
    /// <returns>The test task.</returns>
    [Test]
    public async Task EnumerationOwnsReader()
    {
        var destroyed = false;
        var owner = new AsyncServiceLeaseManager<object>(new object(), _ =>
        {
            destroyed = true;
            return ValueTask.CompletedTask;
        });
        await using var enumerator = Enumerate(owner).GetAsyncEnumerator();
        await Assert.That(await enumerator.MoveNextAsync()).IsTrue();
        var retirement = owner.DisposeAsync().AsTask();
        await Assert.That(destroyed).IsFalse();
        await Assert.That(await enumerator.MoveNextAsync()).IsTrue();
        await enumerator.DisposeAsync();
        await retirement;
        await Assert.That(destroyed).IsTrue();
    }

    /// <summary>Yields from a service while retaining its execution lease.</summary>
    /// <param name="owner">The service owner.</param>
    /// <returns>The service sequence.</returns>
    private static async IAsyncEnumerable<object> Enumerate(AsyncServiceLeaseManager<object> owner)
    {
        await using var lease = owner.Acquire();
        yield return lease.Service;
        await Task.Yield();
        yield return lease.Service;
    }
}
