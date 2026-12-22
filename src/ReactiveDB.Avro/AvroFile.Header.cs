// Copyright (c) 2019-2026 Chris Pulman and contributors. All rights reserved.
// Chris Pulman and contributors licenses this file to you under the MIT license.
// See the LICENSE file in the project root for full license information.

namespace ReactiveDB;

/// <summary>Avro container encoding and decoding.</summary>
public static partial class AvroFile
{
    /// <summary>Writes the object container header and metadata.</summary>
    /// <param name="destination">Destination stream, left open.</param>
    /// <param name="schemaBytes">Validated UTF-8 schema.</param>
    /// <param name="sync">Container synchronization marker.</param>
    /// <param name="codec">Block compression codec.</param>
    /// <param name="token">Execution cancellation.</param>
    /// <returns>A task representing the asynchronous write.</returns>
    private static async Task WriteHeaderAsync(Stream destination, byte[] schemaBytes, byte[] sync, AvroCodec codec, CancellationToken token)
    {
        token.ThrowIfCancellationRequested();
        await using var header = new MemoryStream();
        header.Write("Obj\u0001"u8);
        const int metadataCount = 2;
        WriteLong(header, metadataCount);
        WriteString(header, "avro.schema");
        WriteBytes(header, schemaBytes);
        WriteString(header, "avro.codec");
        WriteBytes(header, codec switch
        {
            AvroCodec.None => "null"u8,
            AvroCodec.Deflate => "deflate"u8,
            AvroCodec.Snappy => "snappy"u8,
            _ => "zstandard"u8,
        });
        WriteLong(header, 0);
        header.Write(sync);
        await destination.WriteAsync(header.GetBuffer().AsMemory(0, (int)header.Length), token).ConfigureAwait(false);
    }
}
