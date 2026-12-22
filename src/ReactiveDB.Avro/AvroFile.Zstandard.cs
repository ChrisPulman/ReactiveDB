// Copyright (c) 2019-2026 Chris Pulman and contributors. All rights reserved.
// Chris Pulman and contributors licenses this file to you under the MIT license.
// See the LICENSE file in the project root for full license information.

using ZstdSharp;
using ZstdSharp.Unsafe;

namespace ReactiveDB;

/// <summary>Avro object container compression.</summary>
public static partial class AvroFile
{
    /// <summary>Largest decoder window, matching the 64 MiB block limit.</summary>
    private const int ZstandardWindowLog = 26;

    /// <summary>Encodes a block with the managed Zstandard codec.</summary>
    /// <param name="input">Uncompressed block.</param>
    /// <param name="output">Destination retained by the caller.</param>
    private static void EncodeZstandard(ReadOnlySpan<byte> input, Stream output)
    {
        using var compressor = new CompressionStream(output);
        compressor.Write(input);
    }

    /// <summary>Decodes Zstandard frames without trusting declared content sizes.</summary>
    /// <param name="payload">Compressed block.</param>
    /// <param name="token">Checked between decompression buffers.</param>
    /// <returns>A rewound, bounded decoded block owned by the caller.</returns>
    /// <exception cref="InvalidDataException">The frame is invalid, truncated, or exceeds the block limit.</exception>
    private static MemoryStream DecodeZstandard(byte[] payload, CancellationToken token)
    {
        if (payload.Length == 0)
        {
            throw new InvalidDataException("Missing Zstandard frame.");
        }

        var decoded = new MemoryStream();
        try
        {
            using var source = new MemoryStream(payload, false);
            using var decompressor = new DecompressionStream(source, bufferSize: DecodeBufferBytes);
            decompressor.SetParameter(ZSTD_dParameter.ZSTD_d_windowLogMax, ZstandardWindowLog);
            Span<byte> buffer = stackalloc byte[DecodeBufferBytes];
            int read;
            while ((read = decompressor.Read(buffer)) != 0)
            {
                token.ThrowIfCancellationRequested();
                if (decoded.Length + read > MaximumBytes)
                {
                    throw new InvalidDataException("Decoded Avro block exceeds the size limit.");
                }

                decoded.Write(buffer[..read]);
            }

            decoded.Position = 0;
            return decoded;
        }
        catch (ZstdException exception)
        {
            decoded.Dispose();
            throw new InvalidDataException("Invalid Zstandard Avro block.", exception);
        }
        catch (EndOfStreamException exception)
        {
            decoded.Dispose();
            throw new InvalidDataException("Truncated Zstandard Avro block.", exception);
        }
        catch
        {
            decoded.Dispose();
            throw;
        }
    }
}
