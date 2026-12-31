// Copyright (c) 2019-2026 Chris Pulman and contributors. All rights reserved.
// Chris Pulman and contributors licenses this file to you under the MIT license.
// See the LICENSE file in the project root for full license information.

using System.Buffers.Binary;
using System.Text;

namespace ReactiveDB.Tests;

/// <summary>Builds forward-referencing FlatBuffers tables and Arrow IPC frames for malformed-input cases.</summary>
internal sealed class ArrowFlatBuilder
{
    /// <summary>Width of offsets and the vtable header.</summary>
    internal const int OffsetSize = 4;

    /// <summary>Record batch message header type.</summary>
    internal const byte RecordBatchType = 3;

    /// <summary>Schema message header type.</summary>
    internal const byte SchemaType = 1;

    /// <summary>Width of a vtable entry.</summary>
    private const int EntrySize = 2;

    /// <summary>Width of a 64-bit scalar.</summary>
    private const int LongSize = 8;

    /// <summary>Encapsulated message continuation marker.</summary>
    private const uint Continuation = 0xFFFF_FFFF;

    /// <summary>Message metadata version V5.</summary>
    private const short VersionV5 = 4;

    /// <summary>Message header table field.</summary>
    private const int HeaderField = 2;

    /// <summary>Message body length field.</summary>
    private const int BodyLengthField = 3;

    /// <summary>Record batch buffers field.</summary>
    private const int BuffersField = 2;

    /// <summary>Field type table field.</summary>
    private const int TypeTableField = 3;

    /// <summary>Int type union value.</summary>
    private const byte IntType = 2;

    /// <summary>Bits per byte.</summary>
    private const int BitsPerByte = 8;

    /// <summary>Serialized output bytes.</summary>
    private readonly List<byte> _bytes = [];

    /// <summary>Serializes a root table.</summary>
    /// <param name="root">Field values keyed by field index.</param>
    /// <returns>The FlatBuffers bytes.</returns>
    internal static byte[] Build(SortedDictionary<int, object> root)
    {
        var builder = new ArrowFlatBuilder();
        builder._bytes.AddRange(new byte[OffsetSize]);
        builder.Patch(0, builder.WriteTable(root));
        return [.. builder._bytes];
    }

    /// <summary>Builds message metadata padded to eight bytes.</summary>
    /// <param name="headerType">The header union type.</param>
    /// <param name="header">The header table.</param>
    /// <param name="bodyLength">The declared body length.</param>
    /// <param name="version">The metadata version value.</param>
    /// <returns>Padded metadata.</returns>
    internal static byte[] Message(byte headerType, SortedDictionary<int, object> header, long bodyLength, short version = VersionV5)
    {
        var bytes = Build(new() { [0] = version, [1] = headerType, [HeaderField] = header, [BodyLengthField] = bodyLength });
        Array.Resize(ref bytes, (bytes.Length + LongSize - 1) / LongSize * LongSize);
        return bytes;
    }

    /// <summary>Frames metadata and body as an encapsulated message.</summary>
    /// <param name="metadata">Padded metadata.</param>
    /// <param name="body">Message body.</param>
    /// <returns>The framed bytes.</returns>
    internal static byte[] Frame(byte[] metadata, byte[] body)
    {
        var frame = new byte[LongSize + metadata.Length + body.Length];
        BinaryPrimitives.WriteUInt32LittleEndian(frame, Continuation);
        BinaryPrimitives.WriteInt32LittleEndian(frame.AsSpan(OffsetSize), metadata.Length);
        metadata.CopyTo(frame, LongSize);
        body.CopyTo(frame, LongSize + metadata.Length);
        return frame;
    }

    /// <summary>Creates an integer field table.</summary>
    /// <param name="name">Field name.</param>
    /// <param name="bits">Bit width.</param>
    /// <param name="nullable">Whether nulls are allowed.</param>
    /// <returns>The field table.</returns>
    internal static SortedDictionary<int, object> IntField(string name, int bits, bool nullable) =>
        new() { [0] = name, [1] = nullable, [HeaderField] = IntType, [TypeTableField] = new SortedDictionary<int, object> { [0] = bits, [1] = true } };

    /// <summary>Creates a field table with an empty type table.</summary>
    /// <param name="name">Field name.</param>
    /// <param name="type">Type union value.</param>
    /// <param name="nullable">Whether nulls are allowed.</param>
    /// <returns>The field table.</returns>
    internal static SortedDictionary<int, object> Field(string name, byte type, bool nullable) =>
        new() { [0] = name, [1] = nullable, [HeaderField] = type, [TypeTableField] = new SortedDictionary<int, object>() };

    /// <summary>Frames a schema message.</summary>
    /// <param name="fields">Field tables.</param>
    /// <returns>The framed message.</returns>
    [System.Runtime.CompilerServices.MethodImpl(System.Runtime.CompilerServices.MethodImplOptions.AggressiveInlining)]
    internal static byte[] SchemaFrame(params SortedDictionary<int, object>[] fields) => Frame(Message(SchemaType, Schema(fields), 0), []);

    /// <summary>Frames a record batch message.</summary>
    /// <param name="batch">The record batch table.</param>
    /// <param name="body">The message body.</param>
    /// <returns>The framed message.</returns>
    [System.Runtime.CompilerServices.MethodImpl(System.Runtime.CompilerServices.MethodImplOptions.AggressiveInlining)]
    internal static byte[] BatchFrame(SortedDictionary<int, object> batch, byte[] body) => Frame(Message(RecordBatchType, batch, body.Length), body);

    /// <summary>Creates a schema header with the supplied fields.</summary>
    /// <param name="fields">Field tables.</param>
    /// <returns>The schema table.</returns>
    internal static SortedDictionary<int, object> Schema(params SortedDictionary<int, object>[] fields) => new() { [1] = fields };

    /// <summary>Creates a record batch header.</summary>
    /// <param name="length">Batch row count.</param>
    /// <param name="nodes">Flattened length and null-count pairs.</param>
    /// <param name="buffers">Flattened offset and length pairs.</param>
    /// <returns>The record batch table.</returns>
    internal static SortedDictionary<int, object> Batch(long length, long[] nodes, long[] buffers) =>
        new() { [0] = length, [1] = nodes, [BuffersField] = buffers };

    /// <summary>Builds a stream with one 32-bit integer field and one batch.</summary>
    /// <param name="nullable">Whether the field allows nulls.</param>
    /// <param name="batch">The record batch table.</param>
    /// <param name="body">The batch body.</param>
    /// <returns>The complete stream bytes.</returns>
    internal static byte[] IntStream(bool nullable, SortedDictionary<int, object> batch, byte[] body) =>
        [
            .. Frame(Message(1, Schema(IntField("v", sizeof(int) * BitsPerByte, nullable)), 0), []),
            .. Frame(Message(RecordBatchType, batch, body.Length), body),
        ];

    /// <summary>Calculates the inline size of a value.</summary>
    /// <param name="value">The value.</param>
    /// <returns>The inline byte count.</returns>
    private static int Size(object value) => value switch
    {
        byte or bool => sizeof(byte),
        short => sizeof(short),
        long => LongSize,
        _ => OffsetSize,
    };

    /// <summary>Writes an unsigned forward offset.</summary>
    /// <param name="position">Offset position.</param>
    /// <param name="target">Target position.</param>
    private void Patch(int position, int target)
    {
        var bytes = new byte[OffsetSize];
        BinaryPrimitives.WriteUInt32LittleEndian(bytes, (uint)(target - position));
        for (var index = 0; index < OffsetSize; index++)
        {
            _bytes[position + index] = bytes[index];
        }
    }

    /// <summary>Writes a vtable, its table and referenced objects.</summary>
    /// <param name="fields">Field values keyed by field index.</param>
    /// <returns>The table position.</returns>
    private int WriteTable(SortedDictionary<int, object> fields)
    {
        var count = 0;
        foreach (var field in fields.Keys)
        {
            count = Math.Max(count, field + 1);
        }

        var vtable = _bytes.Count;
        var entries = new ushort[count];
        var inline = OffsetSize;
        foreach (var (field, value) in fields)
        {
            entries[field] = (ushort)inline;
            inline += Size(value);
        }

        WriteUInt16((ushort)(OffsetSize + (count * EntrySize)));
        WriteUInt16((ushort)inline);
        foreach (var entry in entries)
        {
            WriteUInt16(entry);
        }

        var table = _bytes.Count;
        Write(BitConverter.GetBytes(table - vtable));
        List<(int Position, object Value)> pending = [];
        foreach (var value in fields.Values)
        {
            var position = _bytes.Count;
            if (WriteScalar(value))
            {
                continue;
            }

            _bytes.AddRange(new byte[OffsetSize]);
            pending.Add((position, value));
        }

        foreach (var (position, value) in pending)
        {
            Patch(position, WriteObject(value));
        }

        return table;
    }

    /// <summary>Writes an inline scalar value.</summary>
    /// <param name="value">The value.</param>
    /// <returns>Whether the value was a scalar.</returns>
    private bool WriteScalar(object value)
    {
        var bytes = value switch
        {
            byte number => new[] { number },
            bool flag => new[] { flag ? (byte)1 : (byte)0 },
            short number => BitConverter.GetBytes(number),
            int number => BitConverter.GetBytes(number),
            long number => BitConverter.GetBytes(number),
            _ => null,
        };
        if (bytes is null)
        {
            return false;
        }

        Write(bytes);
        return true;
    }

    /// <summary>Writes a referenced string, table or vector.</summary>
    /// <param name="value">The referenced value.</param>
    /// <returns>The object position.</returns>
    private int WriteObject(object value)
    {
        var position = _bytes.Count;
        switch (value)
        {
            case string text:
                {
                    WriteBytes(Encoding.UTF8.GetBytes(text));
                    break;
                }

            case byte[] raw:
                {
                    WriteBytes(raw);
                    break;
                }

            case ReadOnlyMemory<long> counts:
                {
                    Write(BitConverter.GetBytes(counts.Length));
                    foreach (var number in counts.Span)
                    {
                        Write(BitConverter.GetBytes(number));
                    }

                    break;
                }

            case int[] numbers:
                {
                    Write(BitConverter.GetBytes(numbers.Length));
                    foreach (var number in numbers)
                    {
                        Write(BitConverter.GetBytes(number));
                    }

                    break;
                }

            case long[] pairs:
                {
                    Write(BitConverter.GetBytes(pairs.Length / EntrySize));
                    foreach (var number in pairs)
                    {
                        Write(BitConverter.GetBytes(number));
                    }

                    break;
                }

            case SortedDictionary<int, object>[] tables:
                {
                    Write(BitConverter.GetBytes(tables.Length));
                    var slots = _bytes.Count;
                    _bytes.AddRange(new byte[tables.Length * OffsetSize]);
                    for (var index = 0; index < tables.Length; index++)
                    {
                        Patch(slots + (index * OffsetSize), WriteTable(tables[index]));
                    }

                    break;
                }

            default:
                {
                    return WriteTable((SortedDictionary<int, object>)value);
                }
        }

        return position;
    }

    /// <summary>Writes a length-prefixed byte string with a terminator.</summary>
    /// <param name="bytes">String bytes.</param>
    private void WriteBytes(byte[] bytes)
    {
        Write(BitConverter.GetBytes(bytes.Length));
        Write(bytes);
        _bytes.Add(0);
    }

    /// <summary>Writes a 16-bit value.</summary>
    /// <param name="value">The value.</param>
    [System.Runtime.CompilerServices.MethodImpl(System.Runtime.CompilerServices.MethodImplOptions.AggressiveInlining)]
    private void WriteUInt16(ushort value) => Write(BitConverter.GetBytes(value));

    /// <summary>Appends bytes.</summary>
    /// <param name="bytes">The bytes.</param>
    [System.Runtime.CompilerServices.MethodImpl(System.Runtime.CompilerServices.MethodImplOptions.AggressiveInlining)]
    private void Write(byte[] bytes) => _bytes.AddRange(bytes);
}
