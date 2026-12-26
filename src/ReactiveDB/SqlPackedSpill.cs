// Copyright (c) 2019-2026 Chris Pulman and contributors. All rights reserved.
// Chris Pulman and contributors licenses this file to you under the MIT license.
// See the LICENSE file in the project root for full license information.

using System.Buffers.Binary;
using System.Runtime.CompilerServices;

namespace ReactiveDB;

/// <summary>Packs length-prefixed SQL rows into bounded, checksummed spill blocks.</summary>
/// <param name="resources">Owning query account.</param>
/// <param name="maxBlockBytes">Block capacity included in the caller's workspace reservation.</param>
internal sealed class SqlPackedSpill(SqlQueryResources resources, int maxBlockBytes) : IDisposable
{
    /// <summary>Query-owned storage.</summary>
    private readonly SqlSpillFile _file = new(resources, maxBlockBytes);

    /// <summary>Buffer for the next block.</summary>
    private byte[]? _block = new byte[maxBlockBytes];

    /// <summary>Number of bytes written into the current block.</summary>
    private int _used;

    /// <inheritdoc/>
    [MethodImpl(MethodImplOptions.AggressiveInlining)]
    public void Dispose() => _file.Dispose();

    /// <summary>Appends a row. Only independent readers may be suspended.</summary>
    /// <param name="entry">Row to pack.</param>
    /// <param name="token">Statement cancellation.</param>
    /// <exception cref="InvalidOperationException">A row exceeds the spill block capacity.</exception>
    internal void Append(SqlSortEntry entry, CancellationToken token)
    {
        token.ThrowIfCancellationRequested();
        var bytes = SqlSortEntryCodec.Encode(entry);
        var size = checked(sizeof(int) + bytes.Length);
        if (size > maxBlockBytes)
        {
            throw new InvalidOperationException("A packed spill row exceeds query_memory_bytes.");
        }

        var block = _block!;
        if (size > block.Length - _used)
        {
            Flush(token);
        }

        BinaryPrimitives.WriteInt32LittleEndian(block.AsSpan(_used), bytes.Length);
        bytes.CopyTo(block.AsSpan(_used + sizeof(int)));
        _used += size;
    }

    /// <summary>Replays the file from the beginning in append order.</summary>
    /// <param name="token">Statement cancellation.</param>
    /// <returns>Rows from validated spill blocks.</returns>
    internal IEnumerable<SqlSortEntry> Read(CancellationToken token)
    {
        _file.Rewind();
        while (_file.ReadBlock(token) is { } block)
        {
            foreach (var entry in ReadEntries(block, block.Length, token))
            {
                yield return entry;
            }
        }

        foreach (var entry in ReadEntries(_block!, _used, token))
        {
            yield return entry;
        }
    }

    /// <summary>Finishes a nonempty sorted run and releases its writer buffer.</summary>
    /// <param name="token">Statement cancellation.</param>
    internal void Seal(CancellationToken token)
    {
        Flush(token);
        _block = null;
    }

    /// <summary>Follows complete blocks and newly appended rows with an independent cursor.</summary>
    /// <param name="token">Statement cancellation.</param>
    /// <returns>Rows in physical block order.</returns>
    internal IEnumerable<SqlSortEntry> ReadIndependent(CancellationToken token)
    {
        long position = 0;
        while (true)
        {
            if (_used != 0)
            {
                Flush(token);
            }

            if (_file.ReadBlockAt(ref position, token) is not { } block)
            {
                yield break;
            }

            foreach (var entry in ReadEntries(block, block.Length, token))
            {
                yield return entry;
            }
        }
    }

    /// <summary>Decodes each row in a checked disk block or the append buffer.</summary>
    /// <param name="block">Packed storage.</param>
    /// <param name="used">Written length.</param>
    /// <param name="token">Statement cancellation.</param>
    /// <returns>Rows in physical block order.</returns>
    private static IEnumerable<SqlSortEntry> ReadEntries(byte[] block, int used, CancellationToken token)
    {
        var position = 0;
        while (position < used)
        {
            token.ThrowIfCancellationRequested();
            var length = BinaryPrimitives.ReadInt32LittleEndian(block.AsSpan(position));
            position += sizeof(int);
            yield return SqlSortEntryCodec.Decode(block.AsSpan(position, length).ToArray());
            position += length;
        }
    }

    /// <summary>Writes the current packed block and reuses the buffer.</summary>
    /// <param name="token">Statement cancellation.</param>
    private void Flush(CancellationToken token)
    {
        _file.ResumeWriting();
        _file.WriteBlock(_block.AsSpan(0, _used), token);
        _used = 0;
    }
}
