// Copyright (c) 2019-2026 Chris Pulman and contributors. All rights reserved.
// Chris Pulman and contributors licenses this file to you under the MIT license.
// See the LICENSE file in the project root for full license information.

using System.Buffers.Binary;

namespace ReactiveDB;

/// <summary>Bounded Arrow IPC buffer decompression.</summary>
public static partial class ArrowIpc
{
    /// <summary>Zstandard codec identifier in BodyCompression.</summary>
    private const byte ZstdCodec = 1;

    /// <summary>Opens one decoder per compressed batch.</summary>
    /// <param name="batch">Record batch metadata.</param>
    /// <returns>The decoder, or null for an ordinary batch.</returns>
    /// <exception cref="NotSupportedException">Unknown compression method or codec.</exception>
    private static ZstdSharp.Decompressor? OpenDecoder(ArrowFlatTable batch)
    {
        if (batch.ReadTable(BatchCompressionField) is not { } compression)
        {
            return null;
        }

        if (compression.ReadByte(0) != ZstdCodec || compression.ReadByte(1) != 0)
        {
            throw new NotSupportedException("Only Zstandard per-buffer compression is supported for Arrow IPC.");
        }

        return new();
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
    /// <param name="decoder">Optional compression context.</param>
    /// <param name="budget">Cumulative read budget.</param>
    private ref struct BatchBuffers(ArrowFlatTable batch, int start, byte[] body, ZstdSharp.Decompressor? decoder, ReadBudget budget)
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
            if (decoder is null || source.IsEmpty)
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
            return length == -1 ? payload : DecodeZstd(decoder, payload.Span, (int)size);
        }
    }
}
