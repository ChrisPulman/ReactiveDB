// Copyright (c) 2019-2026 Chris Pulman and contributors. All rights reserved.
// Chris Pulman and contributors licenses this file to you under the MIT license.
// See the LICENSE file in the project root for full license information.

namespace ReactiveDB;

/// <summary>Parquet BYTE_STREAM_SPLIT codec for non-null fixed-width physical values.</summary>
internal static class ParquetByteStreamSplit
{
    /// <summary>Encodes fixed-width values into consecutive byte streams.</summary>
    /// <param name="type">Physical type name.</param>
    /// <param name="values">Non-null physical values.</param>
    /// <param name="fixedLength">Width of a fixed-length byte array.</param>
    /// <returns>The encoded bytes.</returns>
    internal static byte[] Encode(string type, object[] values, int fixedLength = 0)
    {
        ArgumentNullException.ThrowIfNull(values);
        var width = Width(type, fixedLength);
        var plain = ParquetPlain.Encode(type, values, fixedLength);
        var result = new byte[plain.Length];
        for (var i = 0; i < values.Length; i++)
        {
            for (var b = 0; b < width; b++)
            {
                result[(b * values.Length) + i] = plain[(i * width) + b];
            }
        }

        return result;
    }

    /// <summary>Decodes an exact number of fixed-width values.</summary>
    /// <param name="type">Physical type name.</param>
    /// <param name="data">Encoded byte streams.</param>
    /// <param name="count">Number of non-null values.</param>
    /// <param name="fixedLength">Width of a fixed-length byte array.</param>
    /// <returns>The decoded values.</returns>
    /// <exception cref="FormatException">The payload length is incorrect.</exception>
    internal static object[] Decode(string type, byte[] data, int count, int fixedLength = 0)
    {
        ArgumentNullException.ThrowIfNull(data);
        ArgumentOutOfRangeException.ThrowIfNegative(count);
        var width = Width(type, fixedLength);
        if ((long)count * width != data.Length)
        {
            throw new FormatException("Invalid BYTE_STREAM_SPLIT payload length.");
        }

        var plain = new byte[data.Length];
        for (var i = 0; i < count; i++)
        {
            for (var b = 0; b < width; b++)
            {
                plain[(i * width) + b] = data[(b * count) + i];
            }
        }

        return ParquetPlain.Decode(type, plain, count, fixedLength);
    }

    /// <summary>Checks the physical type and obtains its width.</summary>
    /// <param name="type">Physical type name.</param>
    /// <param name="fixedLength">Schema width.</param>
    /// <returns>Width in bytes.</returns>
    /// <exception cref="ArgumentException">Unsupported type or fixed width.</exception>
    private static int Width(string type, int fixedLength)
    {
        ArgumentNullException.ThrowIfNull(type);
        return type switch
        {
            "INT32" or "FLOAT" => sizeof(int),
            "INT64" or "DOUBLE" => sizeof(long),
            "FIXED_LEN_BYTE_ARRAY" when fixedLength > 0 => fixedLength,
            _ => throw new ArgumentException("Unsupported physical type or invalid fixed length.", nameof(type)),
        };
    }
}
