// Copyright (c) 2019-2026 Chris Pulman and contributors. All rights reserved.
// Chris Pulman and contributors licenses this file to you under the MIT license.
// See the LICENSE file in the project root for full license information.

namespace ReactiveDB.Tests;

/// <summary>Verifies independent lifetimes of exported IPC batch handles.</summary>
public sealed class ArrowExportRetentionTests
{
    /// <summary>Stopping after one batch preserves the lease and all its retained handles until final release.</summary>
    /// <returns>Assertion completion.</returns>
    [Test]
    public async Task RetainedStreamOutlivesEnumeration()
    {
        const int rows = 2;
        const int budget = 4096;
        const byte firstValue = 42;
        byte[] body = [firstValue, 0, 0, 0, 1, 0, 0, 0];
        var header = ArrowFlatBuilder.Batch(rows, [rows, 0], [0, 0, 0, body.Length]);
        await using var input = new MemoryStream(ArrowFlatBuilder.IntStream(false, header, body));
        var source = await ArrowIpc.ReadBatchesAsync(input, CancellationToken.None).SingleAsync();
        using var pool = new ArrowCountingPool();
        var first = await ArrowIpc.ExportBatchesAsync(source, 1, budget, pool, CancellationToken.None).FirstAsync();
        await Assert.That(pool.Rentals).IsEqualTo(1);
        await Assert.That(pool.Outstanding).IsEqualTo(1);
        var retained = first.Retain();
        await Assert.That(retained.Memory.Equals(first.Memory)).IsTrue();
        await AssertReleasedAsync(first);
        await Assert.That(pool.Releases).IsEqualTo(0);
        await Assert.That(retained.RowCount).IsEqualTo(1);
        var last = retained.Retain();
        await AssertReleasedAsync(retained);
        await Assert.That(pool.Outstanding).IsEqualTo(1);
        await using var output = new MemoryStream(last.Memory.ToArray());
        var decoded = await ArrowIpc.ReadBatchesAsync(output, CancellationToken.None).SingleAsync();
        await Assert.That(decoded.Length).IsEqualTo(1);
        await Assert.That(decoded.GetValue(0, 0)).IsEqualTo((int)firstValue);
        await AssertReleasedAsync(last);
        await Assert.That(pool.Releases).IsEqualTo(1);
        await Assert.That(pool.Outstanding).IsEqualTo(0);
        await Assert.That(pool.Cleared).IsTrue();
    }

    /// <summary>Disposing the same handle twice invalidates only that handle.</summary>
    /// <param name="handle">The handle to release.</param>
    /// <returns>Assertion completion.</returns>
    private static async Task AssertReleasedAsync(ArrowExportBatch handle)
    {
        handle.Dispose();
        handle.Dispose();
        await Assert.That(() => handle.Memory).Throws<ObjectDisposedException>();
        await Assert.That(() => handle.Retain()).Throws<ObjectDisposedException>();
    }
}
