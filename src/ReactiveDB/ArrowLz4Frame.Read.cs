// Copyright (c) 2019-2026 Chris Pulman and contributors. All rights reserved.
// Chris Pulman and contributors licenses this file to you under the MIT license.
// See the LICENSE file in the project root for full license information.

using System.Buffers.Binary;
using System.IO.Hashing;
using K4os.Compression.LZ4;

namespace ReactiveDB;

/// <summary>Reads and writes bounded Arrow LZ4 frames.</summary>
internal static partial class ArrowLz4Frame
{
    /// <summary>Width of a frame block length or checksum.</summary>
    private const int ReadWordSize = sizeof(uint);

    /// <summary>Flag identifying an uncompressed frame block.</summary>
    private const uint ReadRawBlockFlag = 0x80000000U;

    /// <summary>Maximum linked block history length.</summary>
    private const int ReadHistorySize = 64 * 1024;

    /// <summary>Decodes a complete frame into its exact declared output bound.</summary>
    /// <param name="source">Complete frame bytes.</param>
    /// <param name="size">Validated expected decoded length.</param>
    /// <returns>The decoded bytes.</returns>
    /// <exception cref="FormatException">The frame is malformed or its decoded size differs.</exception>
    internal static byte[] Decode(ReadOnlySpan<byte> source, int size)
    {
        var header = ReadHeader(source, size);
        var offset = header.Offset;
        var output = new byte[size];
        var written = 0;
        while (true)
        {
            var blockHeader = ReadFrameWord(source, ref offset);
            if (blockHeader == 0)
            {
                break;
            }

            written += ReadFrameBlock(source, ref offset, blockHeader, header, output, written);
        }

        if (written != size)
        {
            throw new FormatException("LZ4 frame output length mismatch.");
        }

        if (header.ContentChecksum && ReadFrameWord(source, ref offset) != XxHash32.HashToUInt32(output))
        {
            throw new FormatException("Invalid LZ4 frame content checksum.");
        }

        if (offset != source.Length)
        {
            throw new FormatException("Unexpected trailing LZ4 frame bytes.");
        }

        return output;
    }

    /// <summary>Reads and decodes one bounded frame block.</summary>
    /// <param name="source">Frame bytes.</param>
    /// <param name="offset">Input cursor.</param>
    /// <param name="blockHeader">Encoded block length and flags.</param>
    /// <param name="header">Validated frame settings.</param>
    /// <param name="output">Complete output buffer.</param>
    /// <param name="written">Previously decoded length.</param>
    /// <returns>The block's decoded length.</returns>
    /// <exception cref="FormatException">The block is malformed.</exception>
    private static int ReadFrameBlock(
        ReadOnlySpan<byte> source,
        ref int offset,
        uint blockHeader,
        (int Offset, int BlockSize, bool Independent, bool BlockChecksum, bool ContentChecksum) header,
        Span<byte> output,
        int written)
    {
        var blockLength = blockHeader & ~ReadRawBlockFlag;
        if (blockLength > (uint)header.BlockSize || blockLength > (uint)(source.Length - offset))
        {
            throw new FormatException("Invalid LZ4 frame block length.");
        }

        var block = source.Slice(offset, (int)blockLength);
        offset += (int)blockLength;
        if (header.BlockChecksum && ReadFrameWord(source, ref offset) != XxHash32.HashToUInt32(block))
        {
            throw new FormatException("Invalid LZ4 frame block checksum.");
        }

        if ((blockHeader & ReadRawBlockFlag) != 0)
        {
            if (block.Length > output.Length - written)
            {
                throw new FormatException("LZ4 frame block exceeds its output bound.");
            }

            block.CopyTo(output[written..]);
            return block.Length;
        }

        return ReadCompressedBlock(block, output, written, header.BlockSize, header.Independent);
    }

    /// <summary>Decodes a compressed block with its bounded linked history.</summary>
    /// <param name="block">Compressed bytes.</param>
    /// <param name="output">Complete output buffer.</param>
    /// <param name="written">Previously decoded length.</param>
    /// <param name="blockSize">Maximum decoded block length.</param>
    /// <param name="independent">Whether previous blocks are excluded from history.</param>
    /// <returns>The decoded block length.</returns>
    /// <exception cref="FormatException">The compressed block is malformed.</exception>
    private static int ReadCompressedBlock(ReadOnlySpan<byte> block, Span<byte> output, int written, int blockSize, bool independent)
    {
        var destination = output.Slice(written, Math.Min(blockSize, output.Length - written));
        var historyLength = independent ? 0 : Math.Min(written, ReadHistorySize);
        var dictionary = output.Slice(written - historyLength, historyLength);
        var decoded = LZ4Codec.Decode(block, destination, dictionary);
        if (decoded <= 0)
        {
            throw new FormatException("Invalid compressed LZ4 frame block.");
        }

        return decoded;
    }

    /// <summary>Reads a bounded little endian frame word.</summary>
    /// <param name="source">Frame bytes.</param>
    /// <param name="offset">Current cursor, advanced past the word.</param>
    /// <returns>The word value.</returns>
    /// <exception cref="FormatException">The word is truncated.</exception>
    private static uint ReadFrameWord(ReadOnlySpan<byte> source, ref int offset)
    {
        if (source.Length - offset < ReadWordSize)
        {
            throw new FormatException("Truncated LZ4 frame.");
        }

        var value = BinaryPrimitives.ReadUInt32LittleEndian(source[offset..]);
        offset += ReadWordSize;
        return value;
    }
}
