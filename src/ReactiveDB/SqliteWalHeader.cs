// Copyright (c) 2019-2026 Chris Pulman and contributors. All rights reserved.
// Chris Pulman and contributors licenses this file to you under the MIT license.
// See the LICENSE file in the project root for full license information.

using System.Buffers.Binary;

namespace ReactiveDB;

/// <summary>Validated SQLite write-ahead log header metadata.</summary>
internal readonly record struct SqliteWalHeader
{
    /// <summary>Initializes a new instance of the <see cref="SqliteWalHeader"/> struct.</summary>
    /// <param name="bigEndian">Whether checksum input uses big-endian words.</param>
    /// <param name="salt">Combined header salts.</param>
    /// <param name="checksum">Checksum state after the header.</param>
    private SqliteWalHeader(bool bigEndian, ulong salt, SqliteWalChecksum checksum)
    {
        BigEndian = bigEndian;
        Salt = salt;
        Checksum = checksum;
    }

    /// <summary>Gets a value indicating whether checksum input uses big-endian words.</summary>
    internal bool BigEndian { get; }

    /// <summary>Gets the two salts as one big-endian value.</summary>
    internal ulong Salt { get; }

    /// <summary>Gets the checksum state after the header.</summary>
    internal SqliteWalChecksum Checksum { get; }

    /// <summary>Validates and parses a WAL header.</summary>
    /// <param name="header">The complete 32-byte WAL header.</param>
    /// <param name="pageSize">The expected database page size.</param>
    /// <returns>The validated metadata and initial checksum state.</returns>
    /// <exception cref="InvalidDataException">The header or page size is invalid.</exception>
    internal static SqliteWalHeader Parse(ReadOnlySpan<byte> header, int pageSize)
    {
        const int headerSize = 32;
        const int versionOffset = 4;
        const int pageSizeOffset = 8;
        const int saltOffset = 16;
        const int checksumOffset = 24;
        const int minimum = 512;
        const int maximum = 65_536;
        const uint version = 3_007_000;
        if (header.Length != headerSize)
        {
            throw new InvalidDataException("Invalid SQLite WAL header length.");
        }

        var magic = BinaryPrimitives.ReadUInt32BigEndian(header);
        if (magic is not (0x377f0682 or 0x377f0683))
        {
            throw new InvalidDataException("Invalid SQLite WAL magic number.");
        }

        if (BinaryPrimitives.ReadUInt32BigEndian(header[versionOffset..]) != version)
        {
            throw new InvalidDataException("Invalid SQLite WAL format version.");
        }

        if (pageSize is < minimum or > maximum || (pageSize & (pageSize - 1)) != 0
            || BinaryPrimitives.ReadUInt32BigEndian(header[pageSizeOffset..]) != (uint)pageSize)
        {
            throw new InvalidDataException("Invalid SQLite WAL page size.");
        }

        var bigEndian = magic == 0x377f0683;
        var checksum = default(SqliteWalChecksum);
        checksum.Append(header[..checksumOffset], bigEndian);
        if (!checksum.Matches(header[checksumOffset..]))
        {
            throw new InvalidDataException("Invalid SQLite WAL header checksum.");
        }

        return new(bigEndian, BinaryPrimitives.ReadUInt64BigEndian(header[saltOffset..]), checksum);
    }
}
