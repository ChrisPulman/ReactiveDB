// Copyright (c) 2019-2026 Chris Pulman and contributors. All rights reserved.
// Chris Pulman and contributors licenses this file to you under the MIT license.
// See the LICENSE file in the project root for full license information.

using System.Buffers.Binary;

namespace ReactiveDB;

/// <summary>Traverses rowid table b-trees and overflow chains.</summary>
public sealed partial class SqliteSnapshot
{
    /// <summary>Detects page cycles and limits visited-page memory.</summary>
    /// <param name="visited">Visited input.</param>
    /// <param name="page">Page input.</param>
    /// <exception cref="InvalidDataException">Snapshot fields or record boundaries are invalid.</exception>
    private static void Visit(HashSet<uint> visited, uint page)
    {
        if (visited.Count >= MaximumVisitedPages || !visited.Add(page))
        {
            throw new InvalidDataException("SQLite page cycle, duplicate page, or traversal limit.");
        }
    }

    /// <summary>Reads the cell-content start, including the 65536 sentinel.</summary>
    /// <param name="page">Page input.</param>
    /// <param name="start">Start input.</param>
    /// <returns>Cell region offset.</returns>
    private static int CellContentStart(byte[] page, int start)
    {
        var value = BinaryPrimitives.ReadUInt16BigEndian(page.AsSpan(start + CellContentOffset));
        return value == 0 ? MaximumPageSize : value;
    }

    /// <summary>Iteratively traverses table leaves in rowid order.</summary>
    /// <param name="root">Root input.</param>
    /// <param name="cancellationToken">CancellationToken input.</param>
    /// <param name="range">Optional rowid interval.</param>
    /// <returns>Rows in signed rowid order.</returns>
    /// <exception cref="InvalidDataException">Snapshot fields or record boundaries are invalid.</exception>
    private IAsyncEnumerable<SqliteRow> ReadTreeAsync(uint root, CancellationToken cancellationToken, RowRange? range = null)
    {
        return Core();

        async IAsyncEnumerable<SqliteRow> Core()
        {
            var pending = new Stack<(uint Page, int Depth)>();
            var visited = new HashSet<uint>();
            pending.Push((root, 0));
            long? previous = null;
            while (pending.TryPop(out var next))
            {
                cancellationToken.ThrowIfCancellationRequested();
                if (next.Depth > MaximumDepth)
                {
                    throw new InvalidDataException("SQLite tree exceeds the depth limit.");
                }

                Visit(visited, next.Page);
                var page = await ReadPageAsync(next.Page, cancellationToken).ConfigureAwait(false);
                var start = next.Page == 1 ? HeaderBytes : 0;
                var count = ValidateTreePage(page, start);
                if (page[start] == TableInterior)
                {
                    PushChildren(page, start, count, next.Depth, pending, range);
                    continue;
                }

                await foreach (var row in ReadLeafAsync(page, start, count, visited, range, cancellationToken).ConfigureAwait(false))
                {
                    if (previous.HasValue && row.RowId <= previous.Value)
                    {
                        throw new InvalidDataException("SQLite rowids are not strictly ordered.");
                    }

                    previous = row.RowId;
                    yield return row;
                }
            }
        }
    }

    /// <summary>Checks the table-page header and pointer region.</summary>
    /// <param name="page">Page input.</param>
    /// <param name="start">Start input.</param>
    /// <returns>Number of cells.</returns>
    /// <exception cref="InvalidDataException">Snapshot fields or record boundaries are invalid.</exception>
    /// <exception cref="NotSupportedException">The storage layout is unsupported.</exception>
    private int ValidateTreePage(byte[] page, int start)
    {
        var kind = page[start];
        if (kind is IndexInterior or IndexLeaf)
        {
            throw new NotSupportedException("Use ReadWithoutRowIdAsync for tables stored as index b-trees.");
        }

        if (kind is not TableInterior and not TableLeaf)
        {
            throw new InvalidDataException("Invalid SQLite table page type.");
        }

        var headerSize = kind == TableInterior ? InteriorHeaderBytes : LeafHeaderBytes;
        var count = BinaryPrimitives.ReadUInt16BigEndian(page.AsSpan(start + CellCountOffset));
        var pointerEnd = start + headerSize + (count * sizeof(ushort));
        var contentStart = CellContentStart(page, start);
        if (pointerEnd > _usable || contentStart < pointerEnd || contentStart > _usable)
        {
            throw new InvalidDataException("Invalid SQLite cell pointer array.");
        }

        return count;
    }

    /// <summary>Adds interior children in reverse order to the traversal stack.</summary>
    /// <param name="page">Page input.</param>
    /// <param name="start">Start input.</param>
    /// <param name="count">Count input.</param>
    /// <param name="depth">Depth input.</param>
    /// <param name="pending">Pending input.</param>
    /// <param name="range">Optional rowid interval.</param>
    private void PushChildren(byte[] page, int start, int count, int depth, Stack<(uint Page, int Depth)> pending, RowRange? range)
    {
        var contentStart = CellContentStart(page, start);
        var first = range.HasValue ? LowerBound(page, start, count, range.Value.Minimum) : 0;
        var last = range.HasValue ? LowerBound(page, start, count, range.Value.Maximum) : count;
        if (last == count)
        {
            pending.Push((BinaryPrimitives.ReadUInt32BigEndian(page.AsSpan(start + RightChildOffset)), depth + 1));
            last--;
        }

        for (var i = last; i >= first; i--)
        {
            var offset = CellOffset(page, start + InteriorHeaderBytes + (i * sizeof(ushort)), contentStart);
            Require(offset, sizeof(uint), _usable);
            var child = BinaryPrimitives.ReadUInt32BigEndian(page.AsSpan(offset));
            offset += sizeof(uint);
            _ = ReadVarint(page, ref offset, _usable);
            pending.Push((child, depth + 1));
        }
    }

    /// <summary>Decodes cells from one table leaf.</summary>
    /// <param name="page">Page input.</param>
    /// <param name="start">Start input.</param>
    /// <param name="count">Count input.</param>
    /// <param name="visited">Visited input.</param>
    /// <param name="range">Optional rowid interval.</param>
    /// <param name="cancellationToken">CancellationToken input.</param>
    /// <returns>Leaf rows.</returns>
    /// <exception cref="InvalidDataException">Snapshot fields or record boundaries are invalid.</exception>
    private IAsyncEnumerable<SqliteRow> ReadLeafAsync(
        byte[] page,
        int start,
        int count,
        HashSet<uint> visited,
        RowRange? range,
        CancellationToken cancellationToken)
    {
        return Core();

        async IAsyncEnumerable<SqliteRow> Core()
        {
            var contentStart = CellContentStart(page, start);
            var first = range.HasValue ? LowerBound(page, start, count, range.Value.Minimum) : 0;
            for (var i = first; i < count; i++)
            {
                cancellationToken.ThrowIfCancellationRequested();
                var offset = CellOffset(page, start + LeafHeaderBytes + (i * sizeof(ushort)), contentStart);
                var length = ReadVarint(page, ref offset, _usable);
                var rowid = unchecked((long)ReadVarint(page, ref offset, _usable));
                if (range.HasValue && rowid > range.Value.Maximum)
                {
                    yield break;
                }

                if (length > MaximumRecordBytes)
                {
                    throw new InvalidDataException("SQLite record exceeds the allocation limit.");
                }

                var payload = await ReadPayloadAsync(page, offset, (int)length, visited, false, cancellationToken).ConfigureAwait(false);
                yield return new SqliteRow(rowid, DecodeRecord(payload.Span));
            }
        }
    }

    /// <summary>Copies table or index payload bytes and follows the exact overflow chain.</summary>
    /// <param name="page">Page input.</param>
    /// <param name="offset">Offset input.</param>
    /// <param name="length">Length input.</param>
    /// <param name="visited">Visited input.</param>
    /// <param name="index">Whether the cell belongs to an index b-tree.</param>
    /// <param name="cancellationToken">CancellationToken input.</param>
    /// <returns>Complete record payload.</returns>
    /// <exception cref="InvalidDataException">Snapshot fields or record boundaries are invalid.</exception>
    private async ValueTask<ReadOnlyMemory<byte>> ReadPayloadAsync(byte[] page, int offset, int length, HashSet<uint> visited, bool index, CancellationToken cancellationToken)
    {
        var local = LocalPayloadLength(length, index);
        Require(offset, local, _usable);
        if (local == length)
        {
            return page.AsMemory(offset, length);
        }

        Require(offset + local, sizeof(uint), _usable);
        var payload = new byte[length];
        page.AsSpan(offset, local).CopyTo(payload);
        var overflow = BinaryPrimitives.ReadUInt32BigEndian(page.AsSpan(offset + local));
        var written = local;
        while (written < length)
        {
            Visit(visited, overflow);
            var extra = await ReadPageAsync(overflow, cancellationToken).ConfigureAwait(false);
            overflow = BinaryPrimitives.ReadUInt32BigEndian(extra);
            var take = Math.Min(_usable - sizeof(uint), length - written);
            extra.AsSpan(sizeof(uint), take).CopyTo(payload.AsSpan(written));
            written += take;
        }

        if (overflow != 0)
        {
            throw new InvalidDataException("SQLite overflow chain exceeds its payload.");
        }

        return payload;
    }

    /// <summary>Computes the format-defined table or index local payload length.</summary>
    /// <param name="length">Length input.</param>
    /// <param name="index">Whether the cell belongs to an index b-tree.</param>
    /// <returns>Local payload byte count.</returns>
    private int LocalPayloadLength(int length, bool index)
    {
        var maximum = index ? ((_usable - InteriorHeaderBytes) * MaximumFraction / PayloadFractionDenominator) - MinimumPayloadAdjustment : _usable - MaximumPayloadAdjustment;
        if (length <= maximum)
        {
            return length;
        }

        var minimum = ((_usable - InteriorHeaderBytes) * MinimumFraction / PayloadFractionDenominator) - MinimumPayloadAdjustment;
        var local = minimum + ((length - minimum) % (_usable - sizeof(uint)));
        return local > maximum ? minimum : local;
    }

    /// <summary>Checks one cell offset against the content region.</summary>
    /// <param name="page">Page input.</param>
    /// <param name="pointer">Pointer input.</param>
    /// <param name="minimum">Minimum input.</param>
    /// <returns>Validated cell offset.</returns>
    /// <exception cref="InvalidDataException">Snapshot fields or record boundaries are invalid.</exception>
    private int CellOffset(byte[] page, int pointer, int minimum)
    {
        var offset = BinaryPrimitives.ReadUInt16BigEndian(page.AsSpan(pointer));
        if (offset < minimum || offset >= _usable)
        {
            throw new InvalidDataException("SQLite cell offset is outside the cell region.");
        }

        return offset;
    }
}
