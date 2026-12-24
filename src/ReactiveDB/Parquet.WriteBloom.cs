// Copyright (c) 2019-2026 Chris Pulman and contributors. All rights reserved.
// Chris Pulman and contributors licenses this file to you under the MIT license.
// See the LICENSE file in the project root for full license information.

using System.Buffers;
using System.Buffers.Binary;
using System.Text;

namespace ReactiveDB;

/// <summary>Writes Bloom filters for physical Parquet column values.</summary>
public static partial class Parquet
{
    /// <summary>Stack storage for numeric values and short UTF-8 strings.</summary>
    private const int BloomScratchSize = 256;

    /// <summary>Builds a filter for all non-null physical values of a non-Boolean leaf.</summary>
    /// <param name="leaf">Buffered physical values.</param>
    /// <param name="byteCount">Filter block bytes.</param>
    /// <param name="token">Cancellation signal.</param>
    /// <returns>The populated filter.</returns>
    private static ParquetBloomFilter WriteBloom(WriteLeaf leaf, int byteCount, CancellationToken token)
    {
        token.ThrowIfCancellationRequested();
        var filter = new ParquetBloomFilter(byteCount);
        Span<byte> scratch = stackalloc byte[BloomScratchSize];
        foreach (var value in leaf.Values)
        {
            token.ThrowIfCancellationRequested();
            AddBloomValue(filter, value, scratch);
        }

        return filter;
    }

    /// <summary>Hashes a physical value without a byte-array length prefix.</summary>
    /// <param name="filter">Destination filter.</param>
    /// <param name="value">Validated non-null physical value.</param>
    /// <param name="scratch">Reusable numeric and short-text buffer.</param>
    private static void AddBloomValue(ParquetBloomFilter filter, object value, Span<byte> scratch)
    {
        if (value is int integer)
        {
            BinaryPrimitives.WriteInt32LittleEndian(scratch, integer);
            filter.AddPhysical(scratch[..sizeof(int)]);
        }
        else if (value is long wide)
        {
            BinaryPrimitives.WriteInt64LittleEndian(scratch, wide);
            filter.AddPhysical(scratch[..sizeof(long)]);
        }
        else if (value is float single)
        {
            BinaryPrimitives.WriteSingleLittleEndian(scratch, single);
            filter.AddPhysical(scratch[..sizeof(float)]);
        }
        else if (value is double number)
        {
            BinaryPrimitives.WriteDoubleLittleEndian(scratch, number);
            filter.AddPhysical(scratch[..sizeof(double)]);
        }
        else if (value is string text)
        {
            AddBloomText(filter, text, scratch);
        }
        else
        {
            filter.AddPhysical((byte[])value);
        }
    }

    /// <summary>Hashes a UTF-8 string using stack or pooled temporary storage.</summary>
    /// <param name="filter">Destination filter.</param>
    /// <param name="value">Physical string value.</param>
    /// <param name="scratch">Reusable short-text buffer.</param>
    private static void AddBloomText(ParquetBloomFilter filter, string value, Span<byte> scratch)
    {
        var length = Encoding.UTF8.GetByteCount(value);
        if (length <= scratch.Length)
        {
            var written = Encoding.UTF8.GetBytes(value.AsSpan(), scratch);
            filter.AddPhysical(scratch[..written]);
            return;
        }

        var rented = ArrayPool<byte>.Shared.Rent(length);
        try
        {
            var written = Encoding.UTF8.GetBytes(value.AsSpan(), rented);
            filter.AddPhysical(rented.AsSpan(0, written));
        }
        finally
        {
            ArrayPool<byte>.Shared.Return(rented);
        }
    }
}
