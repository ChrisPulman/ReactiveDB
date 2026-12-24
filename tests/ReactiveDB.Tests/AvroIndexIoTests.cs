// Copyright (c) 2019-2026 Chris Pulman and contributors. All rights reserved.
// Chris Pulman and contributors licenses this file to you under the MIT license.
// See the LICENSE file in the project root for full license information.

namespace ReactiveDB.Tests;

/// <summary>Checks indexed discovery and range reads touch only required encoded payloads.</summary>
public sealed class AvroIndexIoTests
{
    /// <summary>Skips all payloads during discovery and reads only the final block for a tail range.</summary>
    /// <param name="shortReads">Whether reads return at most three bytes.</param>
    /// <returns>Verification completion.</returns>
    [Test]
    [Arguments(false)]
    [Arguments(true)]
    public async Task DiscoverySkipsPayloadAndTailRangeIsSelective(bool shortReads)
    {
        await using var fixture = await AvroIndexFixture.OpenAsync();
        await using var stream = new ObservedStream(fixture.ToArray(), shortReads);
        var index = await AvroFile.ReadIndexAsync(stream, CancellationToken.None);
        foreach (var block in index.Blocks)
        {
            await Assert.That(stream.Touched(block.PayloadOffset, block.PayloadLength)).IsFalse();
        }

        stream.Reads.Clear();
        const long first = 4;
        var rows = await AvroFile.ReadRangeAsync(stream, index, first, 1, CancellationToken.None).ToArrayAsync();
        await Assert.That(rows.Length).IsEqualTo(1);
        await Assert.That(rows[0]["id"]).IsEqualTo((int)first);
        for (var block = 0; block < index.Blocks.Count; block++)
        {
            var descriptor = index.Blocks[block];
            await Assert.That(stream.Touched(descriptor.PayloadOffset, descriptor.PayloadLength)).IsEqualTo(block == index.Blocks.Count - 1);
        }

        await Assert.That(stream.CanRead).IsTrue();
    }

    /// <summary>Records actual byte ranges supplied to the reader.</summary>
    /// <param name="image">Complete file image.</param>
    /// <param name="shortReads">Whether to fragment read requests.</param>
    private sealed class ObservedStream(byte[] image, bool shortReads) : MemoryStream(image)
    {
        /// <summary>Maximum fragmented read size.</summary>
        private const int Fragment = 3;

        /// <summary>Gets supplied physical byte ranges.</summary>
        internal List<(long Start, int Count)> Reads { get; } = [];

        /// <inheritdoc/>
        public override async ValueTask<int> ReadAsync(Memory<byte> buffer, CancellationToken cancellationToken = default)
        {
            var start = Position;
            var count = await base.ReadAsync(shortReads ? buffer[..Math.Min(Fragment, buffer.Length)] : buffer, cancellationToken);
            Reads.Add((start, count));
            return count;
        }

        /// <inheritdoc/>
        public override int ReadByte()
        {
            var start = Position;
            var value = base.ReadByte();
            if (value >= 0)
            {
                Reads.Add((start, 1));
            }

            return value;
        }

        /// <summary>Tests whether any supplied bytes intersect a payload.</summary>
        /// <param name="offset">Payload start.</param>
        /// <param name="length">Payload byte length.</param>
        /// <returns>Whether the payload was read.</returns>
        internal bool Touched(long offset, int length)
        {
            foreach (var read in Reads)
            {
                if (read.Start < offset + length && read.Start + read.Count > offset)
                {
                    return true;
                }
            }

            return false;
        }
    }
}
