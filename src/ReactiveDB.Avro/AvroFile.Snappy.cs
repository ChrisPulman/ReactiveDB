// Copyright (c) 2019-2026 Chris Pulman and contributors. All rights reserved.
// Chris Pulman and contributors licenses this file to you under the MIT license.
// See the LICENSE file in the project root for full license information.

using System.Buffers.Binary;

namespace ReactiveDB;

/// <summary>Reads and writes Avro Snappy blocks.</summary>
public static partial class AvroFile
{
    /// <summary>Writes a raw Snappy block followed by the Avro checksum.</summary>
    /// <param name="input">Uncompressed block.</param>
    /// <param name="output">Destination stream.</param>
    /// <param name="token">Block cancellation.</param>
    private static void EncodeSnappy(ReadOnlySpan<byte> input, Stream output, CancellationToken token)
    {
        RawSnappyEncoder.Compress(input, output, token);
        Span<byte> checksum = stackalloc byte[sizeof(uint)];
        BinaryPrimitives.WriteUInt32BigEndian(checksum, RawCrc32.Checksum(input, token));
        output.Write(checksum);
    }

    /// <summary>Decodes a bounded Snappy block and validates its checksum.</summary>
    /// <param name="payload">Compressed bytes and trailing checksum.</param>
    /// <param name="token">Block cancellation.</param>
    /// <returns>A stream over the decoded bytes.</returns>
    /// <exception cref="InvalidDataException">The block or checksum is invalid.</exception>
    private static MemoryStream DecodeSnappy(byte[] payload, CancellationToken token)
    {
        if (payload.Length < sizeof(uint))
        {
            throw new InvalidDataException("Invalid Avro Snappy block.");
        }

        var checksumOffset = payload.Length - sizeof(uint);
        byte[] decoded;
        try
        {
            // A copy emits at most 64 bytes per three input bytes, even for overlapping matches.
            const int expansionBound = 22;
            decoded = RawSnappy.Decompress(payload.AsSpan(0, checksumOffset), (int)Math.Min(MaximumBytes, (long)checksumOffset * expansionBound), token);
        }
        catch (FormatException error)
        {
            throw new InvalidDataException("Invalid Avro Snappy block.", error);
        }

        var checksum = BinaryPrimitives.ReadUInt32BigEndian(payload.AsSpan(checksumOffset));
        if (checksum != RawCrc32.Checksum(decoded, token))
        {
            throw new InvalidDataException("Invalid Avro Snappy checksum.");
        }

        return ReadBlock(decoded);
    }
}
