// Copyright (c) 2019-2026 Chris Pulman and contributors. All rights reserved.
// Chris Pulman and contributors licenses this file to you under the MIT license.
// See the LICENSE file in the project root for full license information.

namespace ReactiveDB;

/// <summary>Decodes bounded raw Snappy blocks used by Parquet pages.</summary>
internal static class ParquetSnappy
{
    /// <summary>Format constant ExtendedLiteralBias.</summary>
    private const int ExtendedLiteralBias = 59;

    /// <summary>Format constant FinalVarintMaximum.</summary>
    private const int FinalVarintMaximum = 15;

    /// <summary>Format constant ContinuationMask.</summary>
    private const int ContinuationMask = 128;

    /// <summary>Format constant FinalVarintShift.</summary>
    private const int FinalVarintShift = 28;

    /// <summary>Format constant VarintMask.</summary>
    private const int VarintMask = 127;

    /// <summary>Format constant ExtendedLiteralStart.</summary>
    private const int ExtendedLiteralStart = 60;

    /// <summary>Format constant ByteBits.</summary>
    private const int ByteBits = 8;

    /// <summary>Format constant VarintBits.</summary>
    private const int VarintBits = 7;

    /// <summary>Format constant HighOffsetMask.</summary>
    private const int HighOffsetMask = 224;

    /// <summary>Format constant MinimumCopyLength.</summary>
    private const int MinimumCopyLength = 4;

    /// <summary>Format constant TagMask.</summary>
    private const int TagMask = 3;

    /// <summary>Format constant TagBits.</summary>
    private const int TagBits = 2;

    /// <summary>Decodes a raw block within the supplied allocation bound.</summary>
    /// <param name="compressed">Raw compressed block.</param>
    /// <param name="maximumOutputLength">Maximum permitted allocation.</param>
    /// <returns>Decoded bytes.</returns>
    internal static byte[] Decompress(byte[] compressed, int maximumOutputLength)
    {
        ArgumentNullException.ThrowIfNull(compressed);
        ArgumentOutOfRangeException.ThrowIfNegative(maximumOutputLength);
        var input = compressed.AsSpan();
        var cursor = 0;
        var size = ReadSize(input, ref cursor);
        Require(size <= maximumOutputLength);
        var output = new byte[(int)size];
        var written = 0;
        while (cursor < input.Length)
        {
            var tag = input[cursor];
            cursor++;
            var kind = tag & TagMask;
            uint length;
            if (kind == 0)
            {
                length = ReadLiteralLength(input, ref cursor, tag);
                Require(length < (uint)(output.Length - written));
                length++;
                Require(length <= input.Length - cursor);
                input.Slice(cursor, (int)length).CopyTo(output.AsSpan(written));
                cursor += (int)length;
            }
            else
            {
                uint offset;
                if (kind == 1)
                {
                    length = (uint)(MinimumCopyLength + ((tag >> TagBits) & VarintBits));
                    offset = (uint)((tag & HighOffsetMask) << TagMask) | Read(input, ref cursor, 1);
                }
                else
                {
                    length = (uint)(1 + (tag >> TagBits));
                    offset = Read(input, ref cursor, kind == TagBits ? TagBits : MinimumCopyLength);
                }

                Require(offset != 0 && offset <= written);
                Require(length <= output.Length - written);
                Copy(output, written, (int)offset, length);
            }

            written += (int)length;
        }

        Require(written == output.Length);
        return output;
    }

    /// <summary>Reads the literal length minus one.</summary>
    /// <param name="input">Encoded bytes.</param>
    /// <param name="cursor">Current input position.</param>
    /// <param name="tag">Literal tag.</param>
    /// <returns>Literal length minus one.</returns>
    private static uint ReadLiteralLength(ReadOnlySpan<byte> input, ref int cursor, byte tag)
    {
        var length = (uint)(tag >> TagBits);
        return length >= ExtendedLiteralStart ? Read(input, ref cursor, (int)length - ExtendedLiteralBias) : length;
    }

    /// <summary>Expands a backreference, allowing overlap.</summary>
    /// <param name="output">Decoded storage.</param>
    /// <param name="written">Output position.</param>
    /// <param name="offset">Distance back.</param>
    /// <param name="length">Bytes to copy.</param>
    private static void Copy(byte[] output, int written, int offset, uint length)
    {
        for (var index = 0; index < length; index++)
        {
            output[written + index] = output[written + index - offset];
        }
    }

    /// <summary>Reads the bounded 32-bit varint header.</summary>
    /// <param name="input">Encoded bytes.</param>
    /// <param name="cursor">Current input position.</param>
    /// <returns>Declared decoded length.</returns>
    private static uint ReadSize(ReadOnlySpan<byte> input, ref int cursor)
    {
        uint size = 0;
        for (var shift = 0;; shift += VarintBits)
        {
            Require(cursor < input.Length);
            var value = input[cursor];
            cursor++;
            Require(shift != FinalVarintShift || value <= FinalVarintMaximum);
            size |= (uint)(value & VarintMask) << shift;
            if ((value & ContinuationMask) == 0)
            {
                break;
            }
        }

        return size;
    }

    /// <summary>Reads a little-endian unsigned integer.</summary>
    /// <param name="input">Encoded bytes.</param>
    /// <param name="cursor">Current input position.</param>
    /// <param name="count">Number of bytes.</param>
    /// <returns>Decoded integer.</returns>
    private static uint Read(ReadOnlySpan<byte> input, ref int cursor, int count)
    {
        Require(count <= input.Length - cursor);
        uint value = 0;
        for (var index = 0; index < count; index++)
        {
            value |= (uint)input[cursor] << (index * ByteBits);
            cursor++;
        }

        return value;
    }

    /// <summary>Rejects a malformed block.</summary>
    /// <param name="valid">Whether the format condition holds.</param>
    /// <exception cref="FormatException">The block is malformed.</exception>
    private static void Require(bool valid)
    {
        if (!valid)
        {
            throw new FormatException("Invalid raw Snappy block.");
        }
    }
}
