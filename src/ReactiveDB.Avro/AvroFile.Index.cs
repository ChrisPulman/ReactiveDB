// Copyright (c) 2019-2026 Chris Pulman and contributors. All rights reserved.
// Chris Pulman and contributors licenses this file to you under the MIT license.
// See the LICENSE file in the project root for full license information.

using System.Runtime.CompilerServices;

namespace ReactiveDB;

/// <summary>Indexes seekable Avro object containers without decompressing data blocks.</summary>
public static partial class AvroFile
{
    /// <summary>Scans a container from byte zero, validating block framing and skipping payloads.</summary>
    /// <param name="source">Readable seekable stream left open at EOF on success.</param>
    /// <returns>The reusable block index for this immutable file.</returns>
    [MethodImpl(MethodImplOptions.AggressiveInlining)]
    public static Task<AvroFileIndex> ReadIndexAsync(Stream source) => ReadIndexAsync(source, CancellationToken.None);

    /// <summary>Scans a container from byte zero, validating block framing and skipping payloads.</summary>
    /// <param name="source">Readable seekable stream left open at EOF on success.</param>
    /// <param name="cancellationToken">Scan cancellation.</param>
    /// <returns>The reusable index. Payload integrity is checked only during decoding.</returns>
    public static Task<AvroFileIndex> ReadIndexAsync(Stream source, CancellationToken cancellationToken)
    {
        ValidateIndexSource(source);
        return BuildIndexAsync(source, cancellationToken);
    }

    /// <summary>Reads the container header and records each physical block boundary.</summary>
    /// <param name="source">Validated seekable input.</param>
    /// <param name="token">Scan cancellation.</param>
    /// <returns>The block map and writer metadata.</returns>
    /// <exception cref="InvalidDataException">Invalid container framing or unsupported schema.</exception>
    /// <exception cref="EndOfStreamException">The block or its marker is truncated.</exception>
    private static async Task<AvroFileIndex> BuildIndexAsync(Stream source, CancellationToken token)
    {
        token.ThrowIfCancellationRequested();
        source.Position = 0;
        var length = source.Length;
        var scratch = new byte[SyncBytes];
        var magic = "Obj\u0001"u8.Length;
        await source.ReadExactlyAsync(scratch.AsMemory(0, magic), token).ConfigureAwait(false);
        if (!scratch.AsSpan(0, magic).SequenceEqual("Obj\u0001"u8))
        {
            throw new InvalidDataException("Invalid Avro object container magic.");
        }

        var metadata = await ReadMetadataAsync(source, scratch, token).ConfigureAwait(false);
        var codec = Codec(metadata);
        _ = Schema(metadata, false);
        var sync = new byte[SyncBytes];
        await source.ReadExactlyAsync(sync, token).ConfigureAwait(false);
        var blocks = new List<AvroBlock>();
        long records = 0;
        while (source.Position < length)
        {
            token.ThrowIfCancellationRequested();
            var block = await InspectBlockAsync(source, scratch, records, token).ConfigureAwait(false);
            if (blocks.Count >= MaximumEntries)
            {
                throw new InvalidDataException("Avro block index exceeds the supported entry limit.");
            }

            if (length - source.Position < block.PayloadLength + SyncBytes)
            {
                throw new EndOfStreamException("Truncated Avro payload or sync marker.");
            }

            source.Position += block.PayloadLength;
            await CheckMarkerAsync(source, scratch, sync, token).ConfigureAwait(false);
            blocks.Add(block);
            records += block.RecordCount;
        }

        return new(codec, metadata["avro.schema"], sync, length, [.. blocks], records);
    }

    /// <summary>Reads a single block prefix without touching its payload.</summary>
    /// <param name="source">Input at the count prefix.</param>
    /// <param name="scratch">Reusable integer decoding buffer.</param>
    /// <param name="firstRecord">Absolute record ordinal of the block.</param>
    /// <param name="token">Read cancellation.</param>
    /// <returns>Validated block location and dimensions.</returns>
    /// <exception cref="InvalidDataException">Invalid count or encoded size.</exception>
    private static async ValueTask<AvroBlock> InspectBlockAsync(Stream source, byte[] scratch, long firstRecord, CancellationToken token)
    {
        var offset = source.Position;
        var count = await ReadLongAsync(source, scratch, -1, token).ConfigureAwait(false);
        if (count is <= 0 or > MaximumEntries)
        {
            throw new InvalidDataException("Invalid Avro record block count.");
        }

        var size = ByteCount(await ReadLongAsync(source, scratch, -1, token).ConfigureAwait(false));
        return new(offset, source.Position, size, firstRecord, (int)count);
    }

    /// <summary>Checks the marker at the current stream position.</summary>
    /// <param name="source">Container input.</param>
    /// <param name="scratch">Reusable marker buffer.</param>
    /// <param name="sync">Container marker.</param>
    /// <param name="token">Read cancellation.</param>
    /// <returns>Marker verification completion.</returns>
    /// <exception cref="InvalidDataException">The marker differs from the container header.</exception>
    private static async ValueTask CheckMarkerAsync(Stream source, byte[] scratch, byte[] sync, CancellationToken token)
    {
        await source.ReadExactlyAsync(scratch, token).ConfigureAwait(false);
        if (!scratch.AsSpan().SequenceEqual(sync))
        {
            throw new InvalidDataException("The Avro sync marker does not match the index.");
        }
    }
}
