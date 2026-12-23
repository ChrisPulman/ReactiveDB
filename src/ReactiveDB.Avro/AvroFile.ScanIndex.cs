// Copyright (c) 2019-2026 Chris Pulman and contributors. All rights reserved.
// Chris Pulman and contributors licenses this file to you under the MIT license.
// See the LICENSE file in the project root for full license information.

using System.Runtime.CompilerServices;

namespace ReactiveDB;

/// <summary>Scans indexed blocks on demand without reading adjacent payloads.</summary>
public static partial class AvroFile
{
    /// <summary>Seeks to the first intersecting block and streams requested rows in order.</summary>
    /// <param name="source">Seekable independent input.</param>
    /// <param name="index">Container block index.</param>
    /// <param name="firstRecord">Inclusive start.</param>
    /// <param name="recordCount">Number of rows to return.</param>
    /// <param name="logical">Enable logical conversions.</param>
    /// <param name="columns">Requested fields or null for complete records.</param>
    /// <param name="token">Read cancellation.</param>
    /// <returns>The requested records.</returns>
    /// <exception cref="InvalidDataException">The source or selected block dimensions disagree with the index.</exception>
    private static async IAsyncEnumerable<IReadOnlyDictionary<string, object?>> ScanIndexAsync(
        Stream source,
        AvroFileIndex index,
        long firstRecord,
        long recordCount,
        bool logical,
        string[]? columns,
        [EnumeratorCancellation] CancellationToken token)
    {
        token.ThrowIfCancellationRequested();
        var schema = ParseSchema(index.Schema, logical);
        var projection = columns is null ? null : new ColumnReader(schema, columns);
        if (recordCount == 0)
        {
            yield break;
        }

        if (source.Length != index.Length)
        {
            throw new InvalidDataException("Avro file length differs from the index.");
        }

        var buffer = new IndexedBuffer();
        source.Position = index.Blocks[0].Offset - SyncBytes;
        await CheckMarkerAsync(source, buffer.Marker, index.Sync, token).ConfigureAwait(false);
        var end = firstRecord + recordCount;
        var ordinal = index.FindBlock(firstRecord);
        while (firstRecord < end)
        {
            token.ThrowIfCancellationRequested();
            var entry = index.Blocks[ordinal];
            await using var block = await OpenBlockAsync(source, index, entry, buffer, token).ConfigureAwait(false);
            var stop = Math.Min(end, entry.FirstRecord + entry.RecordCount);
            for (var row = entry.FirstRecord; row < firstRecord; row++)
            {
                SkipRecord(block, schema, 1, token);
            }

            for (var row = firstRecord; row < stop; row++)
            {
                token.ThrowIfCancellationRequested();
                yield return projection is null ? Record(block, schema, 1, token) : projection.Read(block, token);
            }

            if (stop == entry.FirstRecord + entry.RecordCount && block.Position != block.Length)
            {
                throw new InvalidDataException("Avro block size and record count disagree.");
            }

            firstRecord = stop;
            ordinal++;
        }
    }

    /// <summary>Validates and opens one selected block.</summary>
    /// <param name="source">Input file.</param>
    /// <param name="index">File metadata.</param>
    /// <param name="entry">Expected block prefix and location.</param>
    /// <param name="buffer">Reusable buffers owned by this enumeration.</param>
    /// <param name="token">Read cancellation.</param>
    /// <returns>The decoded block at its first record.</returns>
    /// <exception cref="InvalidDataException">Block framing is stale.</exception>
    private static async ValueTask<MemoryStream> OpenBlockAsync(Stream source, AvroFileIndex index, AvroBlock entry, IndexedBuffer buffer, CancellationToken token)
    {
        source.Position = entry.Offset;
        var actual = await InspectBlockAsync(source, buffer.Marker, entry.FirstRecord, token).ConfigureAwait(false);
        if (actual != entry)
        {
            throw new InvalidDataException("Avro block dimensions differ from the index.");
        }

        var payload = buffer.Payload(index.Codec, entry.PayloadLength);
        await source.ReadExactlyAsync(payload.AsMemory(0, entry.PayloadLength), token).ConfigureAwait(false);
        await CheckMarkerAsync(source, buffer.Marker, index.Sync, token).ConfigureAwait(false);
        return index.Codec == AvroCodec.None
            ? new(payload, 0, entry.PayloadLength, writable: false)
            : Decode(payload, index.Codec, token);
    }

    /// <summary>Retains one uncompressed block across successive reads in a single scan.</summary>
    private sealed class IndexedBuffer
    {
        /// <summary>Uncompressed bytes never escape the decoder. Returned byte fields own their data.</summary>
        private byte[] _plain = [];

        /// <summary>Gets scratch storage for block headers and synchronization markers.</summary>
        internal byte[] Marker { get; } = new byte[SyncBytes];

        /// <summary>Supplies a reusable plain buffer or an exact encoded frame for the codec.</summary>
        /// <param name="codec">Block codec.</param>
        /// <param name="length">Encoded block size.</param>
        /// <returns>A buffer with room for the next payload.</returns>
        internal byte[] Payload(AvroCodec codec, int length)
        {
            if (codec != AvroCodec.None)
            {
                return new byte[length];
            }

            if (_plain.Length < length)
            {
                _plain = new byte[length];
            }

            return _plain;
        }
    }
}
