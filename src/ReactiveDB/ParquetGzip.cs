// Copyright (c) 2019-2026 Chris Pulman and contributors. All rights reserved.
// Chris Pulman and contributors licenses this file to you under the MIT license.
// See the LICENSE file in the project root for full license information.

using System.Buffers.Binary;
using System.IO.Compression;

namespace ReactiveDB;

/// <summary>Gzip members used by Parquet pages.</summary>
internal static class ParquetGzip
{
    /// <summary>Gzip format constant.</summary>
    private const int MagicFirst = 31;

    /// <summary>Gzip format constant.</summary>
    private const int MagicSecond = 139;

    /// <summary>Gzip format constant.</summary>
    private const int DeflateMethod = 8;

    /// <summary>Gzip format constant.</summary>
    private const int ReservedFlags = 224;

    /// <summary>Gzip format constant.</summary>
    private const int HeaderRemainder = 6;

    /// <summary>Gzip format constant.</summary>
    private const int ExtraFlag = 4;

    /// <summary>Gzip format constant.</summary>
    private const int NameFlag = 8;

    /// <summary>Gzip format constant.</summary>
    private const int CommentFlag = 16;

    /// <summary>Gzip format constant.</summary>
    private const int HeaderCrcFlag = 2;

    /// <summary>Gzip format constant.</summary>
    private const int ByteBits = 8;

    /// <summary>Gzip format constant.</summary>
    private const int CrcBytes = 4;

    /// <summary>Reflected CRC remainders.</summary>
    private static readonly uint[] CrcTable = BuildTable();

    /// <summary>Compresses one page into a gzip member.</summary>
    /// <param name="data">Page bytes.</param>
    /// <returns>Gzip data.</returns>
    internal static byte[] Compress(byte[] data)
    {
        ArgumentNullException.ThrowIfNull(data);
        if (data.Length == 0)
        {
            return Convert.FromHexString("1F8B080000000000000303000000000000000000");
        }

        using var output = new MemoryStream();
        using (var gzip = new GZipStream(output, CompressionLevel.Optimal, true))
        {
            gzip.Write(data);
        }

        return output.ToArray();
    }

    /// <summary>Decompresses and validates all gzip members.</summary>
    /// <param name="compressed">Gzip data.</param>
    /// <param name="expectedLength">Expected total output length.</param>
    /// <returns>Page bytes.</returns>
    internal static byte[] Decompress(byte[] compressed, int expectedLength)
    {
        ArgumentNullException.ThrowIfNull(compressed);
        ArgumentOutOfRangeException.ThrowIfNegative(expectedLength);
        using var input = new SingleByteStream(compressed);
        var result = new byte[expectedLength];
        var written = 0;
        Require(compressed.Length != 0);
        while (input.Position < input.Length)
        {
            ReadHeader(input, compressed);

            var memberStart = written;
            using (var deflate = new DeflateStream(input, CompressionMode.Decompress, true))
            {
                while (written < result.Length)
                {
                    var count = deflate.Read(result.AsSpan(written));
                    if (count == 0)
                    {
                        break;
                    }

                    written += count;
                }

                Require(deflate.ReadByte() == -1);
            }

            const int trailerSize = 2 * CrcBytes;
            Require(compressed.Length - input.Position >= trailerSize);
            var trailer = compressed.AsSpan((int)input.Position, trailerSize);
            input.Position += trailerSize;
            Require(BinaryPrimitives.ReadUInt32LittleEndian(trailer) == Checksum(result.AsSpan(memberStart, written - memberStart)));
            Require(BinaryPrimitives.ReadUInt32LittleEndian(trailer[CrcBytes..]) == (uint)(written - memberStart));
        }

        Require(written == expectedLength);
        return result;
    }

    /// <summary>Computes the gzip CRC32.</summary>
    /// <param name="data">Bytes to checksum.</param>
    /// <returns>CRC32.</returns>
    internal static uint Checksum(ReadOnlySpan<byte> data)
    {
        var crc = uint.MaxValue;
        foreach (var value in data)
        {
            crc = (crc >> ByteBits) ^ CrcTable[(byte)(crc ^ value)];
        }

        return ~crc;
    }

    /// <summary>Reads a gzip header and optional fields.</summary>
    /// <param name="input">Input stream.</param>
    /// <param name="compressed">Input bytes.</param>
    private static void ReadHeader(Stream input, byte[] compressed)
    {
        var start = (int)input.Position;
        Require(ReadByte(input) == MagicFirst);
        Require(ReadByte(input) == MagicSecond);
        Require(ReadByte(input) == DeflateMethod);
        var flags = ReadByte(input);
        Require((flags & ReservedFlags) == 0);
        for (var i = 0; i < HeaderRemainder; i++)
        {
            _ = ReadByte(input);
        }

        if ((flags & ExtraFlag) != 0)
        {
            var size = ReadByte(input) | (ReadByte(input) << ByteBits);
            for (var i = 0; i < size; i++)
            {
                _ = ReadByte(input);
            }
        }

        if ((flags & NameFlag) != 0)
        {
            SkipString(input);
        }

        if ((flags & CommentFlag) != 0)
        {
            SkipString(input);
        }

        if ((flags & HeaderCrcFlag) == 0)
        {
            return;
        }

        var crc = Checksum(compressed.AsSpan(start, (int)input.Position - start));
        var headerCrc = ReadByte(input) | (ReadByte(input) << ByteBits);
        Require((ushort)crc == headerCrc);
    }

    /// <summary>Builds the reflected IEEE CRC lookup table.</summary>
    /// <returns>One remainder per byte.</returns>
    private static uint[] BuildTable()
    {
        const uint polynomial = 0xEDB88320U;
        var table = new uint[byte.MaxValue + 1];
        for (var i = 0; i < table.Length; i++)
        {
            var crc = (uint)i;
            for (var bit = 0; bit < ByteBits; bit++)
            {
                crc = (crc >> 1) ^ (polynomial & (uint)-(int)(crc & 1));
            }

            table[i] = crc;
        }

        return table;
    }

    /// <summary>Reads one required byte.</summary>
    /// <param name="input">Input stream.</param>
    /// <returns>Byte value.</returns>
    private static int ReadByte(Stream input)
    {
        Span<byte> buffer = stackalloc byte[1];
        Require(input.Read(buffer) == buffer.Length);
        return buffer[0];
    }

    /// <summary>Skips a zero-terminated header string.</summary>
    /// <param name="input">Input stream.</param>
    private static void SkipString(Stream input)
    {
        int value;
        do
        {
            value = ReadByte(input);
        }
        while (value != 0);
    }

    /// <summary>Checks a gzip format condition.</summary>
    /// <param name="valid">Whether valid.</param>
    /// <exception cref="InvalidDataException">The gzip data is invalid.</exception>
    private static void Require(bool valid)
    {
        if (!valid)
        {
            throw new InvalidDataException("Invalid gzip page.");
        }
    }

    /// <summary>Prevents deflate from reading into the next member trailer.</summary>
    /// <param name="bytes">Input bytes.</param>
    private sealed class SingleByteStream(byte[] bytes) : MemoryStream(bytes, false)
    {
        /// <inheritdoc/>
        public override int Read(byte[] buffer, int offset, int count) => base.Read(buffer, offset, Math.Min(count, 1));

        /// <inheritdoc/>
        public override int Read(Span<byte> buffer) => base.Read(buffer[..Math.Min(buffer.Length, 1)]);
    }
}
