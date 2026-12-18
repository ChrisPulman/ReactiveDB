// Copyright (c) 2019-2026 Chris Pulman and contributors. All rights reserved.
// Chris Pulman and contributors licenses this file to you under the MIT license.
// See the LICENSE file in the project root for full license information.

using System.Buffers.Binary;

namespace ReactiveDB;

/// <summary>Decodes adaptive lossless floating point pages.</summary>
internal static class ParquetAlp
{
    /// <summary>Page header width.</summary>
    private const int HeaderSize = 7;

    /// <summary>Directory entry width.</summary>
    private const int OffsetSize = 4;

    /// <summary>Bits in a byte.</summary>
    private const int ByteBits = 8;

    /// <summary>Smallest vector exponent.</summary>
    private const int MinLog = 3;

    /// <summary>Largest vector exponent.</summary>
    private const int MaxLog = 15;

    /// <summary>Maximum decimal exponent for binary32.</summary>
    private const int FloatExponent = 10;

    /// <summary>Maximum decimal exponent for binary64.</summary>
    private const int DoubleExponent = 18;

    /// <summary>Correctly rounded decimal factors.</summary>
    private static readonly double[] Powers = [1e0, 1e1, 1e2, 1e3, 1e4, 1e5, 1e6, 1e7, 1e8, 1e9, 1e10, 1e11, 1e12, 1e13, 1e14, 1e15, 1e16, 1e17, 1e18];

    /// <summary>Correctly rounded reciprocal factors.</summary>
    private static readonly double[] Inverse = [1e0, 1e-1, 1e-2, 1e-3, 1e-4, 1e-5, 1e-6, 1e-7, 1e-8, 1e-9, 1e-10, 1e-11, 1e-12, 1e-13, 1e-14, 1e-15, 1e-16, 1e-17, 1e-18];

    /// <summary>Decodes a complete page.</summary>
    /// <param name="type">Physical type.</param>
    /// <param name="data">Page bytes.</param>
    /// <param name="count">Expected non-null count.</param>
    /// <returns>Physical values.</returns>
    /// <exception cref="FormatException">Malformed page.</exception>
    internal static object[] Decode(string type, byte[] data, int count)
    {
        ArgumentNullException.ThrowIfNull(type);
        ArgumentNullException.ThrowIfNull(data);
        ArgumentOutOfRangeException.ThrowIfNegative(count);
        if (type is not ("FLOAT" or "DOUBLE"))
        {
            throw new FormatException("ALP requires FLOAT or DOUBLE.");
        }

        ValidateHeader(data, count);

        var size = 1 << data[2];
        var vectors = ((long)count + size - 1) / size;
        var directoryEnd = HeaderSize + (vectors * OffsetSize);
        if (directoryEnd > data.Length || (count == 0 && data.Length != HeaderSize))
        {
            throw new FormatException("Invalid ALP directory.");
        }

        var result = new object[count];
        var start = (int)directoryEnd;
        for (var vector = 0; vector < vectors; vector++)
        {
            var offset = BinaryPrimitives.ReadUInt32LittleEndian(data.AsSpan(HeaderSize + (vector * OffsetSize)));
            var end = vector + 1 == vectors ? data.Length : (long)HeaderSize + BinaryPrimitives.ReadUInt32LittleEndian(data.AsSpan(HeaderSize + ((vector + 1) * OffsetSize)));
            if (!ValidOffset(offset, start, end, data.Length))
            {
                throw new FormatException("Invalid ALP vector offset.");
            }

            var first = vector * size;
            DecodeVector(type == "FLOAT", data.AsSpan(start, (int)end - start), result, first, Math.Min(size, count - first));
            start = (int)end;
        }

        return result;
    }

    /// <summary>Validates the fixed header.</summary>
    /// <param name="data">Page bytes.</param>
    /// <param name="count">Expected count.</param>
    /// <exception cref="FormatException">Malformed header.</exception>
    private static void ValidateHeader(byte[] data, int count)
    {
        if (data.Length < HeaderSize || data[0] != 0 || data[1] != 0 || data[2] < MinLog || data[2] > MaxLog
            || BinaryPrimitives.ReadInt32LittleEndian(data.AsSpan(MinLog)) != count)
        {
            throw new FormatException("Invalid ALP page header.");
        }
    }

    /// <summary>Decodes one bounded vector.</summary>
    /// <param name="single">Whether values use binary32.</param>
    /// <param name="data">Vector bytes.</param>
    /// <param name="result">Destination values.</param>
    /// <param name="first">Destination offset.</param>
    /// <param name="count">Vector length.</param>
    /// <exception cref="FormatException">Malformed vector.</exception>
    private static void DecodeVector(bool single, ReadOnlySpan<byte> data, object[] result, int first, int count)
    {
        var width = single ? sizeof(float) : sizeof(double);
        var header = OffsetSize + width + 1;
        if (data.Length < header)
        {
            throw new FormatException("Truncated ALP vector.");
        }

        var exponent = data[0];
        var factor = data[1];
        var exceptions = BinaryPrimitives.ReadUInt16LittleEndian(data[sizeof(ushort)..]);
        var bits = data[header - 1];
        var packed = ((count * bits) + ByteBits - 1) / ByteBits;
        ValidateDimensions(single, data.Length, count, header + packed, (exponent, factor, bits, exceptions));

        DecodePacked(single, data, result, first, count);

        var positions = header + packed;
        var values = positions + (exceptions * sizeof(ushort));
        var seen = new HashSet<ushort>();
        for (var i = 0; i < exceptions; i++)
        {
            var position = BinaryPrimitives.ReadUInt16LittleEndian(data[(positions + (i * sizeof(ushort)))..]);
            if (position >= count || !seen.Add(position))
            {
                throw new FormatException("Invalid ALP exception position.");
            }

            var value = data[(values + (i * width))..];
            if (single)
            {
                result[first + position] = BitConverter.Int32BitsToSingle(BinaryPrimitives.ReadInt32LittleEndian(value));
            }
            else
            {
                result[first + position] = BitConverter.Int64BitsToDouble(BinaryPrimitives.ReadInt64LittleEndian(value));
            }
        }
    }

    /// <summary>Unpacks integer deltas and applies decimal factors.</summary>
    /// <param name="single">Binary32 selection.</param>
    /// <param name="data">Vector bytes.</param>
    /// <param name="result">Destination.</param>
    /// <param name="first">Destination offset.</param>
    /// <param name="count">Value count.</param>
    private static void DecodePacked(bool single, ReadOnlySpan<byte> data, object[] result, int first, int count)
    {
        var header = OffsetSize + (single ? sizeof(float) : sizeof(double)) + 1;
        var bits = data[header - 1];
        var frame = single ? BinaryPrimitives.ReadInt32LittleEndian(data[OffsetSize..]) : BinaryPrimitives.ReadInt64LittleEndian(data[OffsetSize..]);
        var factor = data[1];
        var exponent = data[0];
        for (var i = 0; i < count; i++)
        {
            ulong delta = 0;
            for (var bit = 0; bit < bits; bit++)
            {
                var position = (i * bits) + bit;
                delta |= (ulong)((data[header + (position / ByteBits)] >> (position % ByteBits)) & 1) << bit;
            }

            var integer = unchecked((long)((ulong)frame + delta));
            if (single)
            {
                var scaled = unchecked((int)integer) * (float)Powers[factor];
                result[first + i] = scaled * (float)Inverse[exponent];
            }
            else
            {
                var scaled = integer * Powers[factor];
                result[first + i] = scaled * Inverse[exponent];
            }
        }
    }

    /// <summary>Checks directory boundaries.</summary>
    /// <param name="offset">Relative start.</param>
    /// <param name="start">Expected start.</param>
    /// <param name="end">End position.</param>
    /// <param name="length">Page length.</param>
    /// <returns>Whether the range is valid.</returns>
    private static bool ValidOffset(uint offset, int start, long end, int length) =>
        (long)HeaderSize + offset == start && end >= start && end <= length;

    /// <summary>Validates vector dimensions.</summary>
    /// <param name="single">Binary32 selection.</param>
    /// <param name="length">Vector bytes.</param>
    /// <param name="count">Vector count.</param>
    /// <param name="packedEnd">End of packed values.</param>
    /// <param name="info">Encoding parameters.</param>
    /// <exception cref="FormatException">Malformed dimensions.</exception>
    private static void ValidateDimensions(bool single, int length, int count, int packedEnd, (int Exponent, int Factor, int Bits, int Exceptions) info)
    {
        var width = single ? sizeof(float) : sizeof(double);
        if (info.Exponent > (single ? FloatExponent : DoubleExponent) || info.Factor > info.Exponent || info.Bits > width * ByteBits
            || info.Exceptions > count || packedEnd + (info.Exceptions * (sizeof(ushort) + width)) != length)
        {
            throw new FormatException("Invalid ALP vector dimensions.");
        }
    }
}
