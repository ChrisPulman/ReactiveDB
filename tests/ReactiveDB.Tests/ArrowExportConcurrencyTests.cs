// Copyright (c) 2019-2026 Chris Pulman and contributors. All rights reserved.
// Chris Pulman and contributors licenses this file to you under the MIT license.
// See the LICENSE file in the project root for full license information.

namespace ReactiveDB.Tests;

/// <summary>Checks owner accounting when multiple consumers retain one Arrow export.</summary>
public sealed class ArrowExportConcurrencyTests
{
    /// <summary>Number of simultaneous consumers in addition to the original lease.</summary>
    private const int Consumers = 2;

    /// <summary>Maximum encoded bytes for a single integer row.</summary>
    private const int ByteLimit = 4096;

    /// <summary>Retains and releases sibling leases together while the original holds the buffer.</summary>
    /// <returns>Completion of both consumers and the ownership checks.</returns>
    [Test]
    public async Task KeepsOriginalAliveAcrossConcurrentConsumers()
    {
        using var pool = new ArrowCountingPool();
        var batch = new ArrowManagedBatch([new("id", false, sizeof(int), true, false)], [[1]], 0, 1);
        await using var exports = ArrowIpc.ExportBatchesAsync(batch, 1, ByteLimit, pool, CancellationToken.None).GetAsyncEnumerator();
        await Assert.That(await exports.MoveNextAsync()).IsTrue();
        using (var original = exports.Current)
        {
            using var barrier = new Barrier(Consumers);
            var memory = original.Memory;
            bool Consume()
            {
                barrier.SignalAndWait();
                ArrowExportBatch retained;
                try
                {
                    retained = original.Retain();
                }
                finally
                {
                    barrier.SignalAndWait();
                }

                using (retained)
                {
                    return retained.Memory.Equals(memory);
                }
            }

            var shared = await Task.WhenAll(Task.Run(Consume), Task.Run(Consume));
            await Assert.That(shared[0]).IsTrue();
            await Assert.That(shared[1]).IsTrue();
            await Assert.That(original.Memory.Equals(memory)).IsTrue();
            await Assert.That(pool.Rentals).IsEqualTo(1);
            await Assert.That(pool.Releases).IsEqualTo(0);
        }

        await Assert.That(pool.Releases).IsEqualTo(1);
        await Assert.That(pool.Outstanding).IsEqualTo(0);
    }
}
