// Copyright (c) 2019-2026 Chris Pulman and contributors. All rights reserved.
// Chris Pulman and contributors licenses this file to you under the MIT license.
// See the LICENSE file in the project root for full license information.

using System.Buffers.Binary;

namespace ReactiveDB.Tests;

/// <summary>Builds independent WAL fixtures using the SQLite file format specification.</summary>
internal static class SqliteWalBuilder
{
    /// <summary>Size of a checksum word.</summary>
    private const int Word = sizeof(uint);

    /// <summary>Size of a pair of words.</summary>
    private const int Pair = Word * 2;

    /// <summary>Returns a fresh 512-byte-page UTF-8 database configured for WAL mode.</summary>
    /// <returns>The database bytes.</returns>
    internal static byte[] Base()
    {
        const byte walMode = 2;
        var bytes = SqliteFixtureData.Utf8();
        bytes[18] = walMode;
        bytes[19] = walMode;
        return bytes;
    }

    /// <summary>Builds a WAL with cumulative checksums in the selected word order.</summary>
    /// <param name="pageSize">The page payload size.</param>
    /// <param name="bigEndian">Whether checksum words use big-endian order.</param>
    /// <param name="frames">Page numbers, commit sizes, and complete page payloads.</param>
    /// <returns>The WAL bytes.</returns>
    /// <exception cref="ArgumentException">A frame has the wrong payload size.</exception>
    /// <exception cref="ArgumentOutOfRangeException">The page size is unsupported.</exception>
    internal static byte[] Build(int pageSize, bool bigEndian, params (uint Page, uint Size, byte[] Data)[] frames)
    {
        const int minimumSize = 512;
        const int maximumSize = 65_536;
        const int header = 32;
        const int frameHeader = 24;
        const int firstSalt = 16;
        const int secondSalt = 20;
        const int firstSum = 24;
        const int secondSum = 28;
        const uint version = 3_007_000;
        const uint saltA = 0x12345678;
        const uint saltB = 0x90abcdef;
        const uint bigMagic = 0x377f0683U;
        const uint littleMagic = 0x377f0682U;
        ArgumentNullException.ThrowIfNull(frames);
        if (pageSize is < minimumSize or > maximumSize || (pageSize & (pageSize - 1)) != 0)
        {
            throw new ArgumentOutOfRangeException(nameof(pageSize));
        }

        var bytes = new byte[checked(header + ((frameHeader + pageSize) * frames.Length))];
        Write(bytes, 0, bigEndian ? bigMagic : littleMagic);
        Write(bytes, Word, version);
        Write(bytes, Pair, (uint)pageSize);
        Write(bytes, firstSalt, saltA);
        Write(bytes, secondSalt, saltB);
        uint first = 0;
        uint second = 0;
        Checksum(bytes.AsSpan(0, firstSum), bigEndian, ref first, ref second);
        Write(bytes, firstSum, first);
        Write(bytes, secondSum, second);
        var offset = header;
        foreach (var (page, size, data) in frames)
        {
            ArgumentNullException.ThrowIfNull(data);
            if (data.Length != pageSize)
            {
                throw new ArgumentException("Each frame must contain exactly one page.", nameof(frames));
            }

            Write(bytes, offset, page);
            Write(bytes, offset + Word, size);
            bytes.AsSpan(firstSalt, Pair).CopyTo(bytes.AsSpan(offset + Pair, Pair));
            data.CopyTo(bytes, offset + frameHeader);
            Checksum(bytes.AsSpan(offset, Pair), bigEndian, ref first, ref second);
            Checksum(bytes.AsSpan(offset + frameHeader, pageSize), bigEndian, ref first, ref second);
            Write(bytes, offset + frameHeader - Pair, first);
            Write(bytes, offset + frameHeader - Word, second);
            offset += frameHeader + pageSize;
        }

        return bytes;
    }

    /// <summary>Encodes a header field.</summary>
    /// <param name="bytes">Output buffer.</param>
    /// <param name="offset">Field position.</param>
    /// <param name="value">Field value.</param>
    [System.Runtime.CompilerServices.MethodImpl(System.Runtime.CompilerServices.MethodImplOptions.AggressiveInlining)]
    private static void Write(byte[] bytes, int offset, uint value) =>
        BinaryPrimitives.WriteUInt32BigEndian(bytes.AsSpan(offset, Word), value);

    /// <summary>Accumulates the fixture checksum.</summary>
    /// <param name="bytes">Input words.</param>
    /// <param name="bigEndian">Whether to read big-endian words.</param>
    /// <param name="first">First running sum.</param>
    /// <param name="second">Second running sum.</param>
    private static void Checksum(ReadOnlySpan<byte> bytes, bool bigEndian, ref uint first, ref uint second)
    {
        for (var offset = 0; offset < bytes.Length; offset += Pair)
        {
            var left = bigEndian ? BinaryPrimitives.ReadUInt32BigEndian(bytes.Slice(offset, Word)) : BinaryPrimitives.ReadUInt32LittleEndian(bytes.Slice(offset, Word));
            var right = bigEndian ? BinaryPrimitives.ReadUInt32BigEndian(bytes.Slice(offset + Word, Word)) : BinaryPrimitives.ReadUInt32LittleEndian(bytes.Slice(offset + Word, Word));
            first = unchecked(first + left + second);
            second = unchecked(second + right + first);
        }
    }
}
