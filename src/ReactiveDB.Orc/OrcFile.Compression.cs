// Copyright (c) 2019-2026 Chris Pulman and contributors. All rights reserved.
// Chris Pulman and contributors licenses this file to you under the MIT license.
// See the LICENSE file in the project root for full license information.

using System.Buffers;
using System.IO.Compression;

namespace ReactiveDB;

/// <summary>Reads Apache ORC streams.</summary>
public static partial class OrcFile
{
    /// <summary>Raw DEFLATE compression.</summary>
    private const ulong ZlibCodec = 1;

    /// <summary>Raw Snappy compression.</summary>
    private const ulong SnappyCodec = 2;

    /// <summary>Raw LZO1X compression.</summary>
    private const ulong LzoCodec = 3;

    /// <summary>Raw LZ4 compression.</summary>
    private const ulong Lz4Codec = 4;

    /// <summary>Zstandard compression.</summary>
    private const ulong ZstandardCodec = 5;

    /// <summary>Expands a sequence of independent framed ORC blocks.</summary>
    /// <param name="input">The compressed stream including block headers.</param>
    /// <param name="compression">Validated codec and maximum expanded block size.</param>
    /// <param name="remaining">Available bytes for this stream.</param>
    /// <param name="token">The cancellation token.</param>
    /// <returns>The expanded stream.</returns>
    /// <exception cref="FormatException">The compression framing or contents are invalid.</exception>
    private static ReadOnlyMemory<byte> InflateOrc(ReadOnlySpan<byte> input, Compression compression, int remaining, CancellationToken token)
    {
        const int headerBytes = 3;
        const int byteBits = 8;
        const int lastHeaderByte = 2;
        const int originalMask = 1;
        const int lengthShift = 1;
        const int bufferBytes = 8192;
        using var output = new MemoryStream();
        var buffer = compression.Codec == ZlibCodec ? new byte[Math.Min(bufferBytes, compression.Size)] : [];
        var offset = 0;
        while (offset < input.Length)
        {
            token.ThrowIfCancellationRequested();
            if (input.Length - offset < headerBytes)
            {
                throw new FormatException("Truncated ORC compression header.");
            }

            var header = input[offset] | (input[offset + 1] << byteBits) | (input[offset + lastHeaderByte] << (byteBits * lastHeaderByte));
            offset += headerBytes;
            var length = header >> lengthShift;
            if (length == 0 || length > input.Length - offset)
            {
                throw new FormatException("Invalid ORC compression block length.");
            }

            var block = input.Slice(offset, length);
            offset += length;
            var capacity = Math.Min(compression.Size, remaining - (int)output.Length);
            if ((header & originalMask) != 0)
            {
                if (length > capacity)
                {
                    throw new FormatException("ORC compression limit exceeded.");
                }

                output.Write(block);
                continue;
            }

            if (compression.Codec == ZlibCodec)
            {
                InflateOrcBlock(block, compression.Size, output, buffer, remaining, token);
            }
            else
            {
                DecodeBlock(compression.Codec, block, capacity, output);
            }
        }

        return output.GetBuffer().AsMemory(0, (int)output.Length);
    }

    /// <summary>Decodes a block without trusting the size reported by its contents.</summary>
    /// <param name="codec">Validated non-DEFLATE codec.</param>
    /// <param name="block">One compressed chunk.</param>
    /// <param name="capacity">Remaining output allowance for the chunk.</param>
    /// <param name="output">Stream accumulator.</param>
    /// <exception cref="FormatException">Invalid or oversized block.</exception>
    private static void DecodeBlock(ulong codec, ReadOnlySpan<byte> block, int capacity, MemoryStream output)
    {
        if (codec == SnappyCodec)
        {
            output.Write(RawSnappy.Decompress(block, capacity));
            return;
        }

        var buffer = ArrayPool<byte>.Shared.Rent(capacity);
        try
        {
            var destination = buffer.AsSpan(0, capacity);
            var written = codec switch
            {
                LzoCodec => OrcLzo.Decode(block, destination),
                Lz4Codec => RawLz4.Decode(block, destination),
                _ => DecodeZstandard(block, destination),
            };
            output.Write(destination[..written]);
        }
        finally
        {
            ArrayPool<byte>.Shared.Return(buffer, clearArray: true);
        }
    }

    /// <summary>Decodes all Zstandard frames within a single ORC chunk.</summary>
    /// <param name="block">Encoded frames.</param>
    /// <param name="destination">Bounded output.</param>
    /// <returns>Decoded byte count.</returns>
    /// <exception cref="FormatException">Invalid or oversized frame.</exception>
    private static int DecodeZstandard(ReadOnlySpan<byte> block, Span<byte> destination)
    {
        try
        {
            using var decoder = new ZstdSharp.Decompressor();
            return decoder.Unwrap(block, destination);
        }
        catch (ZstdSharp.ZstdException exception)
        {
            throw new FormatException("Invalid or oversized ORC Zstandard block.", exception);
        }
    }

    /// <summary>Expands a bounded raw DEFLATE block.</summary>
    /// <param name="block">Encoded bytes.</param>
    /// <param name="blockSize">Block output limit.</param>
    /// <param name="output">Accumulated output.</param>
    /// <param name="buffer">Copy buffer.</param>
    /// <param name="remaining">Available bytes for this stream.</param>
    /// <param name="token">Cancellation token.</param>
    /// <exception cref="FormatException">Invalid block.</exception>
    private static void InflateOrcBlock(ReadOnlySpan<byte> block, int blockSize, MemoryStream output, byte[] buffer, int remaining, CancellationToken token)
    {
        using var source = new DeflateInput(block.ToArray());
        using var inflater = new DeflateStream(source, CompressionMode.Decompress);
        var expanded = 0;
        try
        {
            int read;
            while ((read = inflater.Read(buffer)) != 0)
            {
                token.ThrowIfCancellationRequested();
                if (read > Math.Min(blockSize - expanded, remaining - output.Length))
                {
                    throw new FormatException("ORC compression limit exceeded.");
                }

                expanded += read;
                output.Write(buffer, 0, read);
            }
        }
        catch (InvalidDataException exception)
        {
            throw new FormatException("Invalid ORC DEFLATE block.", exception);
        }
    }

    /// <summary>Compression parameters shared by all streams of one file.</summary>
    /// <param name="Codec">Postscript compression kind.</param>
    /// <param name="Size">Maximum expanded chunk length.</param>
    private readonly record struct Compression(ulong Codec, int Size);

    /// <summary>Detects reads past a compressed chunk before the final DEFLATE block.</summary>
    /// <param name="bytes">Raw compressed bytes.</param>
    private sealed class DeflateInput(byte[] bytes) : MemoryStream(bytes, false)
    {
        /// <inheritdoc/>
        public override int Read(byte[] buffer, int offset, int count)
        {
            var read = base.Read(buffer, offset, count);
            return read > 0 ? read : throw new FormatException("Truncated ORC DEFLATE block.");
        }
    }
}
