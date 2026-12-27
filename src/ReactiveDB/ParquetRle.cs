// Copyright (c) 2019-2026 Chris Pulman and contributors. All rights reserved.
// Chris Pulman and contributors licenses this file to you under the MIT license.
// See the LICENSE file in the project root for full license information.

using System.Buffers.Binary;

namespace ReactiveDB;

/// <summary>Managed Parquet hybrid unsigned integer codec for levels and dictionary indices.</summary>
internal static class ParquetRle
{
    /// <summary>Format constant MaximumWidth.</summary>
    private const int MaximumWidth = 32;

    /// <summary>Format constant ShiftMask.</summary>
    private const int ShiftMask = 31;

    /// <summary>Format constant FinalShift.</summary>
    private const int FinalShift = 28;

    /// <summary>Format constant FinalMask.</summary>
    private const int FinalMask = 15;

    /// <summary>Format constant Continuation.</summary>
    private const int Continuation = 128;

    /// <summary>Format constant GroupSize.</summary>
    private const int GroupSize = 8;

    /// <summary>Format constant Padding.</summary>
    private const int Padding = 7;

    /// <summary>Format constant PayloadMask.</summary>
    private const int PayloadMask = 127;

    /// <summary>Format constant PrefixSize.</summary>
    private const int PrefixSize = 4;

    /// <summary>Format constant PackedHeader.</summary>
    private const int PackedHeader = 3;

    /// <summary>Encodes values with optional level framing.</summary>
    /// <param name="values">The values argument.</param>
    /// <param name="bitWidth">The bitWidth argument.</param>
    /// <param name="lengthPrefix">The lengthPrefix argument.</param>
    /// <returns>The computed result.</returns>
    /// <exception cref="ArgumentNullException">The array is null.</exception>
    /// <exception cref="ArgumentOutOfRangeException">An argument is out of range.</exception>
    internal static byte[] Encode(uint[] values, int bitWidth, bool lengthPrefix = false)
    {
        ArgumentNullException.ThrowIfNull(values);
        ValidateWidth(bitWidth);
        ValidateValues(values, bitWidth);

        var bytes = new List<byte>();
        for (var offset = 0; offset < values.Length;)
        {
            var count = 1;
            while (count < values.Length - offset && values[offset + count] == values[offset])
            {
                count++;
            }

            if (count >= GroupSize)
            {
                WriteHeader(bytes, (uint)count << 1);
                for (var b = 0; b < (bitWidth + Padding) / GroupSize; b++)
                {
                    bytes.Add((byte)(values[offset] >> (b * GroupSize)));
                }

                offset += count;
            }
            else
            {
                WriteHeader(bytes, PackedHeader);
                count = Math.Min(GroupSize, values.Length - offset);
                Pack(bytes, values, offset, count, bitWidth);
                offset += count;
            }
        }

        if (!lengthPrefix)
        {
            return bytes.ToArray();
        }

        var result = new byte[bytes.Count + PrefixSize];
        BinaryPrimitives.WriteInt32LittleEndian(result, bytes.Count);
        bytes.CopyTo(result, PrefixSize);
        return result;
    }

    /// <summary>Decodes an exact number of values.</summary>
    /// <param name="data">The data argument.</param>
    /// <param name="bitWidth">The bitWidth argument.</param>
    /// <param name="valueCount">The valueCount argument.</param>
    /// <param name="lengthPrefix">The lengthPrefix argument.</param>
    /// <returns>The computed result.</returns>
    /// <exception cref="ArgumentNullException">The array is null.</exception>
    /// <exception cref="ArgumentOutOfRangeException">An argument is out of range.</exception>
    /// <exception cref="InvalidDataException">The payload is malformed.</exception>
    internal static uint[] Decode(byte[] data, int bitWidth, int valueCount, bool lengthPrefix = false)
    {
        ArgumentNullException.ThrowIfNull(data);
        ValidateWidth(bitWidth);
        ArgumentOutOfRangeException.ThrowIfNegative(valueCount);
        var offset = 0;
        if (lengthPrefix)
        {
            if (data.Length < PrefixSize || BinaryPrimitives.ReadUInt32LittleEndian(data) != data.Length - PrefixSize)
            {
                throw new InvalidDataException("Invalid hybrid length prefix.");
            }

            offset = PrefixSize;
        }

        if (valueCount > (long)(data.Length - offset) * GroupSize)
        {
            CheckRunCapacity(data, offset, bitWidth, valueCount);
        }

        var result = new uint[valueCount];
        var written = 0;
        while (written < valueCount)
        {
            var header = ReadHeader(data, ref offset);
            var count = header >> 1;
            if (count == 0)
            {
                throw new InvalidDataException("Empty hybrid run.");
            }

            if ((header & 1) == 0)
            {
                written += ReadRepeated(data, ref offset, bitWidth, result, written, count);
            }
            else
            {
                written += ReadPacked(data, ref offset, bitWidth, result, written, count);
            }
        }

        if (offset != data.Length)
        {
            throw new InvalidDataException("Trailing hybrid data.");
        }

        return result;
    }

    /// <summary>Verifies unusually large expansions against the encoded runs before allocating.</summary>
    /// <param name="data">Encoded hybrid stream.</param>
    /// <param name="offset">First run header.</param>
    /// <param name="bitWidth">Bits per value.</param>
    /// <param name="remaining">Values required by the page.</param>
    /// <exception cref="InvalidDataException">The runs cannot produce the declared count.</exception>
    private static void CheckRunCapacity(byte[] data, int offset, int bitWidth, long remaining)
    {
        while (offset < data.Length)
        {
            var header = ReadHeader(data, ref offset);
            var count = header >> 1;
            var packed = (header & 1) != 0;
            var bytes = packed ? (long)count * bitWidth : (bitWidth + Padding) / GroupSize;
            if (bytes > data.Length - offset)
            {
                break;
            }

            remaining -= packed ? (long)count * GroupSize : count;
            if (remaining <= 0)
            {
                return;
            }

            offset += (int)bytes;
        }

        throw new InvalidDataException("Hybrid count exceeds encoded run capacity.");
    }

    /// <summary>Checks input values against their bit width.</summary>
    /// <param name="values">The values argument.</param>
    /// <param name="bitWidth">The bitWidth argument.</param>
    /// <exception cref="ArgumentOutOfRangeException">An argument is out of range.</exception>
    private static void ValidateValues(uint[] values, int bitWidth)
    {
        var limit = uint.MaxValue >> (MaximumWidth - bitWidth & ShiftMask);
        foreach (var value in values)
        {
            if (bitWidth == 0 ? value != 0 : value > limit)
            {
                throw new ArgumentOutOfRangeException(nameof(values));
            }
        }
    }

    /// <summary>Packs one group.</summary>
    /// <param name="bytes">The bytes argument.</param>
    /// <param name="values">The values argument.</param>
    /// <param name="offset">The offset argument.</param>
    /// <param name="count">The count argument.</param>
    /// <param name="bitWidth">The bitWidth argument.</param>
    private static void Pack(List<byte> bytes, uint[] values, int offset, int count, int bitWidth)
    {
        var packed = new byte[bitWidth];
        for (var i = 0; i < count; i++)
        {
            for (var bit = 0; bit < bitWidth; bit++)
            {
                packed[((i * bitWidth) + bit) / GroupSize] |= (byte)(((values[offset + i] >> bit) & 1) << (((i * bitWidth) + bit) % GroupSize));
            }
        }

        bytes.AddRange(packed);
    }

    /// <summary>Reads a repeated run.</summary>
    /// <param name="data">The data argument.</param>
    /// <param name="offset">The offset argument.</param>
    /// <param name="bitWidth">The bitWidth argument.</param>
    /// <param name="result">The result argument.</param>
    /// <param name="written">The written argument.</param>
    /// <param name="count">The count argument.</param>
    /// <returns>The computed result.</returns>
    /// <exception cref="InvalidDataException">The payload is malformed.</exception>
    private static int ReadRepeated(byte[] data, ref int offset, int bitWidth, uint[] result, int written, uint count)
    {
        var byteCount = (bitWidth + Padding) / GroupSize;
        if (count > result.Length - written || byteCount > data.Length - offset)
        {
            throw new InvalidDataException("Invalid repeated run bounds.");
        }

        uint value = 0;
        for (var b = 0; b < byteCount; b++)
        {
            value |= (uint)data[offset] << (b * GroupSize);
            offset++;
        }

        if (bitWidth < MaximumWidth && value >> bitWidth != 0)
        {
            throw new InvalidDataException("Repeated value exceeds bit width.");
        }

        Array.Fill(result, value, written, (int)count);
        return (int)count;
    }

    /// <summary>Reads a packed run.</summary>
    /// <param name="data">The data argument.</param>
    /// <param name="offset">The offset argument.</param>
    /// <param name="bitWidth">The bitWidth argument.</param>
    /// <param name="result">The result argument.</param>
    /// <param name="written">The written argument.</param>
    /// <param name="count">The count argument.</param>
    /// <returns>The computed result.</returns>
    /// <exception cref="InvalidDataException">The payload is malformed.</exception>
    private static int ReadPacked(byte[] data, ref int offset, int bitWidth, uint[] result, int written, uint count)
    {
        var runCount = (long)count * GroupSize;
        var byteCount = (long)count * bitWidth;
        if (runCount > int.MaxValue || runCount > (long)result.Length - written + Padding || byteCount > data.Length - offset)
        {
            throw new InvalidDataException("Invalid packed run bounds.");
        }

        var take = (int)Math.Min(runCount, result.Length - written);
        for (var i = 0; i < take; i++)
        {
            uint value = 0;
            for (var bit = 0; bit < bitWidth; bit++)
            {
                var position = ((long)i * bitWidth) + bit;
                value |= (uint)((data[offset + (int)(position / GroupSize)] >> (int)(position % GroupSize)) & 1) << bit;
            }

            result[written] = value;
            written++;
        }

        offset += (int)byteCount;
        return take;
    }

    /// <summary>Checks the supported bit width.</summary>
    /// <param name="bitWidth">The bitWidth argument.</param>
    /// <exception cref="ArgumentOutOfRangeException">An argument is out of range.</exception>
    private static void ValidateWidth(int bitWidth)
    {
        if (bitWidth is < 0 or > MaximumWidth)
        {
            throw new ArgumentOutOfRangeException(nameof(bitWidth));
        }
    }

    /// <summary>Writes an unsigned variable length header.</summary>
    /// <param name="bytes">The bytes argument.</param>
    /// <param name="value">The value argument.</param>
    private static void WriteHeader(List<byte> bytes, uint value)
    {
        while (value >= Continuation)
        {
            bytes.Add((byte)(value | Continuation));
            value >>= Padding;
        }

        bytes.Add((byte)value);
    }

    /// <summary>Reads an unsigned variable length header.</summary>
    /// <param name="data">The data argument.</param>
    /// <param name="offset">The offset argument.</param>
    /// <returns>The computed result.</returns>
    /// <exception cref="InvalidDataException">The payload is malformed.</exception>
    private static uint ReadHeader(byte[] data, ref int offset)
    {
        uint value = 0;
        var shift = 0;
        while (true)
        {
            if (offset == data.Length)
            {
                throw new InvalidDataException("Truncated hybrid header.");
            }

            var next = data[offset];
            offset++;
            if (shift == FinalShift && next > FinalMask)
            {
                throw new InvalidDataException("Overflowing hybrid header.");
            }

            value |= (uint)(next & PayloadMask) << shift;
            if ((next & Continuation) == 0)
            {
                return value;
            }

            shift += Padding;
        }
    }
}
