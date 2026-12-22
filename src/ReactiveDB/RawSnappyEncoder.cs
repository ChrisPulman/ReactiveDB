// Copyright (c) 2019-2026 Chris Pulman and contributors. All rights reserved.
// Chris Pulman and contributors licenses this file to you under the MIT license.
// See the LICENSE file in the project root for full license information.

using System.Buffers.Binary;

namespace ReactiveDB;

/// <summary>Encodes a raw Snappy page with a fixed-size match table.</summary>
internal static class RawSnappyEncoder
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

    /// <summary>Encodes one complete block to an open stream.</summary>
    /// <param name="body">Uncompressed page.</param>
    /// <param name="output">Destination for the raw Snappy block, including its length prefix.</param>
    /// <param name="token">Block cancellation.</param>
    /// <exception cref="ArgumentNullException">The destination is null.</exception>
    internal static void Compress(ReadOnlySpan<byte> body, Stream output, CancellationToken token = default)
    {
        ArgumentNullException.ThrowIfNull(output);
        Span<int> recent = stackalloc int[BucketCount];
        recent.Clear();
        WriteSize(output, body.Length);
        var literal = 0;
        var cursor = 0;
        while (cursor <= body.Length - PrefixSize)
        {
            token.ThrowIfCancellationRequested();
            var prefix = BinaryPrimitives.ReadUInt32LittleEndian(body[cursor..]);
            var slot = (int)(unchecked(prefix * Multiplier) >> HashShift);
            var previous = recent[slot];
            recent[slot] = cursor;
            var distance = cursor - previous;
            if (distance is 0 or > ushort.MaxValue || BinaryPrimitives.ReadUInt32LittleEndian(body[previous..]) != prefix)
            {
                cursor++;
                continue;
            }

            WriteLiterals(output, body.Slice(literal, cursor - literal));
            var count = body[cursor..].CommonPrefixLength(body[previous..]);
            WriteCopies(output, count, distance);
            cursor += count;
            literal = cursor;
        }

        WriteLiterals(output, body[literal..]);
    }

    /// <summary>Writes a base-128 byte count.</summary>
    /// <param name="output">Destination block.</param>
    /// <param name="length">Page size.</param>
    private static void WriteSize(Stream output, int length)
    {
        while (length >= Continuation)
        {
            output.WriteByte((byte)((length & (Continuation - 1)) | Continuation));
            length >>= GroupBits;
        }

        output.WriteByte((byte)length);
    }

    /// <summary>Emits a literal run with the shortest length prefix.</summary>
    /// <param name="output">Destination block.</param>
    /// <param name="values">Unmatched bytes.</param>
    private static void WriteLiterals(Stream output, ReadOnlySpan<byte> values)
    {
        if (values.IsEmpty)
        {
            return;
        }

        var length = values.Length - 1;
        if (length < LiteralLimit)
        {
            output.WriteByte((byte)(length << TagBits));
        }
        else
        {
            const int byteBits = 8;
            var width = 1 + (System.Numerics.BitOperations.Log2((uint)length) / byteBits);
            output.WriteByte((byte)((LiteralLimit - 1 + width) << TagBits));
            Span<byte> prefix = stackalloc byte[sizeof(int)];
            BinaryPrimitives.WriteInt32LittleEndian(prefix, length);
            output.Write(prefix[..width]);
        }

        output.Write(values);
    }

    /// <summary>Emits a match as one or more copy tags.</summary>
    /// <param name="output">Destination block.</param>
    /// <param name="length">Total match length.</param>
    /// <param name="distance">Backward offset.</param>
    private static void WriteCopies(Stream output, int length, int distance)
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
