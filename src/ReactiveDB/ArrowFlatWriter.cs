// Copyright (c) 2019-2026 Chris Pulman and contributors. All rights reserved.
// Chris Pulman and contributors licenses this file to you under the MIT license.
// See the LICENSE file in the project root for full license information.

using System.Buffers.Binary;
using System.Text;

namespace ReactiveDB;

/// <summary>Serializes aligned forward-referencing FlatBuffers tables for Arrow IPC metadata.</summary>
/// <remarks>
/// Table fields are keyed by field index. Supported values are <see cref="byte"/>, <see cref="bool"/>, <see cref="short"/>,
/// <see cref="int"/>, <see cref="long"/>, <see cref="string"/>, nested tables, table vectors and <see cref="ArrowFlatStructs"/>.
/// </remarks>
internal sealed class ArrowFlatWriter
{
    /// <summary>Width of offsets and lengths.</summary>
    private const int OffsetSize = 4;

    /// <summary>Width and alignment of 64-bit scalars and structs.</summary>
    private const int LongSize = 8;

    /// <summary>Width of a vtable entry.</summary>
    private const int EntrySize = 2;

    /// <summary>Serialized bytes.</summary>
    private readonly List<byte> _bytes = [];

    /// <summary>Serializes a root table padded to eight bytes.</summary>
    /// <param name="root">Field values keyed by field index.</param>
    /// <returns>The FlatBuffers bytes.</returns>
    internal static byte[] Build(SortedDictionary<int, object> root)
    {
        var writer = new ArrowFlatWriter();
        writer.Pad(OffsetSize, 0, OffsetSize);
        writer.Patch(0, writer.WriteTable(root));
        writer.Pad(LongSize, 0);
        return [.. writer._bytes];
    }

    /// <summary>Calculates the inline size of a value.</summary>
    /// <param name="value">The value.</param>
    /// <returns>The inline byte count.</returns>
    private static int Size(object value) => value switch
    {
        byte or bool => 1,
        short => sizeof(short),
        long => LongSize,
        _ => OffsetSize,
    };

    /// <summary>Appends zero bytes until the length has the requested remainder, plus optional reserved bytes.</summary>
    /// <param name="modulus">Alignment.</param>
    /// <param name="remainder">Required remainder.</param>
    /// <param name="reserve">Additional zero bytes.</param>
    private void Pad(int modulus, int remainder, int reserve = 0)
    {
        while (_bytes.Count % modulus != remainder)
        {
            _bytes.Add(0);
        }

        _bytes.AddRange(new byte[reserve]);
    }

    /// <summary>Writes a little-endian scalar at a position.</summary>
    /// <param name="position">Byte position.</param>
    /// <param name="value">Scalar value.</param>
    private void Set(int position, object value)
    {
        Span<byte> scratch = stackalloc byte[LongSize];
        switch (value)
        {
            case byte number:
            {
                scratch[0] = number;
                break;
            }

            case bool flag:
            {
                scratch[0] = flag ? (byte)1 : (byte)0;
                break;
            }

            case short number:
            {
                BinaryPrimitives.WriteInt16LittleEndian(scratch, number);
                break;
            }

            case long number:
            {
                BinaryPrimitives.WriteInt64LittleEndian(scratch, number);
                break;
            }

            default:
            {
                BinaryPrimitives.WriteInt32LittleEndian(scratch, (int)value);
                break;
            }
        }

        for (var index = 0; index < Size(value); index++)
        {
            _bytes[position + index] = scratch[index];
        }
    }

    /// <summary>Writes an unsigned forward offset.</summary>
    /// <param name="position">Offset position.</param>
    /// <param name="target">Target position.</param>
    [System.Runtime.CompilerServices.MethodImpl(System.Runtime.CompilerServices.MethodImplOptions.AggressiveInlining)]
    private void Patch(int position, int target) => Set(position, target - position);

    /// <summary>Writes a vtable, its table and referenced objects. Inline fields are sorted by descending power-of-two size after the 4-byte vtable offset, so each one is naturally aligned.</summary>
    /// <param name="fields">Field values keyed by field index.</param>
    /// <returns>The table position.</returns>
    private int WriteTable(SortedDictionary<int, object> fields)
    {
        var count = 0;
        foreach (var key in fields.Keys)
        {
            count = key + 1;
        }

        var ordered = new List<KeyValuePair<int, object>>(fields);
        ordered.Sort(static (left, right) => Size(right.Value).CompareTo(Size(left.Value)));
        var entries = new ushort[count];
        var inline = OffsetSize;
        foreach (var (field, value) in ordered)
        {
            entries[field] = (ushort)inline;
            inline += Size(value);
        }

        Pad(OffsetSize, 0);
        var vtable = _bytes.Count;
        Pad(1, 0, EntrySize * (count + EntrySize));
        Set(vtable, (short)(EntrySize * (count + EntrySize)));
        Set(vtable + EntrySize, (short)inline);
        for (var index = 0; index < count; index++)
        {
            Set(vtable + (EntrySize * (index + EntrySize)), (short)entries[index]);
        }

        Pad(LongSize, OffsetSize);
        var table = _bytes.Count;
        Pad(1, 0, inline);
        Set(table, table - vtable);
        foreach (var (field, value) in ordered)
        {
            var position = table + entries[field];
            if (value is byte or bool or short or int or long)
            {
                Set(position, value);
            }
            else
            {
                Patch(position, WriteObject(value));
            }
        }

        return table;
    }

    /// <summary>Writes a referenced string, table, table vector or struct vector.</summary>
    /// <param name="value">Referenced value.</param>
    /// <returns>The object position.</returns>
    private int WriteObject(object value)
    {
        switch (value)
        {
            case int[] numbers:
            {
                Pad(OffsetSize, 0);
                var start = _bytes.Count;
                Pad(1, 0, checked(OffsetSize * (numbers.Length + 1)));
                Set(start, numbers.Length);
                for (var index = 0; index < numbers.Length; index++)
                {
                    Set(start + (OffsetSize * (index + 1)), numbers[index]);
                }

                return start;
            }

            case string text:
            {
                var bytes = Encoding.UTF8.GetBytes(text);
                Pad(OffsetSize, 0);
                var start = _bytes.Count;
                Pad(1, 0, OffsetSize);
                Set(start, bytes.Length);
                _bytes.AddRange(bytes);
                _bytes.Add(0);
                return start;
            }

            case SortedDictionary<int, object> table:
            {
                return WriteTable(table);
            }

            case ArrowFlatStructs structs:
            {
                Pad(LongSize, OffsetSize);
                var start = _bytes.Count;
                Pad(1, 0, OffsetSize + (structs.Words.Length * LongSize));
                Set(start, structs.Count);
                for (var index = 0; index < structs.Words.Length; index++)
                {
                    Set(start + OffsetSize + (index * LongSize), structs.Words[index]);
                }

                return start;
            }

            default:
            {
                var tables = (SortedDictionary<int, object>[])value;
                Pad(OffsetSize, 0);
                var start = _bytes.Count;
                Pad(1, 0, OffsetSize * (tables.Length + 1));
                Set(start, tables.Length);
                for (var index = 0; index < tables.Length; index++)
                {
                    Patch(start + (OffsetSize * (index + 1)), WriteTable(tables[index]));
                }

                return start;
            }
        }
    }
}
