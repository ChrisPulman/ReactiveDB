// Copyright (c) 2019-2026 Chris Pulman and contributors. All rights reserved.
// Chris Pulman and contributors licenses this file to you under the MIT license.
// See the LICENSE file in the project root for full license information.

using System.Buffers.Binary;
using System.Runtime.CompilerServices;

namespace ReactiveDB;

/// <summary>Streams physical index records, including separators in interior pages.</summary>
public sealed partial class SqliteSnapshot
{
    /// <summary>Walks index pages in primary key order.</summary>
    /// <param name="root">Index root page.</param>
    /// <param name="token">Read cancellation.</param>
    /// <param name="bounds">Optional initial seek and ordering.</param>
    /// <returns>Physical index records.</returns>
    /// <exception cref="InvalidDataException">A page reference or tree depth is invalid.</exception>
    internal async IAsyncEnumerable<IReadOnlyList<object?>> ReadIndexPagesAsync(uint root, [EnumeratorCancellation] CancellationToken token, SqliteSeekBounds? bounds = null)
    {
        var occupied = new uint[(_usable + IndexWordBits - 1) / IndexWordBits];
        var parents = new Stack<(byte[] Page, int Count, int Slot, int Depth)>();
        var visited = new HashSet<uint> { 1 };
        var next = root;
        var depth = 0;
        while (true)
        {
            token.ThrowIfCancellationRequested();
            if (depth > MaximumDepth)
            {
                throw new InvalidDataException("SQLite index exceeds the depth limit.");
            }

            Visit(visited, next);
            var page = await ReadPageAsync(next, token).ConfigureAwait(false);
            var count = ValidateIndexPage(page, depth == 0, occupied);
            var start = bounds is null ? 0 : await SeekSlotAsync(page, count, bounds, token).ConfigureAwait(false);
            if (page[0] == IndexInterior)
            {
                next = Descend(page, count, start, depth);
                depth++;
                continue;
            }

            bounds = null;
            for (var i = start; i < count; i++)
            {
                var offset = IndexOffset(page, LeafHeaderBytes, i);
                yield return await ReadIndexCellAsync(page, offset, visited, token).ConfigureAwait(false);
            }

            if (!parents.TryPop(out var parent))
            {
                yield break;
            }

            var cell = IndexOffset(parent.Page, InteriorHeaderBytes, parent.Slot);
            yield return await ReadIndexCellAsync(parent.Page, cell + sizeof(uint), visited, token).ConfigureAwait(false);
            depth = parent.Depth + 1;
            next = Descend(parent.Page, parent.Count, parent.Slot + 1, parent.Depth);
        }

        uint Descend(byte[] bytes, int total, int slot, int level)
        {
            if (slot == total)
            {
                return BinaryPrimitives.ReadUInt32BigEndian(bytes.AsSpan(RightChildOffset));
            }

            parents.Push((bytes, total, slot, level));
            return BinaryPrimitives.ReadUInt32BigEndian(bytes.AsSpan(IndexOffset(bytes, InteriorHeaderBytes, slot)));
        }
    }

    /// <summary>Reads a validated cell pointer.</summary>
    /// <param name="bytes">Index page.</param>
    /// <param name="header">Header size.</param>
    /// <param name="slot">Cell position.</param>
    /// <returns>Byte offset.</returns>
    [MethodImpl(MethodImplOptions.AggressiveInlining)]
    private static int IndexOffset(byte[] bytes, int header, int slot) =>
        BinaryPrimitives.ReadUInt16BigEndian(bytes.AsSpan(header + (slot * sizeof(ushort))));

    /// <summary>Walks each left subtree before its parent record, then visits the rightmost subtree.</summary>
    /// <param name="tableName">Source table name.</param>
    /// <param name="token">Read cancellation.</param>
    /// <returns>Physical records in primary key order.</returns>
    /// <exception cref="InvalidDataException">A page reference or tree depth is invalid.</exception>
    private async IAsyncEnumerable<IReadOnlyList<object?>> ReadIndexTreeAsync(string tableName, [EnumeratorCancellation] CancellationToken token)
    {
        var entry = await ResolveTableAsync(tableName, token).ConfigureAwait(false);
        await foreach (var row in ReadIndexPagesAsync(entry.RootPage, token).ConfigureAwait(false))
        {
            yield return row;
        }
    }

    /// <summary>Decodes a validated index key after any child pointer.</summary>
    /// <param name="page">Current page.</param>
    /// <param name="offset">Payload size varint position.</param>
    /// <param name="visited">All tree and overflow pages used by this cursor.</param>
    /// <param name="token">Query cancellation.</param>
    /// <returns>Primary key fields followed by remaining columns.</returns>
    private async ValueTask<IReadOnlyList<object?>> ReadIndexCellAsync(byte[] page, int offset, HashSet<uint> visited, CancellationToken token)
    {
        token.ThrowIfCancellationRequested();
        var cell = IndexPayload(page, offset);
        var record = await ReadPayloadAsync(page, cell.Offset, cell.Length, visited, true, token).ConfigureAwait(false);
        return DecodeRecord(record.Span);
    }
}
