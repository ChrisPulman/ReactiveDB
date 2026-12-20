// Copyright (c) 2019-2026 Chris Pulman and contributors. All rights reserved.
// Chris Pulman and contributors licenses this file to you under the MIT license.
// See the LICENSE file in the project root for full license information.

namespace ReactiveDB.Tests;

/// <summary>Checks leased IPC export under consumer backpressure.</summary>
public sealed class ArrowExportBackpressureTests
{
    /// <summary>The next row waits until the final consumer returns the preceding buffer.</summary>
    /// <returns>Assertion completion.</returns>
    [Test]
    public async Task WaitsForLastRetainedHandle()
    {
        const int rows = 2;
        const int budget = 4096;
        var batch = new ArrowManagedBatch([new("id", false, sizeof(int), true, false)], [[0, 1]], 0, rows);
        using var pool = new ArrowCountingPool();
        using var deadline = new CancellationTokenSource(TimeSpan.FromMinutes(1));
        await using var batches = ArrowIpc.ExportBatchesAsync(batch, 1, budget, pool, deadline.Token).GetAsyncEnumerator();
        await Assert.That(await batches.MoveNextAsync()).IsTrue();
        var first = batches.Current;
        Task<bool> pending;
        using (var retained = first.Retain())
        {
            first.Dispose();
            pending = batches.MoveNextAsync().AsTask();
            await Assert.That(pending.IsCompleted).IsFalse();
            await Assert.That(pool.Rentals).IsEqualTo(1);
            await Assert.That(pool.Outstanding).IsEqualTo(1);
            await Assert.That(pool.Releases).IsEqualTo(0);
            await Assert.That(retained.Memory.Length).IsGreaterThan(0);
        }

        await Assert.That(await pending.WaitAsync(deadline.Token)).IsTrue();
        using (var second = batches.Current)
        {
            await Assert.That(second.RowCount).IsEqualTo(1);
            await Assert.That(pool.Rentals).IsEqualTo(rows);
            await Assert.That(pool.Releases).IsEqualTo(1);
            await Assert.That(pool.Outstanding).IsEqualTo(1);
            await Assert.That(pool.PeakBytes).IsLessThanOrEqualTo(budget);
        }

        await Assert.That(await batches.MoveNextAsync()).IsFalse();
        await Assert.That(pool.Releases).IsEqualTo(rows);
        await Assert.That(pool.Outstanding).IsEqualTo(0);
    }
}
