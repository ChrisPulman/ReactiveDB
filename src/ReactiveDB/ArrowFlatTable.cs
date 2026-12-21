// Copyright (c) 2019-2026 Chris Pulman and contributors. All rights reserved.
// Chris Pulman and contributors licenses this file to you under the MIT license.
// See the LICENSE file in the project root for full license information.

using System.Buffers.Binary;
using System.Text;

namespace ReactiveDB;

/// <summary>Reads one bounds-checked FlatBuffers table from Arrow IPC metadata.</summary>
/// <param name="Buffer">The complete metadata buffer.</param>
/// <param name="Position">The table start within the buffer.</param>
internal readonly record struct ArrowFlatTable(byte[] Buffer, int Position)
{
    /// <summary>Width of a FlatBuffers offset in bytes.</summary>
    internal const int OffsetSize = 4;

    /// <summary>Width of a vtable entry in bytes.</summary>
    private const int EntrySize = 2;

    /// <summary>Byte count of the vtable header before field entries.</summary>
    private const int VTableHeaderSize = 4;

    /// <summary>Width of a 64-bit scalar in bytes.</summary>
    private const int LongSize = 8;

    /// <summary>Rejects malformed text without allocating a decoder for each string.</summary>
    private static readonly UTF8Encoding StrictUtf8 = new(false, true);

    /// <summary>Opens the root table of a FlatBuffers buffer.</summary>
    /// <param name="buffer">The metadata buffer.</param>
    /// <returns>The validated root table.</returns>
    /// <exception cref="FormatException">The root offset is invalid.</exception>
    internal static ArrowFlatTable Root(byte[] buffer) => new(buffer, Target(buffer, 0));

    /// <summary>Reads an optional 8-bit unsigned scalar.</summary>
    /// <param name="field">The zero-based field index.</param>
    /// <returns>The stored value, or zero when absent.</returns>
    internal byte ReadByte(int field)
    {
        var position = Field(field, sizeof(byte));
        return position < 0 ? (byte)0 : Buffer[position];
    }

    /// <summary>Reads an optional Boolean scalar.</summary>
    /// <param name="field">The zero-based field index.</param>
    /// <returns>The stored value, or false when absent.</returns>
    internal bool ReadBool(int field) => ReadByte(field) != 0;

    /// <summary>Reads an optional 16-bit signed scalar.</summary>
    /// <param name="field">The zero-based field index.</param>
    /// <param name="fallback">The schema default when omitted.</param>
    /// <returns>The stored value or the schema default.</returns>
    internal short ReadInt16(int field, short fallback = 0)
    {
        var position = Field(field, sizeof(short));
        return position < 0 ? fallback : BinaryPrimitives.ReadInt16LittleEndian(Buffer.AsSpan(position));
    }

    /// <summary>Reads an optional 32-bit signed scalar.</summary>
    /// <param name="field">The zero-based field index.</param>
    /// <param name="fallback">The schema default when omitted.</param>
    /// <returns>The stored value or the schema default.</returns>
    internal int ReadInt32(int field, int fallback = 0)
    {
        var position = Field(field, sizeof(int));
        return position < 0 ? fallback : BinaryPrimitives.ReadInt32LittleEndian(Buffer.AsSpan(position));
    }

    /// <summary>Reads an optional 64-bit signed scalar.</summary>
    /// <param name="field">The zero-based field index.</param>
    /// <returns>The stored value, or zero when absent.</returns>
    internal long ReadInt64(int field)
    {
        var position = Field(field, LongSize);
        return position < 0 ? 0 : BinaryPrimitives.ReadInt64LittleEndian(Buffer.AsSpan(position));
    }

    /// <summary>Reads an optional child table.</summary>
    /// <param name="field">The zero-based field index.</param>
    /// <returns>The child table, or null when absent.</returns>
    /// <exception cref="FormatException">The child offset is invalid.</exception>
    internal ArrowFlatTable? ReadTable(int field)
    {
        var position = Field(field, OffsetSize);
        return position < 0 ? null : new ArrowFlatTable(Buffer, Target(Buffer, position));
    }

    /// <summary>Reads an optional strict UTF-8 string.</summary>
    /// <param name="field">The zero-based field index.</param>
    /// <returns>The decoded string, or null when absent.</returns>
    /// <exception cref="FormatException">The string is out of bounds or invalid UTF-8.</exception>
    internal string? ReadString(int field)
    {
        var (start, count) = ReadVector(field, sizeof(byte));
        if (start < 0)
        {
            return null;
        }

        try
        {
            return StrictUtf8.GetString(Buffer, start, count);
        }
        catch (DecoderFallbackException exception)
        {
            throw new FormatException("Arrow metadata contains invalid UTF-8.", exception);
        }
    }

    /// <summary>Locates an optional vector after validating its element bytes.</summary>
    /// <param name="field">The zero-based field index.</param>
    /// <param name="elementSize">The size of each inline element.</param>
    /// <returns>The first element position and count, or -1 and 0 when absent.</returns>
    /// <exception cref="FormatException">The vector is out of bounds.</exception>
    internal (int Start, int Count) ReadVector(int field, int elementSize)
    {
        var position = Field(field, OffsetSize);
        if (position < 0)
        {
            return (-1, 0);
        }

        var vector = Target(Buffer, position);
        var count = BinaryPrimitives.ReadUInt32LittleEndian(Buffer.AsSpan(Require(Buffer, vector, OffsetSize)));
        var start = (long)vector + OffsetSize;
        if (count > (Buffer.Length - start) / elementSize)
        {
            throw new FormatException("Arrow metadata vector exceeds its buffer.");
        }

        return ((int)start, (int)count);
    }

    /// <summary>Reads a table referenced by an element of an offset vector.</summary>
    /// <param name="start">The first vector element position.</param>
    /// <param name="index">The zero-based element index.</param>
    /// <returns>The referenced table.</returns>
    /// <exception cref="FormatException">The element offset is invalid.</exception>
    internal ArrowFlatTable ReadVectorTable(int start, int index) => new(Buffer, Target(Buffer, start + (index * OffsetSize)));

    /// <summary>Reads a little-endian 64-bit scalar from an inline struct vector.</summary>
    /// <param name="position">The absolute scalar position, already bounded by its vector.</param>
    /// <returns>The scalar value.</returns>
    [System.Runtime.CompilerServices.MethodImpl(System.Runtime.CompilerServices.MethodImplOptions.AggressiveInlining)]
    internal long ReadInlineInt64(int position) => BinaryPrimitives.ReadInt64LittleEndian(Buffer.AsSpan(position, LongSize));

    /// <summary>Resolves an unsigned forward offset stored at a position.</summary>
    /// <param name="buffer">The metadata buffer.</param>
    /// <param name="position">The offset position.</param>
    /// <returns>The validated target position.</returns>
    /// <exception cref="FormatException">The target lies outside the buffer.</exception>
    private static int Target(byte[] buffer, int position)
    {
        var offset = BinaryPrimitives.ReadUInt32LittleEndian(buffer.AsSpan(Require(buffer, position, OffsetSize)));
        return Require(buffer, position + (long)offset, OffsetSize);
    }

    /// <summary>Requires a readable byte range.</summary>
    /// <param name="buffer">The buffer containing the range.</param>
    /// <param name="position">The range start.</param>
    /// <param name="width">The range width.</param>
    /// <returns>The validated start position.</returns>
    /// <exception cref="FormatException">The range lies outside the buffer.</exception>
    private static int Require(byte[] buffer, long position, int width) =>
        position < 0 || position > buffer.Length - width
            ? throw new FormatException("Arrow metadata offset exceeds its buffer.")
            : (int)position;

    /// <summary>Locates a present field through the table vtable.</summary>
    /// <param name="field">The zero-based field index.</param>
    /// <param name="width">The inline field width.</param>
    /// <returns>The inline field position, or -1 when absent.</returns>
    /// <exception cref="FormatException">The vtable or field lies outside the buffer.</exception>
    private int Field(int field, int width)
    {
        var table = Require(Buffer, Position, OffsetSize);
        var vtable = Require(Buffer, table - (long)BinaryPrimitives.ReadInt32LittleEndian(Buffer.AsSpan(table)), VTableHeaderSize);
        var vtableSize = BinaryPrimitives.ReadUInt16LittleEndian(Buffer.AsSpan(vtable));
        var tableSize = BinaryPrimitives.ReadUInt16LittleEndian(Buffer.AsSpan(vtable + EntrySize));
        if (vtableSize < VTableHeaderSize || vtableSize > Buffer.Length - vtable || tableSize < OffsetSize)
        {
            throw new FormatException("Invalid Arrow metadata vtable.");
        }

        var entry = VTableHeaderSize + (field * EntrySize);
        if (entry > vtableSize - EntrySize)
        {
            return -1;
        }

        var offset = BinaryPrimitives.ReadUInt16LittleEndian(Buffer.AsSpan(vtable + entry));
        if (offset == 0)
        {
            return -1;
        }

        if (offset > tableSize - width)
        {
            throw new FormatException("Arrow metadata field exceeds its table.");
        }

        return Require(Buffer, table + (long)offset, width);
    }
}
