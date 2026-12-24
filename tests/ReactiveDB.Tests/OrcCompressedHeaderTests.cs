// Copyright (c) 2019-2026 Chris Pulman and contributors. All rights reserved.
// Chris Pulman and contributors licenses this file to you under the MIT license.
// See the LICENSE file in the project root for full license information.

namespace ReactiveDB.Tests;

/// <summary>Checks compressed and original ORC block headers from the writer.</summary>
public sealed class OrcCompressedHeaderTests
{
    /// <summary>ORC file header and first stripe offset.</summary>
    private const int DataOffset = 3;

    /// <summary>Compressed block header size.</summary>
    private const int HeaderLength = 3;

    /// <summary>Index of the last byte in a block header.</summary>
    private const int LastHeaderByte = 2;

    /// <summary>Number of bits per byte.</summary>
    private const int ByteBits = 8;

    /// <summary>Shift of the third header byte.</summary>
    private const int HighByteShift = 16;

    /// <summary>Compression block and fixture binary length.</summary>
    private const int BlockSize = 4096;

    /// <summary>Binary field name.</summary>
    private const string Field = "value";

    /// <summary>Each codec compresses repeated bytes and falls back to original blocks for random bytes.</summary>
    /// <param name="codec">Requested ORC compression.</param>
    /// <param name="repetitive">Whether the data compresses well.</param>
    /// <returns>Test completion.</returns>
    [Test]
    [Arguments(OrcCompression.Zlib, false)]
    [Arguments(OrcCompression.Snappy, false)]
    [Arguments(OrcCompression.Lzo, false)]
    [Arguments(OrcCompression.Lz4, false)]
    [Arguments(OrcCompression.Zstandard, false)]
    [Arguments(OrcCompression.Zlib, true)]
    [Arguments(OrcCompression.Snappy, true)]
    [Arguments(OrcCompression.Lzo, true)]
    [Arguments(OrcCompression.Lz4, true)]
    [Arguments(OrcCompression.Zstandard, true)]
    public async Task DataBlockHeaderAndRoundTrip(OrcCompression codec, bool repetitive)
    {
        var value = new byte[BlockSize];
        if (!repetitive)
        {
            System.Security.Cryptography.RandomNumberGenerator.Fill(value);
        }

        OrcColumn[] columns = [new(Field, OrcColumnKind.Binary)];
        object?[][] rows = [[value]];
        var options = new OrcWriteOptions { Compression = codec, BlockSize = BlockSize, StripeRows = 1 };
        await using var stream = new MemoryStream();
        await OrcFile.WriteAsync(stream, columns, rows.ToAsyncEnumerable(), options, CancellationToken.None);
        var file = stream.ToArray();
        var metadata = OrcFile.ReadMetadata(file);
        await Assert.That(metadata.Stripes.Count).IsEqualTo(1);
        var stripe = metadata.Stripes[0];
        await Assert.That(stripe.Offset).IsEqualTo((ulong)DataOffset);

        var header = Header(file, DataOffset);
        var length = header >> 1;
        await Assert.That(length > 0).IsTrue();
        await Assert.That((header & 1) != 0).IsEqualTo(!repetitive);
        if (repetitive)
        {
            await Assert.That(length < BlockSize).IsTrue();
        }
        else
        {
            await Assert.That(length).IsEqualTo(BlockSize);
            await Assert.That(header).IsEqualTo((BlockSize << 1) | 1);
        }

        var next = DataOffset + HeaderLength + length;
        var secondaryLength = Header(file, next) >> 1;
        await Assert.That(secondaryLength > 0).IsTrue();
        await Assert.That((long)(next + HeaderLength + secondaryLength)).IsEqualTo((long)stripe.Offset + (long)stripe.DataLength);
        stream.Position = 0;
        var row = await OrcFile.ReadAsync(stream, CancellationToken.None).SingleAsync();
        await Assert.That((byte[])row[Field]!).IsEquivalentTo(value, TUnit.Assertions.Enums.CollectionOrdering.Matching);
        await Assert.That(stream.CanRead).IsTrue();
    }

    /// <summary>Decodes the three-byte little-endian ORC block header.</summary>
    /// <param name="file">Complete file bytes.</param>
    /// <param name="offset">Block header offset.</param>
    /// <returns>Encoded length and original flag.</returns>
    [System.Runtime.CompilerServices.MethodImpl(System.Runtime.CompilerServices.MethodImplOptions.AggressiveInlining)]
    private static int Header(byte[] file, int offset) =>
        file[offset] | (file[offset + 1] << ByteBits) | (file[offset + LastHeaderByte] << HighByteShift);
}
