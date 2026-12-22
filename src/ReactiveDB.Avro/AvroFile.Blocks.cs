// Copyright (c) 2019-2026 Chris Pulman and contributors. All rights reserved.
// Chris Pulman and contributors licenses this file to you under the MIT license.
// See the LICENSE file in the project root for full license information.

using System.IO.Compression;

namespace ReactiveDB;

/// <summary>Avro container encoding and decoding.</summary>
public static partial class AvroFile
{
    /// <summary>Writes one buffered object container block.</summary>
    /// <param name="destination">Container stream, left open.</param>
    /// <param name="block">Encoded records, preserved after writing.</param>
    /// <param name="count">Number of encoded records.</param>
    /// <param name="sync">Container synchronization marker.</param>
    /// <param name="codec">Block compression codec.</param>
    /// <param name="token">Execution cancellation.</param>
    /// <returns>The asynchronous write operation.</returns>
    /// <exception cref="InvalidDataException">The encoded block exceeds its size limit.</exception>
    private static async Task WriteBlockAsync(Stream destination, MemoryStream block, int count, byte[] sync, AvroCodec codec, CancellationToken token)
    {
        token.ThrowIfCancellationRequested();

        await using var compressed = codec != AvroCodec.None ? new BoundedBlock() : null;
        if (compressed is not null)
        {
            var input = block.GetBuffer().AsMemory(0, checked((int)block.Length));
            if (codec == AvroCodec.Deflate)
            {
                await using var compressor = new DeflateStream(compressed, CompressionLevel.Optimal, leaveOpen: true);
                await compressor.WriteAsync(input, token).ConfigureAwait(false);
            }
            else if (codec == AvroCodec.Snappy)
            {
                EncodeSnappy(input.Span, compressed, token);
            }
            else
            {
                EncodeZstandard(input.Span, compressed);
            }

            token.ThrowIfCancellationRequested();
        }

        var payload = compressed ?? block;
        const int headerCapacity = 20;
        await using var header = new MemoryStream(headerCapacity);
        WriteLong(header, count);
        WriteLong(header, payload.Length);
        await destination.WriteAsync(header.GetBuffer().AsMemory(0, checked((int)header.Length)), token).ConfigureAwait(false);
        await destination.WriteAsync(payload.GetBuffer().AsMemory(0, checked((int)payload.Length)), token).ConfigureAwait(false);
        await destination.WriteAsync(sync.AsMemory(), token).ConfigureAwait(false);
    }
}
