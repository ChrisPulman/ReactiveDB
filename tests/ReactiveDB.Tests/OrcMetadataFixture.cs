// Copyright (c) 2019-2026 Chris Pulman and contributors. All rights reserved.
// Chris Pulman and contributors licenses this file to you under the MIT license.
// See the LICENSE file in the project root for full license information.

using System.Buffers.Binary;
using System.Text;

namespace ReactiveDB.Tests;

/// <summary>Builds compact independent ORC metadata fixtures and protobuf fields.</summary>
internal static class OrcMetadataFixture
{
    /// <summary>Number of bits in a protobuf field key's wire type.</summary>
    private const int KeyShift = 3;

    /// <summary>Number of payload bits in a variable-length byte.</summary>
    private const int VarintShift = 7;

    /// <summary>Variable-length byte continuation bit.</summary>
    private const byte Continuation = 0x80;

    /// <summary>Length-delimited protobuf wire type.</summary>
    private const int LengthWire = 2;

    /// <summary>ORC footer type field.</summary>
    private const int TypeField = 4;

    /// <summary>ORC footer statistics field.</summary>
    private const int StatisticsField = 7;

    /// <summary>ORC footer row count field.</summary>
    private const int RowCountField = 6;

    /// <summary>ORC root struct kind.</summary>
    private const ulong StructKind = 12;

    /// <summary>ORC integer kind.</summary>
    private const ulong IntegerKind = 3;

    /// <summary>ORC postscript magic field.</summary>
    private const int MagicField = 8000;

    /// <summary>Sign bit position in a signed 64-bit integer.</summary>
    private const int SignShift = 63;

    /// <summary>Builds and reads a zero-row ORC file with an integer child.</summary>
    /// <param name="footer">Additional encoded footer fields.</param>
    /// <param name="column">Additional encoded fields on the integer type.</param>
    /// <param name="stats">Optional encoded fields for the root column statistics.</param>
    /// <returns>The parsed metadata.</returns>
    internal static OrcMetadata Read(byte[]? footer = null, byte[]? column = null, byte[]? stats = null)
    {
        const int second = 2;
        const int third = 3;
        byte[] root = [.. Int(1, StructKind), .. Int(second, 1), .. Text(third, "v")];
        byte[] child = [.. Int(1, IntegerKind), .. (column ?? [])];
        byte[] body = [.. Blob(TypeField, root), .. Blob(TypeField, child), .. Int(RowCountField, 0), .. (stats is null ? [] : Blob(StatisticsField, stats)), .. (footer ?? [])];
        byte[] postscript = [.. Int(1, (ulong)body.Length), .. Int(second, 0), .. Text(MagicField, "ORC")];
        byte[] file = [.. "ORC"u8, .. body, .. postscript, checked((byte)postscript.Length)];
        return OrcFile.ReadMetadata(file);
    }

    /// <summary>Encodes an unsigned protobuf varint field.</summary>
    /// <param name="field">Field number.</param>
    /// <param name="value">Unsigned value.</param>
    /// <returns>Encoded field bytes.</returns>
    internal static byte[] Int(int field, ulong value)
    {
        using var stream = new MemoryStream();
        Varint(stream, (ulong)field << KeyShift);
        Varint(stream, value);
        return stream.ToArray();
    }

    /// <summary>Encodes a zigzag signed protobuf varint field.</summary>
    /// <param name="field">Field number.</param>
    /// <param name="value">Signed value.</param>
    /// <returns>Encoded field bytes.</returns>
    [System.Runtime.CompilerServices.MethodImpl(System.Runtime.CompilerServices.MethodImplOptions.AggressiveInlining)]
    internal static byte[] Signed(int field, long value) => Int(field, unchecked((ulong)((value << 1) ^ (value >> SignShift))));

    /// <summary>Encodes a protobuf length-delimited field.</summary>
    /// <param name="field">Field number.</param>
    /// <param name="value">Payload bytes.</param>
    /// <returns>Encoded field bytes.</returns>
    internal static byte[] Blob(int field, byte[] value)
    {
        using var stream = new MemoryStream();
        Varint(stream, ((ulong)field << KeyShift) | LengthWire);
        Varint(stream, (ulong)value.Length);
        stream.Write(value);
        return stream.ToArray();
    }

    /// <summary>Encodes a UTF-8 protobuf string field.</summary>
    /// <param name="field">Field number.</param>
    /// <param name="value">String value.</param>
    /// <returns>Encoded field bytes.</returns>
    [System.Runtime.CompilerServices.MethodImpl(System.Runtime.CompilerServices.MethodImplOptions.AggressiveInlining)]
    internal static byte[] Text(int field, string value) => Blob(field, Encoding.UTF8.GetBytes(value));

    /// <summary>Encodes an IEEE double as a protobuf fixed64 field.</summary>
    /// <param name="field">Field number.</param>
    /// <param name="value">Floating-point value.</param>
    /// <returns>Encoded field bytes.</returns>
    internal static byte[] Double(int field, double value)
    {
        using var stream = new MemoryStream();
        Varint(stream, ((ulong)field << KeyShift) | 1);
        Span<byte> bytes = stackalloc byte[sizeof(long)];
        BinaryPrimitives.WriteInt64LittleEndian(bytes, BitConverter.DoubleToInt64Bits(value));
        stream.Write(bytes);
        return stream.ToArray();
    }

    /// <summary>Writes an unsigned variable-length integer.</summary>
    /// <param name="stream">Destination stream.</param>
    /// <param name="value">Unsigned integer.</param>
    private static void Varint(Stream stream, ulong value)
    {
        while (value >= Continuation)
        {
            stream.WriteByte((byte)((value & (Continuation - 1)) | Continuation));
            value >>= VarintShift;
        }

        stream.WriteByte((byte)value);
    }
}
