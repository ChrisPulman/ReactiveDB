// Copyright (c) 2019-2026 Chris Pulman and contributors. All rights reserved.
// Chris Pulman and contributors licenses this file to you under the MIT license.
// See the LICENSE file in the project root for full license information.

using System.Buffers.Binary;

namespace ReactiveDB;

/// <summary>Stores join rows clustered by key hash and finds them through a bounded table of block markers.</summary>
/// <param name="resources">Statement resource account.</param>
internal sealed class SqlPackedJoinIndex(SqlQueryResources resources) : IDisposable
{
    /// <summary>Hash and length before each encoded row.</summary>
    private const int PrefixBytes = sizeof(long) + sizeof(int);

    /// <summary>Block size at which a new block starts, which keeps probe reads short.</summary>
    private const int TargetBlockBytes = 16_384;

    /// <summary>Largest block, used only by a single wide row.</summary>
    private const int MaximumBlockBytes = 1 << 24;

    /// <summary>Smallest useful block.</summary>
    private const int MinimumBlockBytes = 64;

    /// <summary>Share of statement memory used by one block.</summary>
    private const int BlockDivisor = 128;

    /// <summary>Share of statement memory that determines the number of block markers.</summary>
    private const int MarkerDivisor = 512;

    /// <summary>Largest marker table.</summary>
    private const int MaximumMarkers = 65_536;

    /// <summary>Memory used by one marker.</summary>
    private const int MarkerBytes = 2 * sizeof(long);

    /// <summary>Ratio between adjacent marker densities and halves of a search interval.</summary>
    private const int BinaryFactor = 2;

    /// <summary>Largest block accepted under this budget.</summary>
    private readonly int _limit = (int)Math.Clamp(resources.MemoryBudgetBytes / BlockDivisor, MinimumBlockBytes, MaximumBlockBytes);

    /// <summary>Largest even number of markers under this budget.</summary>
    private readonly int _markerLimit = BinaryFactor * (int)Math.Clamp(resources.MemoryBudgetBytes / (BinaryFactor * MarkerDivisor), 1, MaximumMarkers / BinaryFactor);

    /// <summary>First hash and offset of every retained block, created with the first row.</summary>
    private (long Hash, long Offset)[] _markers = [];

    /// <summary>Clustered rows, created with the first row.</summary>
    private SqlSpillFile? _file;

    /// <summary>Block receiving rows, or the block read most recently.</summary>
    private byte[] _block = [];

    /// <summary>Bytes in the block receiving rows.</summary>
    private int _used;

    /// <summary>Offset of the block read most recently.</summary>
    private long _cached = -1;

    /// <summary>Offset after the block read most recently.</summary>
    private long _next;

    /// <summary>Number of valid markers.</summary>
    private int _markerCount;

    /// <summary>Number of blocks represented by each marker.</summary>
    private int _stride = 1;

    /// <summary>Number of started blocks.</summary>
    private int _blocks;

    /// <summary>Block and marker reservation.</summary>
    private long _reserved;

    /// <inheritdoc/>
    public void Dispose()
    {
        _file?.Dispose();
        _file = null;
        resources.Release(_reserved);
        _reserved = 0;
    }

    /// <summary>Appends a row. Hashes must arrive in ascending order.</summary>
    /// <param name="hash">Key hash.</param>
    /// <param name="entry">Row to store.</param>
    /// <param name="token">Statement cancellation.</param>
    /// <exception cref="InvalidOperationException">The row or its workspace exceeds the memory limit.</exception>
    internal void Append(long hash, SqlSortEntry entry, CancellationToken token)
    {
        token.ThrowIfCancellationRequested();
        var file = _file ??= Open();
        var bytes = SqlSortEntryCodec.Encode(entry);
        var size = checked(PrefixBytes + bytes.Length);
        if (size > _limit)
        {
            throw new InvalidOperationException("A packed join row exceeds query_memory_bytes.");
        }

        if (_used != 0 && size > Math.Min(TargetBlockBytes, _limit) - _used)
        {
            Flush(file, token);
        }

        if (_used == 0)
        {
            Mark(hash, file.Length);
        }

        if (size > _block.Length - _used)
        {
            Array.Resize(ref _block, Math.Max(_used + size, Math.Min(TargetBlockBytes, _limit)));
        }

        BinaryPrimitives.WriteInt64LittleEndian(_block.AsSpan(_used), hash);
        BinaryPrimitives.WriteInt32LittleEndian(_block.AsSpan(_used + sizeof(long)), bytes.Length);
        bytes.CopyTo(_block.AsSpan(_used + PrefixBytes));
        _used += size;
    }

    /// <summary>Finishes the last block before any read.</summary>
    /// <param name="token">Statement cancellation.</param>
    internal void Seal(CancellationToken token)
    {
        if (_file is not { } file)
        {
            return;
        }

        Flush(file, token);
        file.Rewind();
    }

    /// <summary>Finds every row with a hash. Consume the result before the next lookup.</summary>
    /// <param name="hash">Probe hash.</param>
    /// <param name="token">Statement cancellation.</param>
    /// <returns>Candidate rows in build order.</returns>
    internal IEnumerable<SqlSortEntry> Find(long hash, CancellationToken token)
    {
        if (_file is null)
        {
            yield break;
        }

        using var workspace = new Workspace(resources, _limit);
        for (var offset = Locate(hash); Load(offset, token); offset = _next)
        {
            for (var position = 0; position < _block.Length; position += PrefixBytes + Length(position))
            {
                token.ThrowIfCancellationRequested();
                var candidate = BinaryPrimitives.ReadInt64LittleEndian(_block.AsSpan(position));
                if (candidate > hash)
                {
                    yield break;
                }

                if (candidate == hash)
                {
                    yield return Decode(position);
                }
            }
        }
    }

    /// <summary>Reads every row in hash order.</summary>
    /// <param name="token">Statement cancellation.</param>
    /// <returns>Stored rows.</returns>
    internal IEnumerable<SqlSortEntry> Read(CancellationToken token)
    {
        if (_file is null)
        {
            yield break;
        }

        using var workspace = new Workspace(resources, _limit);
        for (var offset = _markers[0].Offset; Load(offset, token); offset = _next)
        {
            for (var position = 0; position < _block.Length; position += PrefixBytes + Length(position))
            {
                token.ThrowIfCancellationRequested();
                yield return Decode(position);
            }
        }
    }

    /// <summary>Describes insufficient memory.</summary>
    /// <returns>Error naming the setting.</returns>
    private static InvalidOperationException MemoryLimit() => new("Join exceeded query_memory_bytes before buffering a spill block.");

    /// <summary>Reserves the block and markers and creates the file.</summary>
    /// <returns>Owned file.</returns>
    private SqlSpillFile Open()
    {
        var charge = _limit + ((long)_markerLimit * MarkerBytes);
        if (!resources.TryReserve(charge))
        {
            throw MemoryLimit();
        }

        _reserved = charge;
        _markers = new (long Hash, long Offset)[_markerLimit];
        return new(resources, _limit);
    }

    /// <summary>Writes the current block.</summary>
    /// <param name="file">Owned file.</param>
    /// <param name="token">Statement cancellation.</param>
    private void Flush(SqlSpillFile file, CancellationToken token)
    {
        file.WriteBlock(_block.AsSpan(0, _used), token);
        _used = 0;
    }

    /// <summary>Records a block start, halving the density when the table is full.</summary>
    /// <param name="hash">First hash of the block.</param>
    /// <param name="offset">File offset of the block.</param>
    private void Mark(long hash, long offset)
    {
        if (_blocks % _stride == 0)
        {
            if (_markerCount == _markers.Length)
            {
                _markerCount /= BinaryFactor;
                _stride *= BinaryFactor;
                for (var index = 0; index < _markerCount; index++)
                {
                    _markers[index] = _markers[index * BinaryFactor];
                }
            }

            _markers[_markerCount] = (hash, offset);
            _markerCount++;
        }

        _blocks++;
    }

    /// <summary>Finds the last marker below a hash, because equal hashes may start in the preceding block.</summary>
    /// <param name="hash">Probe hash.</param>
    /// <returns>Offset at which the search starts.</returns>
    private long Locate(long hash)
    {
        var low = 0;
        var high = _markerCount;
        while (low < high)
        {
            var middle = low + ((high - low) / BinaryFactor);
            if (_markers[middle].Hash < hash)
            {
                low = middle + 1;
            }
            else
            {
                high = middle;
            }
        }

        return _markers[Math.Max(low - 1, 0)].Offset;
    }

    /// <summary>Makes a block current unless it already is.</summary>
    /// <param name="offset">Block offset.</param>
    /// <param name="token">Statement cancellation.</param>
    /// <returns>Whether the offset holds a block.</returns>
    private bool Load(long offset, CancellationToken token)
    {
        if (offset == _cached)
        {
            return true;
        }

        var next = offset;
        if (_file!.ReadBlockAt(ref next, token) is not { } block)
        {
            return false;
        }

        _block = block;
        _cached = offset;
        _next = next;
        return true;
    }

    /// <summary>Reads the encoded length of a row in the current block.</summary>
    /// <param name="position">Row start.</param>
    /// <returns>Encoded bytes.</returns>
    [System.Runtime.CompilerServices.MethodImpl(System.Runtime.CompilerServices.MethodImplOptions.AggressiveInlining)]
    private int Length(int position) => BinaryPrimitives.ReadInt32LittleEndian(_block.AsSpan(position + sizeof(long)));

    /// <summary>Decodes a row of the current block.</summary>
    /// <param name="position">Row start.</param>
    /// <returns>Stored row.</returns>
    [System.Runtime.CompilerServices.MethodImpl(System.Runtime.CompilerServices.MethodImplOptions.AggressiveInlining)]
    private SqlSortEntry Decode(int position) => SqlSortEntryCodec.Decode(_block.AsSpan(position + PrefixBytes, Length(position)).ToArray());

    /// <summary>Holds the reservation for one decoded row during a read.</summary>
    private readonly struct Workspace : IDisposable
    {
        /// <summary>Statement account.</summary>
        private readonly SqlQueryResources _resources;

        /// <summary>Reserved bytes.</summary>
        private readonly long _bytes;

        /// <summary>Initializes a new instance of the <see cref="Workspace"/> struct.</summary>
        /// <param name="resources">Statement account.</param>
        /// <param name="blockBytes">Largest encoded row.</param>
        /// <exception cref="InvalidOperationException">The reservation does not fit.</exception>
        internal Workspace(SqlQueryResources resources, int blockBytes)
        {
            _resources = resources;
            _bytes = SqlSortEntryCodec.EstimateCharge(blockBytes);
            if (!resources.TryReserve(_bytes))
            {
                throw MemoryLimit();
            }
        }

        /// <inheritdoc/>
        [System.Runtime.CompilerServices.MethodImpl(System.Runtime.CompilerServices.MethodImplOptions.AggressiveInlining)]
        public void Dispose() => _resources.Release(_bytes);
    }
}
