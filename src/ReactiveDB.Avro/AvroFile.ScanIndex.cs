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
    /// <param name="token">Read cancellation.</param>
    /// <returns>The requested records.</returns>
    /// <exception cref="InvalidDataException">The source or selected block dimensions disagree with the index.</exception>
    private static async IAsyncEnumerable<IReadOnlyDictionary<string, object?>> ScanIndexAsync(
        Stream source,
        AvroFileIndex index,
        long firstRecord,
        long recordCount,
        bool logical,
        [EnumeratorCancellation] CancellationToken token)
    {
        token.ThrowIfCancellationRequested();
        if (recordCount == 0)
        {
            yield break;
        }

        if (source.Length != index.Length)
        {
            throw new InvalidDataException("Avro file length differs from the index.");
        }

        var scratch = new byte[SyncBytes];
        source.Position = index.Blocks[0].Offset - SyncBytes;
        await CheckMarkerAsync(source, scratch, index.Sync, token).ConfigureAwait(false);
        var schema = ParseSchema(index.Schema, logical);
        var end = firstRecord + recordCount;
        var ordinal = index.FindBlock(firstRecord);
        while (firstRecord < end)
        {
            token.ThrowIfCancellationRequested();
            var entry = index.Blocks[ordinal];
            await using var block = await OpenBlockAsync(source, index, entry, scratch, token).ConfigureAwait(false);
            var stop = Math.Min(end, entry.FirstRecord + entry.RecordCount);
            for (var row = entry.FirstRecord; row < stop; row++)
            {
                token.ThrowIfCancellationRequested();
                var record = Record(block, schema, 1, token);
                if (row >= firstRecord)
                {
                    yield return record;
                }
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
    /// <param name="scratch">Reusable framing buffer.</param>
    /// <param name="token">Read cancellation.</param>
    /// <returns>The decoded block at its first record.</returns>
    /// <exception cref="InvalidDataException">Block framing is stale.</exception>
    private static async ValueTask<MemoryStream> OpenBlockAsync(Stream source, AvroFileIndex index, AvroBlock entry, byte[] scratch, CancellationToken token)
    {
        source.Position = entry.Offset;
        var actual = await InspectBlockAsync(source, scratch, entry.FirstRecord, token).ConfigureAwait(false);
        if (actual != entry)
        {
            throw new InvalidDataException("Avro block dimensions differ from the index.");
        }

        var payload = new byte[entry.PayloadLength];
        await source.ReadExactlyAsync(payload, token).ConfigureAwait(false);
        await CheckMarkerAsync(source, scratch, index.Sync, token).ConfigureAwait(false);
        return Decode(payload, index.Codec, token);
    }
}
