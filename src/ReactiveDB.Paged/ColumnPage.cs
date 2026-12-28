// Copyright (c) 2019-2026 Chris Pulman and contributors. All rights reserved.
// Chris Pulman and contributors licenses this file to you under the MIT license.
// See the LICENSE file in the project root for full license information.

using System.Buffers.Binary;
using System.Numerics;
using System.Runtime.CompilerServices;
using System.Runtime.InteropServices;
using System.Security.Cryptography;

namespace ReactiveDB.Paged;

/// <summary>Encodes and scans fixed-size column pages.</summary>
internal static class ColumnPage
{
    /// <summary>Size of an encoded page in bytes.</summary>
    internal const int PageSize = 16_384;

    /// <summary>Size of the fixed header in bytes.</summary>
    internal const int HeaderSize = 48;

    /// <summary>Byte offset of the ColumnsOffset field.</summary>
    private const int ColumnsOffset = 8;

    /// <summary>Byte offset of the PageNumberOffset field.</summary>
    private const int PageNumberOffset = 16;

    /// <summary>Byte offset of the MaximumOffset field.</summary>
    private const int MaximumOffset = 32;

    /// <summary>Byte offset of the MinimumOffset field.</summary>
    private const int MinimumOffset = 24;

    /// <summary>Byte offset of the RowsOffset field.</summary>
    private const int RowsOffset = 12;

    /// <summary>Byte offset of the VersionOffset field.</summary>
    private const int VersionOffset = 4;

    /// <summary>Byte offset of the ReservedOffset field.</summary>
    private const int ReservedOffset = 40;

    /// <summary>Maximum supported column count.</summary>
    private const int MaximumColumns = 64;

    /// <summary>Page format constant.</summary>
    private const int ChecksumSize = 32;

    /// <summary>Page format constant.</summary>
    private const uint Magic = 0x314C4F43;

    /// <summary>Page format constant.</summary>
    private const int Version = 1;

    /// <summary>Byte offset of the store identity, which earlier versions ignore as unused space.</summary>
    private const int TagOffset = PageSize - ChecksumSize - 24;

    /// <summary>Gets the marker of a page with a store identity.</summary>
    private static ReadOnlySpan<byte> Marker => "DBRXSTR1"u8;

    /// <summary>Performs the Capacity page operation.</summary>
    /// <param name="columns">Number of stored columns.</param>
    /// <returns>The maximum number of rows in one page.</returns>
    /// <exception cref="ArgumentOutOfRangeException">The column count is outside the supported range.</exception>
    internal static int Capacity(int columns)
    {
        ArgumentOutOfRangeException.ThrowIfLessThan(columns, 1);
        ArgumentOutOfRangeException.ThrowIfGreaterThan(columns, MaximumColumns);
        return (PageSize - HeaderSize - ChecksumSize) / (columns * sizeof(long));
    }

    /// <summary>Gets the rows that fit into a page together with a store identity.</summary>
    /// <param name="columns">Validated number of stored columns.</param>
    /// <returns>The maximum number of rows that a writer places in one page.</returns>
    internal static int WriteCapacity(int columns) => (TagOffset - HeaderSize) / (columns * sizeof(long));

    /// <summary>Reads the identity of the store that wrote a page.</summary>
    /// <param name="page">Verified page.</param>
    /// <returns>Store identity, or an empty value for a page of an earlier version.</returns>
    internal static Guid Store(ReadOnlySpan<byte> page)
    {
        var used = HeaderSize + (BinaryPrimitives.ReadInt32LittleEndian(page[ColumnsOffset..]) * BinaryPrimitives.ReadInt32LittleEndian(page[RowsOffset..]) * sizeof(long));
        var tag = page[TagOffset..(PageSize - ChecksumSize)];
        return used <= TagOffset && tag.StartsWith(Marker) ? new(tag[Marker.Length..]) : Guid.Empty;
    }

    /// <summary>Adds the store identity to an encoded page.</summary>
    /// <param name="page">Page with at most <see cref="WriteCapacity"/> rows.</param>
    /// <param name="store">Store identity.</param>
    internal static void Tag(Span<byte> page, Guid store)
    {
        Marker.CopyTo(page[TagOffset..]);
        _ = store.TryWriteBytes(page[(TagOffset + Marker.Length)..]);
        _ = SHA256.HashData(page[..(PageSize - ChecksumSize)], page[(PageSize - ChecksumSize)..]);
    }

    /// <summary>Performs the Encode page operation.</summary>
    /// <param name="pageNumber">Physical page number.</param>
    /// <param name="columns">Number of stored columns.</param>
    /// <param name="rows">Rows in strictly increasing key order.</param>
    /// <returns>A complete encoded page.</returns>
    /// <exception cref="ArgumentException">Rows have an invalid shape, count, or key order.</exception>
    /// <exception cref="ArgumentNullException">Rows are null.</exception>
    /// <exception cref="ArgumentOutOfRangeException">The page number or column count is invalid.</exception>
    internal static byte[] Encode(long pageNumber, int columns, IReadOnlyList<long[]> rows)
    {
        var capacity = Capacity(columns);
        ArgumentOutOfRangeException.ThrowIfNegative(pageNumber);
        ArgumentNullException.ThrowIfNull(rows);
        if (rows.Count == 0 || rows.Count > capacity)
        {
            throw new ArgumentException("A page must contain between one row and its capacity.", nameof(rows));
        }

        var page = new byte[PageSize];
        BinaryPrimitives.WriteUInt32LittleEndian(page, Magic);
        BinaryPrimitives.WriteInt32LittleEndian(page.AsSpan(VersionOffset), Version);
        BinaryPrimitives.WriteInt32LittleEndian(page.AsSpan(ColumnsOffset), columns);
        BinaryPrimitives.WriteInt32LittleEndian(page.AsSpan(RowsOffset), rows.Count);
        BinaryPrimitives.WriteInt64LittleEndian(page.AsSpan(PageNumberOffset), pageNumber);
        for (var row = 0; row < rows.Count; row++)
        {
            var values = rows[row];
            if (values is null || values.Length != columns)
            {
                throw new ArgumentException("Every row must have the configured number of columns.", nameof(rows));
            }

            if (row > 0 && values[0] <= rows[row - 1][0])
            {
                throw new ArgumentException("Keys must be strictly ascending.", nameof(rows));
            }

            for (var column = 0; column < columns; column++)
            {
                BinaryPrimitives.WriteInt64LittleEndian(page.AsSpan(HeaderSize + (((column * rows.Count) + row) * sizeof(long))), values[column]);
            }
        }

        BinaryPrimitives.WriteInt64LittleEndian(page.AsSpan(MinimumOffset), rows[0][0]);
        BinaryPrimitives.WriteInt64LittleEndian(page.AsSpan(MaximumOffset), rows[rows.Count - 1][0]);
        _ = SHA256.HashData(page.AsSpan(0, PageSize - ChecksumSize), page.AsSpan(PageSize - ChecksumSize));
        return page;
    }

    /// <summary>Performs the Validate page operation.</summary>
    /// <param name="page">Complete encoded page.</param>
    /// <param name="pageNumber">Expected physical page number.</param>
    /// <param name="columns">Expected number of columns.</param>
    /// <returns>The number of validated rows.</returns>
    /// <exception cref="InvalidDataException">The page fails structural or integrity validation.</exception>
    /// <exception cref="ArgumentOutOfRangeException">The expected column count is invalid.</exception>
    internal static int Validate(ReadOnlySpan<byte> page, long pageNumber, int columns)
    {
        var capacity = Capacity(columns);
        if (page.Length != PageSize || pageNumber < 0)
        {
            throw new InvalidDataException("Invalid page length or physical page number.");
        }

        Span<byte> checksum = stackalloc byte[ChecksumSize];
        _ = SHA256.HashData(page[..(PageSize - ChecksumSize)], checksum);
        if (!CryptographicOperations.FixedTimeEquals(checksum, page[(PageSize - ChecksumSize)..]))
        {
            throw new InvalidDataException("Page checksum mismatch.");
        }

        var count = ValidateHeader(page, pageNumber, columns, capacity);

        var previous = BinaryPrimitives.ReadInt64LittleEndian(page[HeaderSize..]);
        if (previous != BinaryPrimitives.ReadInt64LittleEndian(page[MinimumOffset..]))
        {
            throw new InvalidDataException("Page minimum does not match its keys.");
        }

        for (var row = 1; row < count; row++)
        {
            var current = BinaryPrimitives.ReadInt64LittleEndian(page[(HeaderSize + (row * sizeof(long)))..]);
            if (current <= previous)
            {
                throw new InvalidDataException("Page keys are not strictly ascending.");
            }

            previous = current;
        }

        if (previous != BinaryPrimitives.ReadInt64LittleEndian(page[MaximumOffset..]))
        {
            throw new InvalidDataException("Page maximum does not match its keys.");
        }

        return count;
    }

    /// <summary>Gets a zero-copy column view after validation.</summary>
    /// <param name="page">Previously validated encoded page.</param>
    /// <param name="column">Zero-based column number.</param>
    /// <returns>The values in the requested column.</returns>
    /// <exception cref="PlatformNotSupportedException">The machine is not little endian.</exception>
    /// <exception cref="ArgumentOutOfRangeException">The requested column does not exist.</exception>
    [MethodImpl(MethodImplOptions.AggressiveInlining)]
    internal static ReadOnlySpan<long> Values(ReadOnlySpan<byte> page, int column) => Values(page, column, BitConverter.IsLittleEndian);

    /// <summary>Gets a zero-copy view for the supplied machine byte order.</summary>
    /// <param name="page">Previously validated encoded page.</param>
    /// <param name="column">Zero-based column number.</param>
    /// <param name="isLittleEndian">Whether the machine interprets integers in little-endian order.</param>
    /// <returns>The values in the requested column.</returns>
    /// <exception cref="PlatformNotSupportedException">The machine is not little endian.</exception>
    /// <exception cref="ArgumentOutOfRangeException">The requested column does not exist.</exception>
    internal static ReadOnlySpan<long> Values(ReadOnlySpan<byte> page, int column, bool isLittleEndian)
    {
        if (!isLittleEndian)
        {
            throw new PlatformNotSupportedException("Zero-copy column views require a little-endian machine.");
        }

        var columns = BinaryPrimitives.ReadInt32LittleEndian(page[ColumnsOffset..]);
        ArgumentOutOfRangeException.ThrowIfNegative(column);
        ArgumentOutOfRangeException.ThrowIfGreaterThanOrEqual(column, columns);
        var rows = BinaryPrimitives.ReadInt32LittleEndian(page[RowsOffset..]);
        return MemoryMarshal.Cast<byte, long>(page.Slice(HeaderSize + (column * rows * sizeof(long)), rows * sizeof(long)));
    }

    /// <summary>Performs the CountAtLeast page operation.</summary>
    /// <param name="values">Values to scan.</param>
    /// <param name="threshold">Inclusive lower bound.</param>
    /// <returns>The number of values at least equal to the threshold.</returns>
    internal static int CountAtLeast(ReadOnlySpan<long> values, long threshold)
    {
        var count = 0;
        var index = 0;
        if (Vector.IsHardwareAccelerated)
        {
            var target = new Vector<long>(threshold);
            var totals = Vector<long>.Zero;
            for (; index <= values.Length - Vector<long>.Count; index += Vector<long>.Count)
            {
                var matches = Vector.GreaterThanOrEqual(new(values.Slice(index, Vector<long>.Count)), target);
                totals -= matches;
            }

            count = (int)Vector.Sum(totals);
        }

        for (; index < values.Length; index++)
        {
            if (values[index] >= threshold)
            {
                count++;
            }
        }

        return count;
    }

    /// <summary>Checks format fields and obtains the row count.</summary>
    /// <param name="page">Encoded page.</param>
    /// <param name="pageNumber">Expected physical page number.</param>
    /// <param name="columns">Expected number of columns.</param>
    /// <param name="capacity">Maximum row count.</param>
    /// <returns>The encoded row count.</returns>
    /// <exception cref="InvalidDataException">A header field is invalid.</exception>
    private static int ValidateHeader(ReadOnlySpan<byte> page, long pageNumber, int columns, int capacity)
    {
        var count = BinaryPrimitives.ReadInt32LittleEndian(page[RowsOffset..]);
        if (BinaryPrimitives.ReadUInt32LittleEndian(page) != Magic
            || BinaryPrimitives.ReadInt32LittleEndian(page[VersionOffset..]) != Version
            || BinaryPrimitives.ReadInt32LittleEndian(page[ColumnsOffset..]) != columns
            || BinaryPrimitives.ReadInt64LittleEndian(page[PageNumberOffset..]) != pageNumber
            || BinaryPrimitives.ReadInt64LittleEndian(page[ReservedOffset..]) != 0
            || count < 1 || count > capacity)
        {
            throw new InvalidDataException("Invalid page header.");
        }

        return count;
    }
}
