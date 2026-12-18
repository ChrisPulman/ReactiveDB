// Copyright (c) 2019-2026 Chris Pulman and contributors. All rights reserved.
// Chris Pulman and contributors licenses this file to you under the MIT license.
// See the LICENSE file in the project root for full license information.

namespace ReactiveDB.Tests;

/// <summary>Legacy page framing checks.</summary>
public sealed class ParquetLegacyLz4Tests
{
    /// <summary>Decoded fixture length.</summary>
    private const int FixtureLength = 3;

    /// <summary>Independent framed and raw literal blocks decode equally.</summary>
    /// <returns>Assertion task.</returns>
    [Test]
    public async Task LiteralBlocks()
    {
        await Assert.That(ParquetLegacyLz4.Decompress(Convert.FromHexString("000000030000000430616263"), FixtureLength)).IsEquivalentTo("abc"u8.ToArray());
        await Assert.That(ParquetLegacyLz4.Decompress(Convert.FromHexString("30616263"), FixtureLength)).IsEquivalentTo("abc"u8.ToArray());
        await Assert.That(ParquetLegacyLz4.Decompress(Convert.FromHexString("0000000300000002106100000003206263"), FixtureLength)).IsEquivalentTo("abc"u8.ToArray());
        await Assert.That(ParquetLegacyLz4.Decompress(Convert.FromHexString("000000010000000210610000000200000003206263"), FixtureLength)).IsEquivalentTo("abc"u8.ToArray());
    }

    /// <summary>Invalid inputs fail within the declared output bound.</summary>
    /// <returns>Assertion task.</returns>
    [Test]
    public async Task InvalidBlocks()
    {
        await Assert.That(static () => ParquetLegacyLz4.Decompress(null!, 0)).Throws<ArgumentNullException>();
        await Assert.That(static () => ParquetLegacyLz4.Decompress([], -1)).Throws<ArgumentOutOfRangeException>();
        foreach (var hex in new[] { "00", "00000000", "00000004", "0000000300000005", "000000030000000100", string.Empty })
        {
            await Assert.That(() => ParquetLegacyLz4.Decompress(Convert.FromHexString(hex), FixtureLength)).Throws<FormatException>();
        }
    }

    /// <summary>Many small chunks allocate only the page destination.</summary>
    /// <returns>Assertion task.</returns>
    [Test]
    public async Task ManySmallChunks()
    {
        const int ChunkCount = 4096;
        const byte CompressedLength = 2;
        const int AllocationSlack = 256;
        await using var stream = new MemoryStream();
        stream.Write([0, 0, 0x10, 0]);
        for (var index = 0; index < ChunkCount; index++)
        {
            stream.Write([0, 0, 0, CompressedLength, 0x10, 0x61]);
        }

        var page = stream.ToArray();
        _ = ParquetLegacyLz4.Decompress(page, ChunkCount);
        var before = GC.GetAllocatedBytesForCurrentThread();
        var decoded = ParquetLegacyLz4.Decompress(page, ChunkCount);
        var allocated = GC.GetAllocatedBytesForCurrentThread() - before;
        var expected = new byte[ChunkCount];
        expected.AsSpan().Fill(0x61);
        await Assert.That(decoded).IsEquivalentTo(expected);
        await Assert.That(allocated).IsLessThan(ChunkCount + AllocationSlack);
    }
}
