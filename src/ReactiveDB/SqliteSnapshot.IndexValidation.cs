// Copyright (c) 2019-2026 Chris Pulman and contributors. All rights reserved.
// Chris Pulman and contributors licenses this file to you under the MIT license.
// See the LICENSE file in the project root for full license information.

using System.Buffers.Binary;

namespace ReactiveDB;

/// <summary>Validates index b-tree page boundaries.</summary>
public sealed partial class SqliteSnapshot
{
    /// <summary>Page positions represented by a single occupancy word.</summary>
    private const int IndexWordBits = 32;

    /// <summary>Marks a half-open byte range one occupancy word at a time.</summary>
    /// <param name="occupied">Page occupancy bitmap.</param>
    /// <param name="start">First byte.</param>
    /// <param name="end">Exclusive end.</param>
    /// <exception cref="InvalidDataException">Two page regions overlap.</exception>
    private static void MarkRange(Span<uint> occupied, int start, int end)
    {
        while (start < end)
        {
            var slot = start / IndexWordBits;
            var shift = start % IndexWordBits;
            var width = Math.Min(end - start, IndexWordBits - shift);
            var mask = (uint.MaxValue >> (IndexWordBits - width)) << shift;
            if ((occupied[slot] & mask) != 0)
            {
                throw new InvalidDataException("Overlapping SQLite index page regions.");
            }

            occupied[slot] |= mask;
            start += width;
        }
    }

    /// <summary>Checks an index page and all locally stored cell extents.</summary>
    /// <param name="page">Complete database page.</param>
    /// <param name="root">Whether this is the requested root.</param>
    /// <param name="occupied">Cursor-local scratch bitmap.</param>
    /// <returns>The number of cells.</returns>
    /// <exception cref="NotSupportedException">The root uses table storage.</exception>
    /// <exception cref="InvalidDataException">The page is malformed.</exception>
    private int ValidateIndexPage(byte[] page, bool root, uint[] occupied)
    {
        var kind = page[0];
        if (root && IsTable(kind))
        {
            throw new NotSupportedException("The requested root uses table b-tree storage.");
        }

        if (!IsIndex(kind))
        {
            throw new InvalidDataException("Invalid SQLite index page type.");
        }

        var header = kind == IndexInterior ? InteriorHeaderBytes : LeafHeaderBytes;
        var count = BinaryPrimitives.ReadUInt16BigEndian(page.AsSpan(CellCountOffset));
        var end = header + (count * sizeof(ushort));
        var content = CellContentStart(page, 0);
        const int fragments = 7;
        const int maximumFragments = 60;
        if (content < end || content > _usable || page[fragments] > maximumFragments || (kind == IndexInterior && count == 0))
        {
            throw new InvalidDataException("Invalid SQLite index page header.");
        }

        ValidateIndexCells(page, kind, header, content, count, occupied);
        return count;

        static bool IsIndex(byte type) => type is IndexInterior or IndexLeaf;

        static bool IsTable(byte type) => type is TableInterior or TableLeaf;
    }

    /// <summary>Checks each physical cell lies in the content area and occupies distinct bytes.</summary>
    /// <param name="page">Complete page.</param>
    /// <param name="kind">Index page type.</param>
    /// <param name="header">Pointer array start.</param>
    /// <param name="content">Cell region start.</param>
    /// <param name="count">Cell count.</param>
    /// <param name="occupied">Reusable occupancy bitmap.</param>
    /// <exception cref="InvalidDataException">Freeblock offset or cell extent is invalid.</exception>
    private void ValidateIndexCells(byte[] page, byte kind, int header, int content, int count, Span<uint> occupied)
    {
        occupied.Clear();
        MarkFreeBlocks(page, content, occupied);
        for (var i = 0; i < count; i++)
        {
            var start = CellOffset(page, header + (i * sizeof(ushort)), content);
            var offset = start;
            if (kind == IndexInterior)
            {
                Require(offset, sizeof(uint), _usable);
                offset += sizeof(uint);
            }

            var payload = IndexPayload(page, offset);
            var local = LocalPayloadLength(payload.Length, true);
            var cellEnd = payload.Offset + local + (local < payload.Length ? sizeof(uint) : 0);
            Require(start, cellEnd - start, _usable);
            MarkRange(occupied, start, cellEnd);
        }
    }

    /// <summary>Validates the increasing freeblock chain before accepting any live cells.</summary>
    /// <param name="page">Source page.</param>
    /// <param name="minimum">First valid block offset.</param>
    /// <param name="occupied">Page occupancy bitmap.</param>
    /// <exception cref="InvalidDataException">A block is truncated, out of order or too short.</exception>
    private void MarkFreeBlocks(byte[] page, int minimum, Span<uint> occupied)
    {
        var free = BinaryPrimitives.ReadUInt16BigEndian(page.AsSpan(1));
        while (free != 0)
        {
            if (free < minimum)
            {
                throw new InvalidDataException("Invalid SQLite freeblock order.");
            }

            Require(free, sizeof(uint), _usable);
            var size = BinaryPrimitives.ReadUInt16BigEndian(page.AsSpan(free + sizeof(ushort)));
            if (size < sizeof(uint))
            {
                throw new InvalidDataException("Invalid SQLite freeblock length.");
            }

            Require(free, size, _usable);
            minimum = free + size;
            MarkRange(occupied, free, minimum);
            free = BinaryPrimitives.ReadUInt16BigEndian(page.AsSpan(free));
        }
    }

    /// <summary>Reads a bounded index payload size.</summary>
    /// <param name="page">Database page containing the cell.</param>
    /// <param name="offset">Offset after any child pointer.</param>
    /// <returns>Payload start and total length.</returns>
    /// <exception cref="InvalidDataException">The size is truncated or excessive.</exception>
    private (int Offset, int Length) IndexPayload(byte[] page, int offset)
    {
        var length = ReadVarint(page, ref offset, _usable);
        if (length > MaximumRecordBytes)
        {
            throw new InvalidDataException("SQLite record exceeds the allocation limit.");
        }

        return (offset, (int)length);
    }
}
