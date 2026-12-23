// Copyright (c) 2019-2026 Chris Pulman and contributors. All rights reserved.
// Chris Pulman and contributors licenses this file to you under the MIT license.
// See the LICENSE file in the project root for full license information.

namespace ReactiveDB.Tests;

/// <summary>Checks indexed discovery against the container's physical block framing.</summary>
public sealed class AvroIndexDiscoveryTests
{
    /// <summary>Expected number of fixture records.</summary>
    private const int RecordCount = 5;

    /// <summary>Maximum fixture records per block.</summary>
    private const int BlockRecords = 2;

    /// <summary>Expected number of fixture blocks.</summary>
    private const int BlockCount = 3;

    /// <summary>Encoded file magic length.</summary>
    private const int MagicLength = 4;

    /// <summary>Sync marker length.</summary>
    private const int SyncLength = 16;

    /// <summary>Payload bits per Avro variable-length byte.</summary>
    private const int VarintBits = 7;

    /// <summary>Continuation flag in an Avro variable-length byte.</summary>
    private const int Continuation = 128;

    /// <summary>Discovers all physical blocks, offsets, counts and metadata for each codec.</summary>
    /// <param name="codec">Container codec.</param>
    /// <returns>Verification completion.</returns>
    [Test]
    [Arguments(AvroCodec.None)]
    [Arguments(AvroCodec.Deflate)]
    [Arguments(AvroCodec.Snappy)]
    [Arguments(AvroCodec.Zstandard)]
    public async Task DiscoversBlocks(AvroCodec codec)
    {
        await using var stream = await AvroIndexFixture.OpenAsync(codec);
        stream.Position = 1;
        var index = await AvroFile.ReadIndexAsync(stream, CancellationToken.None);
        await Assert.That(index.Codec).IsEqualTo(codec);
        await Assert.That(index.WriterSchema).IsEqualTo(AvroIndexFixture.Schema);
        await Assert.That(index.Length).IsEqualTo(stream.Length);
        await Assert.That(index.RecordCount).IsEqualTo((long)RecordCount);
        await Assert.That(index.Blocks.Count).IsEqualTo(BlockCount);
        await Assert.That(stream.Position).IsEqualTo(stream.Length);
        await CheckWireAsync(stream, index);
        await Assert.That(stream.CanRead).IsTrue();
        var blocks = (IList<AvroBlock>)index.Blocks;
        await Assert.That(() => blocks.Add(index.Blocks[0])).Throws<NotSupportedException>();
        await Assert.That(index.Blocks.Count).IsEqualTo(BlockCount);
    }

    /// <summary>Indexes an empty valid container without manufacturing any blocks.</summary>
    /// <param name="codec">Container codec.</param>
    /// <returns>Verification completion.</returns>
    [Test]
    [Arguments(AvroCodec.None)]
    [Arguments(AvroCodec.Deflate)]
    [Arguments(AvroCodec.Snappy)]
    [Arguments(AvroCodec.Zstandard)]
    public async Task EmptyContainer(AvroCodec codec)
    {
        await using var stream = await AvroIndexFixture.OpenAsync(codec, count: 0);
        var index = await AvroFile.ReadIndexAsync(stream, CancellationToken.None);
        await Assert.That(index.Codec).IsEqualTo(codec);
        await Assert.That(index.WriterSchema).IsEqualTo(AvroIndexFixture.Schema);
        await Assert.That(index.Length).IsEqualTo(stream.Length);
        await Assert.That(index.RecordCount).IsEqualTo(0L);
        await Assert.That(index.Blocks.Count).IsEqualTo(0);
        await Assert.That(stream.Position).IsEqualTo(stream.Length);
        await CheckWireAsync(stream, index);
        await Assert.That(stream.CanRead).IsTrue();
        var blocks = (IList<AvroBlock>)index.Blocks;
        await Assert.That(() => blocks.Add(new(0, 0, 0, 0, 0))).Throws<NotSupportedException>();
    }

    /// <summary>Checks the index against independently decoded block prefixes and sync markers.</summary>
    /// <param name="stream">Fixture stream.</param>
    /// <param name="index">Discovered index.</param>
    /// <returns>Verification completion.</returns>
    private static async Task CheckWireAsync(MemoryStream stream, AvroFileIndex index)
    {
        var sync = ReadHeader(stream);
        long firstRecord = 0;
        for (var number = 0; number < index.Blocks.Count; number++)
        {
            var block = index.Blocks[number];
            await Assert.That(block.Offset).IsEqualTo(stream.Position);
            var count = ReadLong(stream);
            var length = ReadLong(stream);
            await Assert.That(block.RecordCount).IsEqualTo(number == BlockCount - 1 ? 1 : BlockRecords);
            await Assert.That((long)block.RecordCount).IsEqualTo(count);
            await Assert.That((long)block.PayloadLength).IsEqualTo(length);
            await Assert.That(block.PayloadOffset).IsEqualTo(stream.Position);
            await Assert.That(block.FirstRecord).IsEqualTo(firstRecord);
            await Assert.That(block.PayloadLength).IsGreaterThan(0);
            firstRecord += count;
            stream.Position += length;
            var trailing = new byte[SyncLength];
            stream.ReadExactly(trailing);
            await Assert.That(Convert.ToHexString(trailing)).IsEqualTo(Convert.ToHexString(sync));
        }

        await Assert.That(firstRecord).IsEqualTo(index.RecordCount);
        await Assert.That(stream.Position).IsEqualTo(stream.Length);
    }

    /// <summary>Skips the Avro metadata map and reads the file sync marker.</summary>
    /// <param name="stream">Fixture stream.</param>
    /// <returns>Header sync marker.</returns>
    private static byte[] ReadHeader(MemoryStream stream)
    {
        stream.Position = MagicLength;
        var count = ReadLong(stream);
        while (count != 0)
        {
            if (count < 0)
            {
                count = -count;
                _ = ReadLong(stream);
            }

            for (long entry = 0; entry < count; entry++)
            {
                var keyLength = ReadLong(stream);
                stream.Position += keyLength;
                var valueLength = ReadLong(stream);
                stream.Position += valueLength;
            }

            count = ReadLong(stream);
        }

        var sync = new byte[SyncLength];
        stream.ReadExactly(sync);
        return sync;
    }

    /// <summary>Reads an Avro zigzag-encoded long from the fixture.</summary>
    /// <param name="stream">Fixture stream.</param>
    /// <returns>Decoded integer.</returns>
    /// <exception cref="EndOfStreamException">The fixture is truncated.</exception>
    private static long ReadLong(Stream stream)
    {
        ulong encoded = 0;
        var shift = 0;
        int next;
        do
        {
            next = stream.ReadByte();
            if (next < 0)
            {
                throw new EndOfStreamException();
            }

            encoded |= (ulong)(next & (Continuation - 1)) << shift;
            shift += VarintBits;
        }
        while ((next & Continuation) != 0);

        return unchecked((long)(encoded >> 1) ^ -((long)encoded & 1));
    }
}
