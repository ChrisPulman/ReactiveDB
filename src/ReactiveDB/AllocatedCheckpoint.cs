// Copyright (c) 2019-2026 Chris Pulman and contributors. All rights reserved.
// Chris Pulman and contributors licenses this file to you under the MIT license.
// See the LICENSE file in the project root for full license information.

using System.Buffers.Binary;
using System.Runtime.CompilerServices;
using System.Runtime.InteropServices;
using System.Security.Cryptography;
using System.Text.Json;

using static ReactiveDB.AllocatedCheckpointPage;
using static ReactiveDB.CheckpointPageFile;

namespace ReactiveDB;

/// <summary>Copy-on-write checkpoint records and their persisted page allocation states.</summary>
internal sealed class AllocatedCheckpoint
{
    /// <summary>One catalog entry: page, incarnation, length.</summary>
    private const int EntrySize = 3 * sizeof(ulong);

    /// <summary>Offset of the record length in a directory entry.</summary>
    private const int RecordLengthOffset = EntrySize - sizeof(ulong);

    /// <summary>Maximum bytes in a data fragment.</summary>
    private const int MaxFragment = 2 * Capacity;

    /// <summary>Minimum bytes before a content-defined cut.</summary>
    private const int MinFragment = Capacity / 2;

    /// <summary>Bits that must be zero at a content-defined cut.</summary>
    private const uint CutMask = 8191;

    /// <summary>Free page, not reachable from either retained root.</summary>
    private const byte Free = 0;

    /// <summary>Page reachable from the selected root.</summary>
    private const byte Live = 1;

    /// <summary>Page reachable only from the predecessor root.</summary>
    private const byte Retired = 2;

    /// <summary>Prior records indexed by content for in-place publication.</summary>
    private readonly Dictionary<string, Queue<Record>> _records = [];

    /// <summary>Allocation state for each declared page starting at page two.</summary>
    private ReadOnlyMemory<byte> _map;

    /// <summary>Reconstructed checkpoint image until ownership is transferred to recovery.</summary>
    private ReadOnlyMemory<byte> _payload;

    /// <summary>Additional work to perform while validating a root.</summary>
    private enum ReadMode
    {
        /// <summary>Validate the allocation view only.</summary>
        Validate = 0,

        /// <summary>Reassemble the current checkpoint JSON for recovery.</summary>
        Image = 1,

        /// <summary>Index immutable fragments for the next physical publication.</summary>
        Index = 2,
    }

    /// <summary>Reads the active image and verifies the two allocation views agree.</summary>
    /// <param name="stream">Opened file.</param>
    /// <param name="active">Selected superblock.</param>
    /// <param name="prior">Other valid superblock, if present.</param>
    /// <param name="token">Cancels validation.</param>
    /// <param name="forPublication">Indexes fragment digests without assembling the previous image.</param>
    /// <returns>Verified active checkpoint.</returns>
    /// <exception cref="InvalidDataException">Inconsistent predecessor.</exception>
    internal static async ValueTask<AllocatedCheckpoint> ReadAsync(Stream stream, byte[] active, byte[]? prior, CancellationToken token, bool forPublication = false)
    {
        var current = new AllocatedCheckpoint();
        await current.LoadAsync(stream, active, forPublication ? ReadMode.Index : ReadMode.Image, token).ConfigureAwait(false);
        if (prior is not null)
        {
            if (!IsAllocated(prior)
                || !active.AsSpan(IdentityOffset, GuidSize).SequenceEqual(prior.AsSpan(IdentityOffset, GuidSize))
                || Read(prior, GenerationOffset) != Read(active, GenerationOffset) - 1
                || Read(prior, SequenceOffset) > Read(active, SequenceOffset)
                || Read(prior, PageCountOffset) > Read(active, PageCountOffset))
            {
                throw new InvalidDataException("Inconsistent RDBRX003 predecessor superblock.");
            }

            var predecessor = new AllocatedCheckpoint();
            await predecessor.LoadAsync(stream, prior, ReadMode.Validate, token).ConfigureAwait(false);
            current.CheckPredecessor(predecessor);
        }

        return current;
    }

    /// <summary>Writes an initial checkpoint or publishes a new generation in the open file.</summary>
    /// <param name="stream">Exclusive write-through file, or a memory image without a write seam.</param>
    /// <param name="payload">Serialized checkpoint payload.</param>
    /// <param name="publication">Identity, sequence and destination slot.</param>
    /// <param name="previous">Validated prior allocation view.</param>
    /// <param name="token">Cancels before the superblock write starts.</param>
    /// <param name="write">Optional physical write seam for recovery drills.</param>
    /// <param name="publishing">Optional callback after the data barrier, immediately before the superblock write starts.</param>
    /// <returns>Completion of the two-barrier publication.</returns>
    internal static async ValueTask PublishAsync(
        Stream stream,
        ReadOnlyMemory<byte> payload,
        Publication publication,
        AllocatedCheckpoint? previous,
        CancellationToken token,
        Func<FileStream, ReadOnlyMemory<byte>, CancellationToken, ValueTask>? write = null,
        Action? publishing = null)
    {
        var generation = publication.Generation;
        var allocator = new Allocation((previous?._map ?? default).Span);
        var writer = new PageWriter(stream, generation, write);
        if (previous is not null)
        {
            stream.SetLength(((long)previous._map.Length + (long)FirstDataPage) * PageSize);
        }

        var catalog = await WriteRecordsAsync(payload, generation, allocator, writer, previous?._records, token).ConfigureAwait(false);
        var catalogIds = allocator.Reserve(Count(catalog.Length));
        await writer.ChainAsync(CatalogKind, catalogIds, catalog, token).ConfigureAwait(false);
        var mapIds = allocator.ReserveMap();
        await writer.ChainAsync(MapKind, mapIds, allocator.ToArray(), token).ConfigureAwait(false);
        FlushToDisk(stream);
        token.ThrowIfCancellationRequested();
        publishing?.Invoke();
        var root = new byte[PageSize];
        EncodeSuperblock(root, publication, (ulong)allocator.Length + FirstDataPage, catalogIds[0], mapIds[0]);
        await writer.WriteAsync((ulong)publication.Slot, root, CancellationToken.None).ConfigureAwait(false);
        FlushToDisk(stream);
    }

    /// <summary>Transfers ownership of the reconstructed image to recovery.</summary>
    /// <returns>Verified checkpoint bytes.</returns>
    internal ReadOnlyMemory<byte> TakePayload()
    {
        var payload = _payload;
        _payload = default;
        return payload;
    }

    /// <summary>Flushes file contents and file length to stable storage.</summary>
    /// <param name="stream">Checkpoint file. A memory image needs no flush.</param>
    [MethodImpl(MethodImplOptions.AggressiveInlining)]
    private static void FlushToDisk(Stream stream) => (stream as FileStream)?.Flush(flushToDisk: true);

    /// <summary>Reuses unchanged records and writes the remainder.</summary>
    /// <param name="payload">Checkpoint image.</param>
    /// <param name="generation">New allocation incarnation.</param>
    /// <param name="allocator">Physical allocator.</param>
    /// <param name="writer">Physical writer.</param>
    /// <param name="available">Prior records indexed for reuse.</param>
    /// <param name="token">Cancels writes.</param>
    /// <returns>Encoded catalog.</returns>
    private static async ValueTask<byte[]> WriteRecordsAsync(
        ReadOnlyMemory<byte> payload,
        ulong generation,
        Allocation allocator,
        PageWriter writer,
        Dictionary<string, Queue<Record>>? available,
        CancellationToken token)
    {
        var directory = new List<Record>();
        foreach (var fragment in Partition(payload, token))
        {
            token.ThrowIfCancellationRequested();
            var key = Digest(payload.Slice(fragment.Offset, fragment.Length));
            if (available is not null && available.TryGetValue(key, out var matches) && matches.TryDequeue(out var match))
            {
                allocator.Preserve(match.Pages);
                directory.Add(match);
            }
            else
            {
                var ids = allocator.Reserve(Count(fragment.Length));
                await writer.ChainAsync(DataKind, ids, payload.Slice(fragment.Offset, fragment.Length), token).ConfigureAwait(false);
                directory.Add(new(ids, generation, fragment.Length));
            }
        }

        return EncodeDirectory(directory);
    }

    /// <summary>Encodes directory entries in exact image byte order.</summary>
    /// <param name="records">Physical record locations.</param>
    /// <returns>Directory bytes.</returns>
    private static byte[] EncodeDirectory(List<Record> records)
    {
        var catalog = new byte[checked(records.Count * EntrySize)];
        var offset = 0;
        foreach (var record in records)
        {
            Write(catalog, offset, record.Pages[0]);
            Write(catalog, offset + sizeof(ulong), record.Generation);
            Write(catalog, offset + RecordLengthOffset, (ulong)record.Length);
            offset += EntrySize;
        }

        return catalog;
    }

    /// <summary>Finds independent top-level records before partitioning larger table entries.</summary>
    /// <param name="payload">Complete checkpoint image.</param>
    /// <param name="token">Cancels partitioning.</param>
    /// <returns>Ordered, nonempty contiguous fragments.</returns>
    private static List<(int Offset, int Length)> Partition(ReadOnlyMemory<byte> payload, CancellationToken token)
    {
        var result = new List<(int Offset, int Length)>();
        var reader = new Utf8JsonReader(payload.Span);
        var start = 0;
        while (reader.Read())
        {
            if (reader.CurrentDepth != 1 || reader.TokenType != JsonTokenType.StartArray)
            {
                continue;
            }

            var boundary = (int)reader.TokenStartIndex;
            PartitionEntry(payload.Span[start..boundary], start, result, token);
            start = boundary;
            reader.Skip();
        }

        PartitionEntry(payload.Span[start..], start, result, token);
        return result;
    }

    /// <summary>Cuts a record at bounded content-derived boundaries.</summary>
    /// <param name="bytes">Entry bytes.</param>
    /// <param name="offset">Entry position in the image.</param>
    /// <param name="result">Result fragments.</param>
    /// <param name="token">Cancels each fragment.</param>
    private static void PartitionEntry(ReadOnlySpan<byte> bytes, int offset, List<(int Offset, int Length)> result, CancellationToken token)
    {
        while (!bytes.IsEmpty)
        {
            token.ThrowIfCancellationRequested();
            var length = 0;
            var limit = Math.Min(bytes.Length, MaxFragment);
            var hash = 0UL;
            while (length < limit)
            {
                hash = (hash << 1) + unchecked((bytes[length] + 1UL) * 0x9E3779B97F4A7C15UL);
                length++;
                if (length >= MinFragment && ((hash >> 32) & CutMask) == 0)
                {
                    break;
                }
            }

            result.Add((offset, length));
            offset += length;
            bytes = bytes[length..];
        }
    }

    /// <summary>Hashes a fragment for reuse independently of its position.</summary>
    /// <param name="bytes">Fragment bytes.</param>
    /// <returns>Digest key.</returns>
    [MethodImpl(MethodImplOptions.AggressiveInlining)]
    private static string Digest(ReadOnlyMemory<byte> bytes) => Convert.ToHexString(SHA256.HashData(bytes.Span));

    /// <summary>Bounds an image record before allocating its contents.</summary>
    /// <param name="incarnation">Referenced incarnation.</param>
    /// <param name="generation">Selected root generation.</param>
    /// <param name="length">Referenced length.</param>
    /// <param name="size">Image bytes seen so far.</param>
    /// <returns>Whether the reference fits the supported layout.</returns>
    private static bool ValidRecord(ulong incarnation, ulong generation, ulong length, int size) =>
        incarnation != 0 && incarnation <= generation && length is > 0 and <= MaxFragment && size <= Array.MaxLength - (int)length;

    /// <summary>Indexes a verified fragment without keeping its bytes.</summary>
    /// <param name="record">Physical record location.</param>
    /// <param name="bytes">Verified fragment bytes.</param>
    private void IndexRecord(Record record, ReadOnlyMemory<byte> bytes)
    {
        var key = Digest(bytes);
        ref var matches = ref CollectionsMarshal.GetValueRefOrAddDefault(_records, key, out _);
        matches ??= new();
        matches.Enqueue(record);
    }

    /// <summary>Checks that predecessor data is live or retired, never reusable.</summary>
    /// <param name="prior">Verified predecessor allocation view.</param>
    /// <exception cref="InvalidDataException">The allocation states contradict the predecessor.</exception>
    private void CheckPredecessor(AllocatedCheckpoint prior)
    {
        var current = _map.Span;
        var previous = prior._map.Span;
        for (var index = 0; index < current.Length; index++)
        {
            var wasLive = index < previous.Length && previous[index] == Live;
            if ((current[index] == Retired && !wasLive) || (current[index] == Free && wasLive))
            {
                throw new InvalidDataException($"RDBRX003 allocation state contradicts the predecessor at page {(ulong)index + FirstDataPage}.");
            }
        }
    }

    /// <summary>Validates reachability and optionally reconstructs the checkpoint image.</summary>
    /// <param name="stream">Opened checkpoint.</param>
    /// <param name="root">Selected root.</param>
    /// <param name="mode">Whether to assemble the image, index fragments, or just verify reachability.</param>
    /// <param name="token">Cancels verification.</param>
    /// <returns>Completion of validation.</returns>
    /// <exception cref="InvalidDataException">Invalid allocation map or catalog.</exception>
    private async ValueTask LoadAsync(Stream stream, byte[] root, ReadMode mode, CancellationToken token)
    {
        var reader = new PageReader(stream, root);
        var mapRoot = Read(root, AllocationOffset);
        var map = await reader.ChainAsync(MapKind, mapRoot, reader.Generation, reader.PageCount, token).ConfigureAwait(false);
        _map = map.Bytes;
        var catalogRoot = Read(root, CatalogOffset);
        var catalog = await reader.ChainAsync(CatalogKind, catalogRoot, reader.Generation, checked(reader.PageCount * EntrySize), token).ConfigureAwait(false);
        var entries = catalog.Bytes;
        if (_map.Length != reader.PageCount || entries.Length % EntrySize != 0)
        {
            throw new InvalidDataException("Invalid RDBRX003 allocation map or catalog length.");
        }

        await using var output = new MemoryStream();
        var size = 0;
        for (var offset = 0; offset < entries.Length; offset += EntrySize)
        {
            var id = BinaryPrimitives.ReadUInt64LittleEndian(entries.Span[offset..]);
            var incarnation = BinaryPrimitives.ReadUInt64LittleEndian(entries.Span[(offset + sizeof(ulong))..]);
            var length = BinaryPrimitives.ReadUInt64LittleEndian(entries.Span[(offset + RecordLengthOffset)..]);
            if (!ValidRecord(incarnation, reader.Generation, length, size))
            {
                throw Corrupt(id, reader.Generation, "invalid catalog reference or fragment length");
            }

            var record = await reader.ChainAsync(DataKind, id, incarnation, (int)length, token).ConfigureAwait(false);
            if ((ulong)record.Bytes.Length != length)
            {
                throw Corrupt(id, incarnation, "fragment length differs from catalog");
            }

            if (mode == ReadMode.Image)
            {
                output.Write(record.Bytes.Span);
            }
            else if (mode == ReadMode.Index)
            {
                IndexRecord(new(record.Pages, incarnation, (int)length), record.Bytes);
            }

            size += (int)length;
        }

        reader.CheckAllocation(_map.Span);
        _payload = output.GetBuffer().AsMemory(0, (int)output.Length);

        // The returned memory owns the buffer now; the stream need not retain it until async disposal.
        output.SetLength(0);
        output.Capacity = 0;
    }

    /// <summary>Allocates only pages free in the active allocation view, otherwise appends.</summary>
    internal sealed class Allocation
    {
        /// <summary>Next-generation state bytes.</summary>
        private readonly List<byte> _states = [];

        /// <summary>Pages reusable during this publication, in physical order.</summary>
        private readonly Queue<ulong> _available = new();

        /// <summary>Initializes a new instance of the <see cref="Allocation"/> class.</summary>
        /// <param name="previous">Verified active allocation state.</param>
        internal Allocation(ReadOnlySpan<byte> previous)
        {
            for (var index = 0; index < previous.Length; index++)
            {
                var state = previous[index];
                _states.Add(state == Live ? Retired : Free);
                if (state == Free)
                {
                    _available.Enqueue((ulong)index + FirstDataPage);
                }
            }
        }

        /// <summary>Gets the high-water mark excluding the superblocks.</summary>
        internal int Length => _states.Count;

        /// <summary>Allocates one live page.</summary>
        /// <returns>Page identifier.</returns>
        /// <exception cref="IOException">Physical file limit reached.</exception>
        internal ulong Take()
        {
            if (_available.TryDequeue(out var id))
            {
                _states[(int)(id - FirstDataPage)] = Live;
                return id;
            }

            id = (ulong)_states.Count + FirstDataPage;
            if (id >= (ulong)(Array.MaxLength / PageSize))
            {
                throw new IOException("RDBRX003 checkpoint exceeds the supported physical file size.");
            }

            _states.Add(Live);
            return id;
        }

        /// <summary>Allocates a chain.</summary>
        /// <param name="count">Number of pages.</param>
        /// <returns>Page identifiers.</returns>
        internal ulong[] Reserve(int count)
        {
            var ids = new ulong[count];
            for (var index = 0; index < ids.Length; index++)
            {
                ids[index] = Take();
            }

            return ids;
        }

        /// <summary>Allocates map pages, including space for the map's own allocations.</summary>
        /// <returns>Map chain identifiers.</returns>
        internal List<ulong> ReserveMap()
        {
            var ids = new List<ulong> { Take() };
            while (ids.Count < Count(Length))
            {
                ids.Add(Take());
            }

            return ids;
        }

        /// <summary>Retains an immutable chain shared by the two roots.</summary>
        /// <param name="ids">Page identifiers.</param>
        internal void Preserve(ulong[] ids)
        {
            foreach (var id in ids)
            {
                _states[(int)(id - FirstDataPage)] = Live;
            }
        }

        /// <summary>Encodes the allocation map.</summary>
        /// <returns>One byte per declared non-superblock page.</returns>
        [MethodImpl(MethodImplOptions.AggressiveInlining)]
        internal byte[] ToArray() => _states.ToArray();
    }

    /// <summary>Writes checksummed chains with a single physical page buffer.</summary>
    /// <param name="stream">Exclusive output.</param>
    /// <param name="generation">New allocation incarnation.</param>
    /// <param name="write">Optional physical write seam.</param>
    private sealed class PageWriter(Stream stream, ulong generation, Func<FileStream, ReadOnlyMemory<byte>, CancellationToken, ValueTask>? write)
    {
        /// <summary>Reusable page buffer.</summary>
        private readonly byte[] _page = new byte[PageSize];

        /// <summary>Writes one chain.</summary>
        /// <param name="kind">First page kind.</param>
        /// <param name="ids">Allocated physical identifiers.</param>
        /// <param name="body">Complete record.</param>
        /// <param name="token">Cancels data writes before publication.</param>
        /// <returns>Completion of page writes.</returns>
        internal async ValueTask ChainAsync(ushort kind, IReadOnlyList<ulong> ids, ReadOnlyMemory<byte> body, CancellationToken token)
        {
            for (var index = 0; index < ids.Count; index++)
            {
                var length = Math.Min(body.Length, Capacity);
                var next = index + 1 < ids.Count ? ids[index + 1] : NullReference;
                var pageKind = index > 0 && kind == DataKind ? OverflowKind : kind;
                Encode(_page, pageKind, ids[index], generation, ids[0], next, body.Span[..length]);
                await WriteAsync(ids[index], _page, token).ConfigureAwait(false);
                body = body[length..];
            }
        }

        /// <summary>Positions and writes one physical page.</summary>
        /// <param name="id">Physical identifier.</param>
        /// <param name="page">Encoded page.</param>
        /// <param name="token">Cancels a data page write, never a root write.</param>
        /// <returns>Completion of the write.</returns>
        internal ValueTask WriteAsync(ulong id, ReadOnlyMemory<byte> page, CancellationToken token)
        {
            stream.Position = checked((long)id * PageSize);
            return write is null ? stream.WriteAsync(page, token) : write((FileStream)stream, page, token);
        }
    }

    /// <summary>Traverses one generation and records unique ownership of each reachable page.</summary>
    /// <param name="stream">Opened database file.</param>
    /// <param name="root">Validated root slot.</param>
    private sealed class PageReader(Stream stream, byte[] root)
    {
        /// <summary>Reusable page buffer.</summary>
        private readonly byte[] _page = new byte[PageSize];

        /// <summary>Pages visited in this generation.</summary>
        private readonly HashSet<ulong> _visited = [];

        /// <summary>Gets the selected root generation.</summary>
        internal ulong Generation { get; } = Read(root, GenerationOffset);

        /// <summary>Gets the declared count excluding the superblocks.</summary>
        internal int PageCount { get; } = checked((int)(Read(root, PageCountOffset) - FirstDataPage));

        /// <summary>Reads a bounded chain and rejects repeated or out-of-range references.</summary>
        /// <param name="kind">Expected first page kind.</param>
        /// <param name="id">First page identifier.</param>
        /// <param name="incarnation">Expected incarnation of every chain member.</param>
        /// <param name="limit">Maximum total decoded bytes.</param>
        /// <param name="token">Cancels traversal.</param>
        /// <returns>Decoded bytes and visited identifiers in order.</returns>
        internal async ValueTask<(ReadOnlyMemory<byte> Bytes, ulong[] Pages)> ChainAsync(ushort kind, ulong id, ulong incarnation, int limit, CancellationToken token)
        {
            await using var output = new MemoryStream();
            var pages = new List<ulong>();
            var owner = id;
            do
            {
                if (id < FirstDataPage || id - FirstDataPage >= (ulong)PageCount || !_visited.Add(id))
                {
                    throw Corrupt(id, incarnation, "out-of-range or multiply referenced page");
                }

                stream.Position = checked((long)id * PageSize);
                await stream.ReadExactlyAsync(_page, token).ConfigureAwait(false);
                var body = Decode(_page, kind, id, incarnation, owner);
                pages.Add(id);
                id = Read(_page, CheckpointPageChain.NextOffset);
                if (body.Length > limit || (id != NullReference && body.Length != Capacity))
                {
                    throw Corrupt(pages[^1], incarnation, "chain exceeds declared length or has a short continuation");
                }

                output.Write(body.Span);
                limit -= body.Length;
                if (kind == DataKind)
                {
                    kind = OverflowKind;
                }
            }
            while (id != NullReference);

            return (output.GetBuffer().AsMemory(0, (int)output.Length), pages.ToArray());
        }

        /// <summary>Verifies that allocated pages and reachable pages are exactly the same set.</summary>
        /// <param name="map">Decoded allocation states.</param>
        internal void CheckAllocation(ReadOnlySpan<byte> map)
        {
            for (var index = 0; index < map.Length; index++)
            {
                var id = (ulong)index + FirstDataPage;
                var state = map[index];
                if (state > Retired || (state == Live) != _visited.Contains(id))
                {
                    throw Corrupt(id, Generation, "allocation state does not match reachability");
                }
            }
        }
    }

    /// <summary>Commit and slot metadata for one publication.</summary>
    /// <param name="Sequence">Checkpoint commit sequence.</param>
    /// <param name="Commit">Checkpoint commit identity.</param>
    /// <param name="Identity">Database identity.</param>
    /// <param name="Generation">New root generation.</param>
    /// <param name="Slot">Destination superblock slot.</param>
    internal sealed record Publication(long Sequence, Guid Commit, Guid Identity, ulong Generation, int Slot);

    /// <summary>Reference to a single immutable fragment chain.</summary>
    /// <param name="Pages">Physical pages, starting at its root.</param>
    /// <param name="Generation">Allocation incarnation.</param>
    /// <param name="Length">Fragment byte count.</param>
    private sealed record Record(ulong[] Pages, ulong Generation, int Length);
}
