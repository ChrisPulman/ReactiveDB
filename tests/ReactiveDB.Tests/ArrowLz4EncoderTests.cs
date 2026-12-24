// Copyright (c) 2019-2026 Chris Pulman and contributors. All rights reserved.
// Chris Pulman and contributors licenses this file to you under the MIT license.
// See the LICENSE file in the project root for full license information.

using System.Buffers.Binary;

namespace ReactiveDB.Tests;

/// <summary>Exercises bounded Arrow LZ4 frame encoding and raw fallback.</summary>
public sealed class ArrowLz4EncoderTests
{
    /// <summary>Maximum uncompressed size of an independent frame block.</summary>
    private const int BlockSize = 4 * 1024 * 1024;

    /// <summary>Size of the second block in mixed-block inputs.</summary>
    private const int TailSize = 256 * 1024;

    /// <summary>Frame header length without optional fields.</summary>
    private const int HeaderSize = 7;

    /// <summary>Block header and footer field length.</summary>
    private const int FieldSize = sizeof(uint);

    /// <summary>Block header flag indicating raw bytes.</summary>
    private const uint RawBlockFlag = 0x80000000;

    /// <summary>Mask selecting the payload length from a block header.</summary>
    private const uint BlockLengthMask = 0x7FFFFFFF;

    /// <summary>Odd stride that distributes consecutive words throughout the 32-bit range.</summary>
    private const uint WordStride = 0x9E3779B9;

    /// <summary>A medium-sized input large enough to attempt compression.</summary>
    private const int RandomSize = 4096;

    /// <summary>Inputs too small to benefit and incompressible data use raw storage.</summary>
    /// <param name="length">Number of source bytes.</param>
    /// <returns>Assertion completion.</returns>
    [Test]
    [Arguments(0)]
    [Arguments(1)]
    [Arguments(18)]
    [Arguments(RandomSize)]
    public async Task ReturnsSourceLengthWhenCompressionIsNotBeneficial(int length)
    {
        var source = new byte[length];
        FillIncompressible(source);
        var destination = new byte[source.Length];

        var written = ArrowLz4Frame.Encode(source, destination);

        await Assert.That(written).IsEqualTo(source.Length);
    }

    /// <summary>Raw blocks must leave room for another block header and the final checksum.</summary>
    /// <returns>Assertion completion.</returns>
    [Test]
    public async Task FallsBackWhenFirstRawBlockFillsFrameBudget()
    {
        const int framing = HeaderSize + FieldSize + FieldSize + FieldSize;
        var input = new byte[BlockSize + framing];
        FillIncompressible(input.AsSpan(0, BlockSize));
        var written = ArrowLz4Frame.Encode(input, new byte[input.Length]);
        await Assert.That(written).IsEqualTo(input.Length);
    }

    /// <summary>Spare output capacity cannot justify expanding an incompressible input.</summary>
    /// <returns>Assertion completion.</returns>
    [Test]
    public async Task FallsBackWhenFrameOverheadExceedsSavings()
    {
        var input = new byte[RandomSize];
        FillIncompressible(input);
        var written = ArrowLz4Frame.Encode(input, new byte[input.Length + HeaderSize + FieldSize + FieldSize + FieldSize]);
        await Assert.That(written).IsEqualTo(input.Length);
    }

    /// <summary>A compressible input produces a frame that decodes to its source.</summary>
    /// <returns>Assertion completion.</returns>
    [Test]
    public async Task EncodesCompressibleInput()
    {
        var source = new byte[RandomSize];
        var destination = new byte[source.Length];

        var written = ArrowLz4Frame.Encode(source, destination);

        await Assert.That(written < source.Length).IsTrue();
        var decoded = ArrowLz4Frame.Decode(destination.AsSpan(0, written), source.Length);
        await Assert.That(decoded.SequenceEqual(source)).IsTrue();
    }

    /// <summary>Mixed raw and compressed blocks round trip in either order.</summary>
    /// <param name="rawFirst">Whether the first block is incompressible.</param>
    /// <returns>Assertion completion.</returns>
    [Test]
    [Arguments(false)]
    [Arguments(true)]
    public async Task EncodesMixedBlocks(bool rawFirst)
    {
        var source = new byte[BlockSize + TailSize];
        if (rawFirst)
        {
            FillIncompressible(source.AsSpan(0, BlockSize));
        }
        else
        {
            FillIncompressible(source.AsSpan(BlockSize, TailSize));
        }

        var destination = new byte[source.Length];
        var written = ArrowLz4Frame.Encode(source, destination);

        await Assert.That(written < source.Length).IsTrue();
        var firstHeader = BinaryPrimitives.ReadUInt32LittleEndian(destination.AsSpan(HeaderSize));
        var secondOffset = HeaderSize + FieldSize + (int)(firstHeader & BlockLengthMask);
        var secondHeader = BinaryPrimitives.ReadUInt32LittleEndian(destination.AsSpan(secondOffset));
        await Assert.That((firstHeader & RawBlockFlag) != 0).IsEqualTo(rawFirst);
        await Assert.That((secondHeader & RawBlockFlag) != 0).IsEqualTo(!rawFirst);
        var endOffset = secondOffset + FieldSize + (int)(secondHeader & BlockLengthMask);
        await Assert.That(BinaryPrimitives.ReadUInt32LittleEndian(destination.AsSpan(endOffset))).IsEqualTo(0U);
        await Assert.That(endOffset + FieldSize + FieldSize).IsEqualTo(written);
        var decoded = ArrowLz4Frame.Decode(destination.AsSpan(0, written), source.Length);
        await Assert.That(decoded.SequenceEqual(source)).IsTrue();
    }

    /// <summary>Fills complete words with a deterministic sequence of distinct values.</summary>
    /// <param name="destination">The input bytes to fill.</param>
    private static void FillIncompressible(Span<byte> destination)
    {
        for (var offset = 0; offset <= destination.Length - sizeof(uint); offset += sizeof(uint))
        {
            var word = unchecked((uint)(offset / sizeof(uint)) * WordStride);
            BinaryPrimitives.WriteUInt32LittleEndian(destination.Slice(offset, sizeof(uint)), word);
        }
    }
}
