// Copyright (c) 2019-2026 Chris Pulman and contributors. All rights reserved.
// Chris Pulman and contributors licenses this file to you under the MIT license.
// See the LICENSE file in the project root for full license information.

using System.Buffers.Binary;
using System.Text;

namespace ReactiveDB;

/// <summary>Validates snapshot header fields before page access.</summary>
public sealed partial class SqliteSnapshot
{
    /// <summary>Validates page layout and standalone file versions.</summary>
    /// <param name="header">Header input.</param>
    /// <param name="version">Required file read and write version.</param>
    /// <returns>Page size.</returns>
    /// <exception cref="InvalidDataException">Snapshot fields or record boundaries are invalid.</exception>
    /// <exception cref="NotSupportedException">The storage layout is unsupported.</exception>
    private static int ValidateLayout(byte[] header, byte version = 1)
    {
        if (!header.AsSpan(0, SignatureBytes).SequenceEqual("SQLite format 3\0"u8))
        {
            throw new InvalidDataException("Invalid SQLite signature.");
        }

        var size = (int)BinaryPrimitives.ReadUInt16BigEndian(header.AsSpan(PageSizeOffset));
        size = size == 1 ? MaximumPageSize : size;
        ValidatePageSize(size, header[ReservedOffset]);
        ValidateFractions(header);
        if (header[WriteVersionOffset] != version || header[ReadVersionOffset] != version)
        {
            throw new NotSupportedException("The SQLite file mode does not match the requested snapshot mode.");
        }

        return size;
    }

    /// <summary>Checks page-size constraints.</summary>
    /// <param name="size">Size input.</param>
    /// <param name="reserved">Reserved input.</param>
    /// <exception cref="InvalidDataException">Snapshot fields or record boundaries are invalid.</exception>
    private static void ValidatePageSize(int size, int reserved)
    {
        if (size is < MinimumPageSize or > MaximumPageSize || (size & (size - 1)) != 0 || size - reserved < MinimumUsableSize)
        {
            throw new InvalidDataException("Invalid SQLite page size.");
        }
    }

    /// <summary>Checks the fixed SQLite payload fractions.</summary>
    /// <param name="header">Header input.</param>
    /// <exception cref="InvalidDataException">Snapshot fields or record boundaries are invalid.</exception>
    private static void ValidateFractions(byte[] header)
    {
        if (header[MaximumFractionOffset] != MaximumFraction || header[MinimumFractionOffset] != MinimumFraction || header[LeafFractionOffset] != MinimumFraction)
        {
            throw new InvalidDataException("Invalid SQLite payload fractions.");
        }
    }

    /// <summary>Checks the length and authoritative page count.</summary>
    /// <param name="header">Header input.</param>
    /// <param name="length">Length input.</param>
    /// <param name="size">Size input.</param>
    /// <returns>Page count.</returns>
    /// <exception cref="InvalidDataException">Snapshot fields or record boundaries are invalid.</exception>
    private static uint ValidateLength(byte[] header, long length, int size)
    {
        if (length % size != 0 || length / size is < 1 or > uint.MaxValue - 1)
        {
            throw new InvalidDataException("Invalid SQLite file length.");
        }

        var pages = (uint)(length / size);
        var declared = BinaryPrimitives.ReadUInt32BigEndian(header.AsSpan(PageCountOffset));
        var counter = BinaryPrimitives.ReadUInt32BigEndian(header.AsSpan(ChangeCounterOffset));
        var validFor = BinaryPrimitives.ReadUInt32BigEndian(header.AsSpan(VersionValidOffset));
        if (declared != 0 && counter == validFor && declared != pages)
        {
            throw new InvalidDataException("SQLite page count does not match snapshot length.");
        }

        return pages;
    }

    /// <summary>Checks schema version and obtains strict text decoding.</summary>
    /// <param name="header">Header input.</param>
    /// <returns>Strict text decoder.</returns>
    /// <exception cref="InvalidDataException">Snapshot fields or record boundaries are invalid.</exception>
    /// <exception cref="NotSupportedException">The storage layout is unsupported.</exception>
    private static (Encoding Text, bool Legacy) ReadEncoding(byte[] header)
    {
        var format = BinaryPrimitives.ReadUInt32BigEndian(header.AsSpan(SchemaFormatOffset));
        if (format is < 1 or > LatestSchemaFormat)
        {
            throw new NotSupportedException("Unsupported SQLite schema format.");
        }

        return (BinaryPrimitives.ReadUInt32BigEndian(header.AsSpan(EncodingOffset)) switch
        {
            Utf8Code => new UTF8Encoding(false, true),
            Utf16LeCode => new UnicodeEncoding(false, false, true),
            Utf16BeCode => new UnicodeEncoding(true, false, true),
            _ => throw new InvalidDataException("Invalid SQLite text encoding."),
        }, format < LatestSchemaFormat);
    }
}
