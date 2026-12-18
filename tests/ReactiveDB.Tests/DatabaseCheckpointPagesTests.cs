// Copyright (c) 2019-2026 Chris Pulman and contributors. All rights reserved.
// Chris Pulman and contributors licenses this file to you under the MIT license.
// See the LICENSE file in the project root for full license information.

using System.Security.Cryptography;

namespace ReactiveDB.Tests;

/// <summary>Checks bounded checkpoint diagnostic reads.</summary>
public sealed class DatabaseCheckpointPagesTests
{
    /// <summary>Third physical page ordinal.</summary>
    private const int SecondPage = 2;

    /// <summary>Fixture value.</summary>
    private const int Value4000 = 4000;

    /// <summary>Fixture value.</summary>
    private const int Value4032 = 4032;

    /// <summary>Fixture value.</summary>
    private const int Value8032 = 8032;

    /// <summary>Fixture value.</summary>
    private const int Value4096 = 4096;

    /// <summary>Fixture value.</summary>
    private const int Value4104 = 4104;

    /// <summary>Fixture value.</summary>
    private const int Value4108 = 4108;

    /// <summary>Fixture value.</summary>
    private const int Value4112 = 4112;

    /// <summary>Fixture value.</summary>
    private const int Value4116 = 4116;

    /// <summary>Fixture value.</summary>
    private const int Value4124 = 4124;

    /// <summary>Fixture value.</summary>
    private const int Value4200 = 4200;

    /// <summary>Fixture value.</summary>
    private const int Value4064 = 4064;

    /// <summary>Fixture value.</summary>
    private const int Value10000 = 10_000;

    /// <summary>Fixture value.</summary>
    private const int Value12 = 12;

    /// <summary>Fixture value.</summary>
    private const int Value16 = 16;

    /// <summary>Fixture value.</summary>
    private const int Value20 = 20;

    /// <summary>Fixture value.</summary>
    private const int Value28 = 28;

    /// <summary>Fixture value.</summary>
    private const int Value32 = 32;

    /// <summary>Fixture value.</summary>
    private const int Value8 = 8;

    /// <summary>Reads first and later payloads and rejects damaged headers.</summary>
    /// <returns>Completion.</returns>
    [Test]
    public async Task ReadAndValidate()
    {
        var path = Path.Combine(Path.GetTempPath(), Path.GetRandomFileName());
        File.Delete(path);
        try
        {
            var payload = new byte[Value10000];
            RandomNumberGenerator.Fill(payload);
            await CheckpointPages.WriteAsync(path, payload, CancellationToken.None);
            var image = await File.ReadAllBytesAsync(path);
            await using var stream = new FragmentedStream(image);
            await Assert.That((await DatabaseCheckpointPages.ReadAsync(stream, 0, CancellationToken.None)).Span.SequenceEqual(payload.AsSpan(0, Value4000))).IsTrue();
            await Assert.That((await DatabaseCheckpointPages.ReadAsync(stream, 1, CancellationToken.None)).Span.SequenceEqual(payload.AsSpan(Value4000, Value4032))).IsTrue();
            await Assert.That((await DatabaseCheckpointPages.ReadAsync(stream, SecondPage, CancellationToken.None)).Span.SequenceEqual(payload.AsSpan(Value8032))).IsTrue();
            foreach (var offset in new[] { 0, Value8, Value12, Value16, Value20, Value28, Value4096, Value4104, Value4108, Value4112, Value4116, Value4124, Value4200 })
            {
                var damaged = (byte[])image.Clone();
                damaged[offset] ^= 1;
                await using var bad = new MemoryStream(damaged);
                await Assert.ThrowsAsync<InvalidDataException>(async () => _ = await DatabaseCheckpointPages.ReadAsync(bad, 1, CancellationToken.None));
            }

            foreach (var offset in new[] { Value20, Value28, Value4116, Value4124 })
            {
                var damaged = (byte[])image.Clone();
                damaged[offset] ^= 1;
                var start = offset / Value4096 * Value4096;
                _ = SHA256.HashData(damaged.AsSpan(start, Value4064), damaged.AsSpan(start + Value4064, Value32));
                await using var bad = new MemoryStream(damaged);
                await Assert.ThrowsAsync<InvalidDataException>(async () => _ = await DatabaseCheckpointPages.ReadAsync(bad, 1, CancellationToken.None));
            }

            File.Delete(path);
            await CheckpointPages.WriteAsync(path, ReadOnlyMemory<byte>.Empty, CancellationToken.None);
            await using var digestOnly = new MemoryStream(await File.ReadAllBytesAsync(path));
            await Assert.ThrowsAsync<InvalidDataException>(async () => _ = await DatabaseCheckpointPages.ReadAsync(digestOnly, 0, CancellationToken.None));
        }
        finally
        {
            File.Delete(path);
        }
    }

    /// <summary>Rejects invalid arguments, nonpaged sources and cancellation.</summary>
    /// <returns>Completion.</returns>
    [Test]
    public async Task Invalid()
    {
        await Assert.ThrowsAsync<ArgumentNullException>(static async () => _ = await DatabaseCheckpointPages.ReadAsync(null!, 0, CancellationToken.None));
        await using var stream = new MemoryStream(new byte[Value4096]);
        await Assert.ThrowsAsync<ArgumentOutOfRangeException>(async () => _ = await DatabaseCheckpointPages.ReadAsync(stream, -1, CancellationToken.None));
        await Assert.ThrowsAsync<ArgumentOutOfRangeException>(async () => _ = await DatabaseCheckpointPages.ReadAsync(stream, 1, CancellationToken.None));
        await Assert.ThrowsAsync<OperationCanceledException>(async () => _ = await DatabaseCheckpointPages.ReadAsync(stream, 0, new(true)));
        await Assert.ThrowsAsync<InvalidDataException>(async () => _ = await DatabaseCheckpointPages.ReadAsync(stream, 0, CancellationToken.None));
        await using var empty = new MemoryStream();
        await Assert.ThrowsAsync<InvalidDataException>(async () => _ = await DatabaseCheckpointPages.ReadAsync(empty, 0, CancellationToken.None));
        await using var shortStream = new MemoryStream(new byte[1]);
        await Assert.ThrowsAsync<InvalidDataException>(async () => _ = await DatabaseCheckpointPages.ReadAsync(shortStream, 0, CancellationToken.None));
        await using var nonseekable = new System.IO.Compression.GZipStream(stream, System.IO.Compression.CompressionMode.Decompress, leaveOpen: true);
        await Assert.ThrowsAsync<ArgumentException>(async () => _ = await DatabaseCheckpointPages.ReadAsync(nonseekable, 0, CancellationToken.None));
        var disposed = new MemoryStream();
        await disposed.DisposeAsync();
        await Assert.ThrowsAsync<ArgumentException>(async () => _ = await DatabaseCheckpointPages.ReadAsync(disposed, 0, CancellationToken.None));
    }

    /// <summary>Bounds allocations independently of the declared image size.</summary>
    /// <returns>Completion.</returns>
    [Test]
    public async Task BoundedAllocation()
    {
        const int pageSize = 4096;
        const int capacity = 4032;
        const int countOffset = 16;
        const int totalOffset = 20;
        const int lengthOffset = 28;
        const int versionOffset = 8;
        const int signedSize = 4064;
        const int frameCount = 100_000;
        const int allocationLimit = 16_384;
        var page = new byte[pageSize];
        "RDBPAGE1"u8.CopyTo(page);
        System.Buffers.Binary.BinaryPrimitives.WriteInt32LittleEndian(page.AsSpan(versionOffset), 1);
        System.Buffers.Binary.BinaryPrimitives.WriteInt32LittleEndian(page.AsSpan(countOffset), frameCount);
        System.Buffers.Binary.BinaryPrimitives.WriteInt64LittleEndian(page.AsSpan(totalOffset), (long)frameCount * capacity);
        System.Buffers.Binary.BinaryPrimitives.WriteInt32LittleEndian(page.AsSpan(lengthOffset), capacity);
        _ = SHA256.HashData(page.AsSpan(0, signedSize), page.AsSpan(signedSize));
        await using var stream = new DeclaredLengthStream(page, (long)frameCount * pageSize);

        // Warm cryptography and stream paths before measuring steady-state allocation.
        var warmup = DatabaseCheckpointPages.ReadAsync(stream, 0, CancellationToken.None);
        await Assert.That(warmup.IsCompletedSuccessfully).IsTrue();
        await Assert.That((await warmup).Length).IsEqualTo(capacity - SHA256.HashSizeInBytes);
        var before = GC.GetAllocatedBytesForCurrentThread();
        var operation = DatabaseCheckpointPages.ReadAsync(stream, 0, CancellationToken.None);
        var completedSynchronously = operation.IsCompletedSuccessfully;
        var allocated = GC.GetAllocatedBytesForCurrentThread() - before;
        await Assert.That(completedSynchronously).IsTrue();
        await Assert.That((await operation).Length).IsEqualTo(capacity - SHA256.HashSizeInBytes);
        await Assert.That(allocated).IsLessThan(allocationLimit);
    }

    /// <summary>Exposes a large physical length without allocating the full image.</summary>
    /// <param name="bytes">First frame.</param>
    /// <param name="declaredLength">Physical image length.</param>
    private sealed class DeclaredLengthStream(byte[] bytes, long declaredLength) : MemoryStream(bytes)
    {
        /// <summary>Gets the physical image length.</summary>
        public override long Length => declaredLength;
    }

    /// <summary>Exposes fragmented asynchronous reads.</summary>
    /// <param name="bytes">Image bytes.</param>
    private sealed class FragmentedStream(byte[] bytes) : MemoryStream(bytes)
    {
        /// <summary>Reads at most seven bytes per operation.</summary>
        /// <param name="buffer">Destination.</param>
        /// <param name="cancellationToken">Cancellation token.</param>
        /// <returns>Read byte count.</returns>
        public override ValueTask<int> ReadAsync(Memory<byte> buffer, CancellationToken cancellationToken = default)
        {
            const int fragmentSize = 7;
            return base.ReadAsync(buffer[..Math.Min(fragmentSize, buffer.Length)], cancellationToken);
        }
    }
}
