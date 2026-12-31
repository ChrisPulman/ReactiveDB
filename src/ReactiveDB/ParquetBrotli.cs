// Copyright (c) 2019-2026 Chris Pulman and contributors. All rights reserved.
// Chris Pulman and contributors licenses this file to you under the MIT license.
// See the LICENSE file in the project root for full license information.

using System.Buffers;
using System.IO.Compression;

namespace ReactiveDB;

/// <summary>Brotli compression for Parquet pages.</summary>
internal static class ParquetBrotli
{
    /// <summary>Compresses a page into a Brotli stream.</summary>
    /// <param name="data">Page bytes.</param>
    /// <param name="level">Optional codec quality.</param>
    /// <returns>Compressed bytes.</returns>
    internal static byte[] Compress(byte[] data, int? level = null)
    {
        ArgumentNullException.ThrowIfNull(data);
        if (data.Length == 0)
        {
            return Convert.FromHexString("06");
        }

        if (level is { } quality)
        {
            const int window = 22;
            var encoded = new byte[BrotliEncoder.GetMaxCompressedLength(data.Length)];
            _ = BrotliEncoder.TryCompress(data, encoded, out var written, quality, window);
            return encoded.AsSpan(0, written).ToArray();
        }

        using var output = new MemoryStream();
        using (var stream = new BrotliStream(output, CompressionLevel.Optimal, true))
        {
            stream.Write(data);
        }

        return output.ToArray();
    }

    /// <summary>Decodes exactly one complete Brotli stream with bounded output.</summary>
    /// <param name="compressed">Compressed bytes.</param>
    /// <param name="expectedLength">Exact uncompressed page size.</param>
    /// <returns>Page bytes.</returns>
    /// <exception cref="InvalidDataException">The stream or its length is invalid.</exception>
    internal static byte[] Decompress(byte[] compressed, int expectedLength)
    {
        ArgumentNullException.ThrowIfNull(compressed);
        ArgumentOutOfRangeException.ThrowIfNegative(expectedLength);
        var output = new byte[expectedLength];
        using BrotliDecoder decoder = default;
        Span<byte> destination = expectedLength == 0 ? stackalloc byte[1] : output;
        var status = decoder.Decompress(compressed, destination, out var consumed, out var written);
        if (status != OperationStatus.Done || consumed != compressed.Length || written != expectedLength)
        {
            throw new InvalidDataException("Invalid Brotli page or unexpected decompressed length.");
        }

        return output;
    }
}
