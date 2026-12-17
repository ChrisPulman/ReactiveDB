// Copyright (c) 2019-2026 Chris Pulman and contributors. All rights reserved.
// Chris Pulman and contributors licenses this file to you under the MIT license.
// See the LICENSE file in the project root for full license information.

using System.Buffers.Binary;

namespace ReactiveDB;

/// <summary>Reads bounded compact protocol metadata structures.</summary>
internal static class ParquetCompact
{
    /// <summary>False boolean wire type.</summary>
    private const int FalseType = 2;

    /// <summary>Compact wire constant.</summary>
    private const int Continuation = 128;

    /// <summary>Compact wire constant.</summary>
    private const int CountLimit = 1_048_576;

    /// <summary>Compact wire constant.</summary>
    private const int PayloadMask = 127;

    /// <summary>Compact wire constant.</summary>
    private const int ShortBits = 16;

    /// <summary>Compact wire constant.</summary>
    private const int NibbleMask = 15;

    /// <summary>Compact wire constant.</summary>
    private const int StructType = 12;

    /// <summary>Compact wire constant.</summary>
    private const int MapType = 11;

    /// <summary>Compact wire constant.</summary>
    private const int SetType = 10;

    /// <summary>Compact wire constant.</summary>
    private const int ListType = 9;

    /// <summary>Compact wire constant.</summary>
    private const int DoubleBytes = 8;

    /// <summary>Compact wire constant.</summary>
    private const int VarintBits = 7;

    /// <summary>Compact wire constant.</summary>
    private const int LongType = 6;

    /// <summary>Compact wire constant.</summary>
    private const int IntType = 5;

    /// <summary>Compact wire constant.</summary>
    private const int NibbleBits = 4;

    /// <summary>Compact wire constant.</summary>
    private const int ByteType = 3;

    /// <summary>Compact wire constant.</summary>
    private const int LongBits = 64;

    /// <summary>Compact wire constant.</summary>
    private const int IntBits = 32;

    /// <summary>Reads one structure, consuming its stop marker.</summary>
    /// <param name="data">Wire bytes.</param>
    /// <param name="offset">Cursor.</param>
    /// <returns>Decoded structure.</returns>
    /// <exception cref="FormatException">Invalid input.</exception>
    internal static Dictionary<int, object> Read(byte[] data, ref int offset)
    {
        if (data is null || offset < 0 || offset >= data.Length)
        {
            throw new FormatException("Invalid compact input.");
        }

        return ReadStruct(data, ref offset, 0);
    }

    /// <summary>Reads or validates compact wire data.</summary>
    /// <param name="data">Wire bytes.</param>
    /// <param name="offset">Cursor.</param>
    /// <param name="depth">Depth.</param>
    /// <returns>Decoded structure.</returns>
    /// <exception cref="FormatException">Invalid input.</exception>
    private static Dictionary<int, object> ReadStruct(byte[] data, ref int offset, int depth)
    {
        GuardDepth(depth);
        var result = new Dictionary<int, object>();
        var previous = 0;
        while (true)
        {
            var header = Take(data, ref offset);
            if (header == 0)
            {
                return result;
            }

            var type = header & NibbleMask;
            var delta = header >> NibbleBits;
            var id = delta == 0 ? Integer(data, ref offset, ShortBits) : previous + delta;
            if (id is <= 0 or > short.MaxValue)
            {
                throw new FormatException("Invalid compact field identifier.");
            }

            previous = id;
            result[id] = type is 1 or FalseType ? type == 1 : Value(data, ref offset, type, depth + 1);
        }
    }

    /// <summary>Reads or validates compact wire data.</summary>
    /// <param name="data">The data argument.</param>
    /// <param name="offset">The offset argument.</param>
    /// <param name="type">The type argument.</param>
    /// <param name="depth">The depth argument.</param>
    /// <returns>The decoded value.</returns>
    /// <exception cref="FormatException">The wire input is invalid.</exception>
    private static object Value(byte[] data, ref int offset, int type, int depth)
    {
        GuardDepth(depth);
        switch (type)
        {
            case 1 or FalseType:
            {
                var boolean = Take(data, ref offset);
                return boolean switch { 1 => true, FalseType => false, _ => throw new FormatException("Invalid boolean.") };
            }

            case ByteType:
                return (int)unchecked((sbyte)Take(data, ref offset));
            case NibbleBits:
                return Integer(data, ref offset, ShortBits);
            case IntType:
                return Integer(data, ref offset, IntBits);
            case LongType:
            {
                var raw = Varint(data, ref offset, LongBits);
                return unchecked((long)(raw >> 1) ^ -((long)raw & 1));
            }

            case VarintBits:
            {
                Require(data, offset, DoubleBytes);
                var number = BinaryPrimitives.ReadDoubleLittleEndian(data.AsSpan(offset, DoubleBytes));
                offset += DoubleBytes;
                return number;
            }

            case DoubleBytes:
            {
                var length = Count(data, ref offset);
                Require(data, offset, length);
                var bytes = data.AsSpan(offset, length).ToArray();
                offset += length;
                return bytes;
            }

            case ListType or SetType:
            {
                var header = Take(data, ref offset);
                var count = header >> NibbleBits;
                if (count == NibbleMask)
                {
                    count = Count(data, ref offset);
                }

                Require(data, offset, count);
                var list = new List<object>(count);
                for (var i = 0; i < count; i++)
                {
                    list.Add(Value(data, ref offset, header & NibbleMask, depth + 1));
                }

                return list;
            }

            case MapType:
                return ReadMap(data, ref offset, depth);
            case StructType:
                return ReadStruct(data, ref offset, depth + 1);
            default:
                throw new FormatException("Unknown compact type.");
        }
    }

    /// <summary>Reads map pairs.</summary>
    /// <param name="data">Wire bytes.</param>
    /// <param name="offset">Cursor.</param>
    /// <param name="depth">Nesting depth.</param>
    /// <returns>Alternating keys and values.</returns>
    private static List<object> ReadMap(byte[] data, ref int offset, int depth)
    {
        var pairs = Count(data, ref offset);
        var map = new List<object>();
        if (pairs > 0)
        {
            var types = Take(data, ref offset);
            Require(data, offset, pairs * FalseType);
            for (var i = 0; i < pairs; i++)
            {
                map.Add(Value(data, ref offset, types >> NibbleBits, depth + 1));
                map.Add(Value(data, ref offset, types & NibbleMask, depth + 1));
            }
        }

        return map;
    }

    /// <summary>Reads or validates compact wire data.</summary>
    /// <param name="data">The data argument.</param>
    /// <param name="offset">The offset argument.</param>
    /// <param name="bits">The bits argument.</param>
    /// <returns>The decoded value.</returns>
    /// <exception cref="FormatException">The wire input is invalid.</exception>
    private static int Integer(byte[] data, ref int offset, int bits)
    {
        var raw = Varint(data, ref offset, bits);
        return unchecked((int)(raw >> 1) ^ -((int)raw & 1));
    }

    /// <summary>Reads or validates compact wire data.</summary>
    /// <param name="data">The data argument.</param>
    /// <param name="offset">The offset argument.</param>
    /// <returns>The decoded value.</returns>
    /// <exception cref="FormatException">The wire input is invalid.</exception>
    private static int Count(byte[] data, ref int offset)
    {
        var count = Varint(data, ref offset, IntBits);
        return count <= CountLimit ? (int)count : throw new FormatException("Compact count exceeds limit.");
    }

    /// <summary>Reads or validates compact wire data.</summary>
    /// <param name="data">The data argument.</param>
    /// <param name="offset">The offset argument.</param>
    /// <param name="bits">The bits argument.</param>
    /// <returns>The decoded value.</returns>
    /// <exception cref="FormatException">The wire input is invalid.</exception>
    private static ulong Varint(byte[] data, ref int offset, int bits)
    {
        ulong result = 0;
        for (var shift = 0; shift < bits; shift += VarintBits)
        {
            var value = Take(data, ref offset);
            if ((ulong)(value & PayloadMask) > (ulong.MaxValue >> (LongBits - Math.Min(VarintBits, bits - shift))))
            {
                throw new FormatException("Compact integer overflow.");
            }

            result |= (ulong)(value & PayloadMask) << shift;
            if ((value & Continuation) == 0)
            {
                return result;
            }
        }

        throw new FormatException("Invalid compact integer.");
    }

    /// <summary>Reads or validates compact wire data.</summary>
    /// <param name="data">The data argument.</param>
    /// <param name="offset">The offset argument.</param>
    /// <returns>The decoded value.</returns>
    /// <exception cref="FormatException">The wire input is invalid.</exception>
    private static byte Take(byte[] data, ref int offset)
    {
        Require(data, offset, 1);
        var value = data[offset];
        offset++;
        return value;
    }

    /// <summary>Reads or validates compact wire data.</summary>
    /// <param name="data">The data argument.</param>
    /// <param name="offset">The offset argument.</param>
    /// <param name="count">The count argument.</param>
    /// <exception cref="FormatException">The wire input is invalid.</exception>
    private static void Require(byte[] data, int offset, int count)
    {
        if (count > data.Length - offset)
        {
            throw new FormatException("Truncated compact input.");
        }
    }

    /// <summary>Reads or validates compact wire data.</summary>
    /// <param name="depth">The depth argument.</param>
    /// <exception cref="FormatException">The wire input is invalid.</exception>
    private static void GuardDepth(int depth)
    {
        if (depth > LongBits)
        {
            throw new FormatException("Compact nesting exceeds limit.");
        }
    }
}
