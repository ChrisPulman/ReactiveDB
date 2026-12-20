// Copyright (c) 2019-2026 Chris Pulman and contributors. All rights reserved.
// Chris Pulman and contributors licenses this file to you under the MIT license.
// See the LICENSE file in the project root for full license information.

using System.Buffers;

namespace ReactiveDB.Tests;

/// <summary>Checks the distinction between an IPC stream length and its backing rental.</summary>
public sealed class ArrowExportPoolLimitTests
{
    /// <summary>Exposes only the encoded stream when a pool returns a larger bucket.</summary>
    /// <returns>Assertion completion.</returns>
    [Test]
    public async Task ExcludesRentalSlack()
    {
        var batch = CreateBatch();
        await using var reference = new MemoryStream();
        await ArrowIpc.WriteStreamAsync(batch, reference, CancellationToken.None);
        var expected = reference.ToArray();
        using var pool = new BucketPool(expected.Length + 1);
        await using var iterator = ArrowIpc.ExportBatchesAsync(batch, 1, expected.Length, pool, CancellationToken.None).GetAsyncEnumerator();
        await Assert.That(await iterator.MoveNextAsync()).IsTrue();
        using var lease = iterator.Current;
        await Assert.That(pool.Rentals).IsEqualTo(1);
        await Assert.That(lease.Memory.Length).IsEqualTo(expected.Length);
        await Assert.That(lease.Memory.Span.SequenceEqual(expected)).IsTrue();
    }

    /// <summary>Rejects an indivisible row before requesting an impossible rental.</summary>
    /// <returns>Assertion completion.</returns>
    [Test]
    public async Task RejectsRowBeyondPoolLimitBeforeRent()
    {
        var batch = CreateBatch();
        await using var reference = new MemoryStream();
        await ArrowIpc.WriteStreamAsync(batch, reference, CancellationToken.None);
        var length = checked((int)reference.Length);
        using var pool = new BucketPool(length - 1);
        await using var iterator = ArrowIpc.ExportBatchesAsync(batch, 1, length, pool, CancellationToken.None).GetAsyncEnumerator();
        await Assert.That(async () => await iterator.MoveNextAsync()).Throws<InvalidDataException>();
        await Assert.That(pool.Rentals).IsEqualTo(0);
    }

    /// <summary>Creates one non-null integer row.</summary>
    /// <returns>The managed source batch.</returns>
    private static ArrowManagedBatch CreateBatch() => new([new("id", false, sizeof(int), true, false)], [[1]], 0, 1);

    /// <summary>Issues sentinel-filled rentals of at least the configured bucket size.</summary>
    /// <param name="capacity">Largest supported request.</param>
    private sealed class BucketPool(int capacity) : MemoryPool<byte>
    {
        /// <inheritdoc/>
        public override int MaxBufferSize => capacity;

        /// <summary>Gets the number of rental attempts.</summary>
        internal int Rentals { get; private set; }

        /// <inheritdoc/>
        public override IMemoryOwner<byte> Rent(int minBufferSize = -1)
        {
            Rentals++;
            ArgumentOutOfRangeException.ThrowIfGreaterThan(minBufferSize, MaxBufferSize);
            var owner = MemoryPool<byte>.Shared.Rent(MaxBufferSize);
            owner.Memory.Span.Fill(byte.MaxValue);
            return owner;
        }

        /// <inheritdoc/>
        protected override void Dispose(bool disposing)
        {
            // Each owner returns its own storage to the shared pool.
        }
    }
}
