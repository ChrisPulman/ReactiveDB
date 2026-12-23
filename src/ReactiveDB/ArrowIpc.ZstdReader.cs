// Copyright (c) 2019-2026 Chris Pulman and contributors. All rights reserved.
// Chris Pulman and contributors licenses this file to you under the MIT license.
// See the LICENSE file in the project root for full license information.

using System.Buffers.Binary;

namespace ReactiveDB;

/// <summary>Bounded Arrow IPC buffer decompression.</summary>
public static partial class ArrowIpc
{
    /// <summary>LZ4 frame codec identifier.</summary>
    private const byte Lz4Codec = 0;

    /// <summary>Zstandard codec identifier in BodyCompression.</summary>
    private const byte ZstdCodec = 1;

    /// <summary>Reads the optional per-buffer codec.</summary>
    /// <param name="batch">Record batch metadata.</param>
    /// <returns>The codec, or null for an ordinary batch.</returns>
    /// <exception cref="NotSupportedException">Unknown compression method or codec.</exception>
    private static byte? ReadCodec(ArrowFlatTable batch)
    {
        if (batch.ReadTable(BatchCompressionField) is not { } compression)
        {
            return null;
        }

        var codec = compression.ReadByte(0);
        if (codec > ZstdCodec || compression.ReadByte(1) != 0)
        {
            throw new NotSupportedException("Only LZ4 frame and Zstandard per-buffer compression is supported for Arrow IPC.");
        }

        return codec;
    }

    /// <summary>Decodes an exact-length frame into bounded storage.</summary>
    /// <param name="decoder">Batch decoder.</param>
    /// <param name="source">Compressed payload.</param>
    /// <param name="size">Validated decoded length.</param>
    /// <returns>Decoded payload.</returns>
    /// <exception cref="FormatException">The frame is invalid or has the wrong size.</exception>
    private static byte[] DecodeZstd(ZstdSharp.Decompressor decoder, ReadOnlySpan<byte> source, int size)
    {
        try
        {
            var result = GC.AllocateUninitializedArray<byte>(size);
            if (decoder.Unwrap(source, result) != size)
            {
                throw new FormatException("Arrow Zstandard buffer length mismatch.");
            }

            return result;
        }
        catch (ZstdSharp.ZstdException exception)
        {
            throw new FormatException("Invalid Arrow Zstandard frame.", exception);
        }
    }

    /// <summary>Resolves buffers and limits their total expansion within this batch.</summary>
    /// <param name="batch">Record batch metadata.</param>
    /// <param name="start">Buffer vector location.</param>
    /// <param name="body">Encoded message body.</param>
    /// <param name="compressed">Whether buffers have compression prefixes.</param>
    /// <param name="decoder">Optional Zstandard decoder.</param>
    /// <param name="budget">Cumulative read budget.</param>
    private ref struct BatchBuffers(ArrowFlatTable batch, int start, byte[] body, bool compressed, ZstdSharp.Decompressor? decoder, ReadBudget budget)
    {
        /// <summary>Maximum remaining decompressed bytes in this batch.</summary>
        private int _remaining = MaximumBodyBytes;

        /// <summary>Reads one logical buffer, borrowing uncompressed data directly.</summary>
        /// <param name="index">Buffer ordinal.</param>
        /// <returns>Decoded buffer bytes.</returns>
        /// <exception cref="FormatException">Invalid prefix, frame or length.</exception>
        internal ReadOnlyMemory<byte> Read(int index)
        {
            var source = Slice(batch, start, index, body);
            if (!compressed || source.IsEmpty)
            {
                return source;
            }

            if (source.Length < sizeof(long))
            {
                throw new FormatException("Truncated Arrow compressed buffer prefix.");
            }

            var length = BinaryPrimitives.ReadInt64LittleEndian(source.Span);
            var payload = source[sizeof(long)..];
            var size = length == -1 ? payload.Length : length;
            if (size < 0 || size > _remaining)
            {
                throw new FormatException("Invalid Arrow decoded buffer length.");
            }

            budget.ConsumeDecoded((int)size);
            _remaining -= (int)size;
            return DecodePayload(payload, length);
        }

        /// <summary>Accepts raw fallback buffers and empty prefixes from external writers.</summary>
        /// <param name="payload">Buffer without its prefix.</param>
        /// <param name="length">Validated length or raw fallback marker.</param>
        /// <returns>Uncompressed data.</returns>
        private readonly ReadOnlyMemory<byte> DecodePayload(ReadOnlyMemory<byte> payload, long length)
        {
            if (length == -1 || (length == 0 && payload.IsEmpty))
            {
                return payload;
            }

            return decoder is null ? ArrowLz4Frame.Decode(payload.Span, (int)length) : DecodeZstd(decoder, payload.Span, (int)length);
        }
    }
}
