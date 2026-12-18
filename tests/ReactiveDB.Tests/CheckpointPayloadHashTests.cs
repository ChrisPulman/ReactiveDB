// Copyright (c) 2019-2026 Chris Pulman and contributors. All rights reserved.
// Chris Pulman and contributors licenses this file to you under the MIT license.
// See the LICENSE file in the project root for full license information.

using System.Buffers;
using System.Security.Cryptography;

namespace ReactiveDB.Tests;

/// <summary>Checks cooperative whole-image authentication.</summary>
public sealed class CheckpointPayloadHashTests
{
    /// <summary>Exercises a payload spanning multiple hash batches.</summary>
    /// <returns>Assertion completion.</returns>
    [Test]
    public async Task LargeImageRetainsDigestAndRoundTrips()
    {
        const int length = 131_073;
        var payload = new byte[length];
        Array.Fill(payload, byte.MaxValue);
        var directory = Directory.CreateTempSubdirectory();
        var path = Path.Combine(directory.FullName, "image");
        try
        {
            await CheckpointPages.WriteAsync(path, payload, CancellationToken.None);
            var bytes = await File.ReadAllBytesAsync(path);
            await Assert.That(CryptographicOperations.FixedTimeEquals(bytes.AsSpan(CheckpointPages.HeaderSize, SHA256.HashSizeInBytes), SHA256.HashData(payload))).IsTrue();
            await using var stream = File.OpenRead(path);
            var recovered = await CheckpointPages.ReadAsync(stream, CancellationToken.None);
            await Assert.That(recovered.Span.SequenceEqual(payload)).IsTrue();
        }
        finally
        {
            directory.Delete(true);
        }
    }

    /// <summary>Cancellation during a batch prevents publication.</summary>
    /// <returns>Assertion completion.</returns>
    [Test]
    public async Task CancellationDuringLargeHashPreventsCreation()
    {
        using var cancellation = new CancellationTokenSource();
        using var memory = new CancellingMemory(cancellation);
        var directory = Directory.CreateTempSubdirectory();
        var path = Path.Combine(directory.FullName, "image");
        try
        {
            await Assert.That(async () => await CheckpointPages.WriteAsync(path, memory.Memory, cancellation.Token)).Throws<OperationCanceledException>();
            await Assert.That(File.Exists(path)).IsFalse();
        }
        finally
        {
            directory.Delete(true);
        }
    }

    /// <summary>Cancels upon consuming a large image batch.</summary>
    /// <param name="cancellation">Cancellation source.</param>
    private sealed class CancellingMemory(CancellationTokenSource cancellation) : MemoryManager<byte>
    {
        /// <summary>Multi-batch payload.</summary>
        private readonly byte[] _bytes = new byte[131_073];

        /// <inheritdoc/>
        public override Memory<byte> Memory => CreateMemory(_bytes.Length);

        /// <inheritdoc/>
        public override Span<byte> GetSpan()
        {
            cancellation.Cancel();
            return _bytes;
        }

        /// <inheritdoc/>
        public override MemoryHandle Pin(int elementIndex = 0) => throw new NotSupportedException();

        /// <inheritdoc/>
        public override void Unpin() => throw new NotSupportedException();

        /// <inheritdoc/>
        protected override void Dispose(bool disposing)
        {
        }
    }
}
