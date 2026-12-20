// Copyright (c) 2019-2026 Chris Pulman and contributors. All rights reserved.
// Chris Pulman and contributors licenses this file to you under the MIT license.
// See the LICENSE file in the project root for full license information.

using System.Buffers;

namespace ReactiveDB.Tests;

/// <summary>Verifies ownership when a rental cannot be handed to the consumer.</summary>
public sealed class ArrowExportPoolFailureTests
{
    /// <summary>Cancellation during allocation must release the unpublished buffer immediately.</summary>
    /// <returns>Assertion completion.</returns>
    [Test]
    public async Task ReturnsRentalBeforeReportingCancellation()
    {
        using var cancellation = new CancellationTokenSource();
        using var counting = new ArrowCountingPool();
        using var pool = new CallbackPool(size =>
        {
            var owner = counting.Rent(size);
            cancellation.Cancel();
            return owner;
        });
        await using var batches = ArrowIpc.ExportBatchesAsync(CreateBatch(), 1, int.MaxValue, pool, cancellation.Token).GetAsyncEnumerator();
        await Assert.That(async () => await batches.MoveNextAsync()).Throws<OperationCanceledException>();
        await Assert.That(counting.Rentals).IsEqualTo(1);
        await Assert.That(counting.Releases).IsEqualTo(1);
    }

    /// <summary>A rental failure reaches the consumer without retrying the allocation.</summary>
    /// <returns>Assertion completion.</returns>
    [Test]
    public async Task PropagatesRentalFailure()
    {
        var attempts = 0;
        using var pool = new CallbackPool(_ =>
        {
            attempts++;
            throw new InvalidOperationException("Pool exhausted.");
        });
        await using var batches = ArrowIpc.ExportBatchesAsync(CreateBatch(), 1, int.MaxValue, pool, CancellationToken.None).GetAsyncEnumerator();
        await Assert.That(async () => await batches.MoveNextAsync()).Throws<InvalidOperationException>();
        await Assert.That(attempts).IsEqualTo(1);
    }

    /// <summary>Creates a single integer row to export.</summary>
    /// <returns>A nonempty managed window.</returns>
    private static ArrowManagedBatch CreateBatch() => new([new("value", false, sizeof(int), true, false)], [[1]], 0, 1);

    /// <summary>Invokes a deterministic callback during each allocation.</summary>
    /// <param name="allocate">Rental implementation.</param>
    private sealed class CallbackPool(Func<int, IMemoryOwner<byte>> allocate) : MemoryPool<byte>
    {
        /// <inheritdoc/>
        public override int MaxBufferSize => int.MaxValue;

        /// <inheritdoc/>
        public override IMemoryOwner<byte> Rent(int minBufferSize = -1) => allocate(minBufferSize);

        /// <inheritdoc/>
        protected override void Dispose(bool disposing)
        {
            // The test owns the callback resources.
        }
    }
}
