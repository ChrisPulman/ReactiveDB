// Copyright (c) 2019-2026 Chris Pulman and contributors. All rights reserved.
// Chris Pulman and contributors licenses this file to you under the MIT license.
// See the LICENSE file in the project root for full license information.

using System.Buffers.Binary;

namespace ReactiveDB;

/// <summary>Encodes a raw Snappy page with a fixed-size match table.</summary>
internal static class ParquetSnappyEncoder
{
    /// <summary>Number of hash buckets for recent sequences.</summary>
    private const int BucketCount = 2048;

    /// <summary>Discard the low bits to keep eleven hash bits.</summary>
    private const int HashShift = 21;

    /// <summary>Bytes used to identify a candidate match.</summary>
    private const int PrefixSize = sizeof(uint);

    /// <summary>Maximum length represented by a single short literal tag.</summary>
    private const int LiteralLimit = 60;

    /// <summary>Maximum length of a two-byte-offset copy.</summary>
    private const int CopyLimit = 64;

    /// <summary>Number of bits reserved for the tag kind.</summary>
    private const int TagBits = 2;

    /// <summary>Wire identifier for a copy with a two-byte offset.</summary>
    private const int CopyTag = 2;

    /// <summary>Multiplicative hash for four consecutive bytes.</summary>
    private const uint Multiplier = 0x1e35a7bd;

    /// <summary>Width of a base-128 length group.</summary>
    private const int GroupBits = 7;

    /// <summary>Continuation bit on a length group.</summary>
    private const int Continuation = 1 << GroupBits;

    /// <summary>Encodes one complete block.</summary>
    /// <param name="body">Uncompressed page.</param>
    /// <returns>A raw Snappy block including its length prefix.</returns>
    /// <exception cref="ArgumentNullException">The page is null.</exception>
    internal static byte[] Compress(byte[] body)
    {
        ArgumentNullException.ThrowIfNull(body);
        Span<int> recent = stackalloc int[BucketCount];
        recent.Clear();
        using var output = new MemoryStream(body.Length);
        WriteSize(output, body.Length);
        var literal = 0;
        var cursor = 0;
        while (cursor <= body.Length - PrefixSize)
        {
            var prefix = BinaryPrimitives.ReadUInt32LittleEndian(body.AsSpan(cursor));
            var slot = (int)(unchecked(prefix * Multiplier) >> HashShift);
            var previous = recent[slot];
            recent[slot] = cursor;
            var distance = cursor - previous;
            if (distance is 0 or > ushort.MaxValue || BinaryPrimitives.ReadUInt32LittleEndian(body.AsSpan(previous)) != prefix)
            {
                cursor++;
                continue;
            }

            WriteLiterals(output, body.AsSpan(literal, cursor - literal));
            var count = body.AsSpan(cursor).CommonPrefixLength(body.AsSpan(previous));
            WriteCopies(output, count, distance);
            cursor += count;
            literal = cursor;
        }

        WriteLiterals(output, body.AsSpan(literal));
        return output.ToArray();
    }

    /// <summary>Writes a base-128 byte count.</summary>
    /// <param name="output">Destination block.</param>
    /// <param name="length">Page size.</param>
    private static void WriteSize(MemoryStream output, int length)
    {
        while (length >= Continuation)
        {
            output.WriteByte((byte)((length & (Continuation - 1)) | Continuation));
            length >>= GroupBits;
        }

        output.WriteByte((byte)length);
    }

    /// <summary>Emits consecutive literal runs.</summary>
    /// <param name="output">Destination block.</param>
    /// <param name="values">Unmatched bytes.</param>
    private static void WriteLiterals(MemoryStream output, ReadOnlySpan<byte> values)
    {
        while (!values.IsEmpty)
        {
            var count = Math.Min(values.Length, LiteralLimit);
            output.WriteByte((byte)((count - 1) << TagBits));
            output.Write(values[..count]);
            values = values[count..];
        }
    }

    /// <summary>Emits a match as one or more copy tags.</summary>
    /// <param name="output">Destination block.</param>
    /// <param name="length">Total match length.</param>
    /// <param name="distance">Backward offset.</param>
    private static void WriteCopies(MemoryStream output, int length, int distance)
    {
        Span<byte> offset = stackalloc byte[sizeof(ushort)];
        BinaryPrimitives.WriteUInt16LittleEndian(offset, (ushort)distance);
        while (length > 0)
        {
            var count = Math.Min(length, CopyLimit);
            output.WriteByte((byte)(((count - 1) << TagBits) | CopyTag));
            output.Write(offset);
            length -= count;
        }
    }
}
