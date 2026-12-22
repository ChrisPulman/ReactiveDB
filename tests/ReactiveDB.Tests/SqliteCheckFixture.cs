// Copyright (c) 2019-2026 Chris Pulman and contributors. All rights reserved.
// Chris Pulman and contributors licenses this file to you under the MIT license.
// See the LICENSE file in the project root for full license information.

using System.Buffers.Binary;
using System.Text;

namespace ReactiveDB.Tests;

/// <summary>Builds SQLite snapshots with a caller-supplied readings table definition.</summary>
internal static class SqliteCheckFixture
{
    /// <summary>Opens a snapshot containing two readings and the supplied catalog DDL.</summary>
    /// <param name="ddl">The full CREATE TABLE statement stored in the SQLite catalog.</param>
    /// <returns>An independent database stream positioned at its beginning.</returns>
    /// <exception cref="ArgumentException">The record does not fit the catalog page.</exception>
    internal static MemoryStream Open(string ddl)
    {
        const int pageSize = 512;
        const int pageCount = 2;
        const int textSerialBase = 13;
        const int catalogHeaderEnd = 110;
        const int cellStart = 105;
        const int cellPointer = 108;
        var sql = Encoding.UTF8.GetBytes(ddl);
        using var header = new MemoryStream();
        ReadOnlySpan<byte> serials = [23, 29, 29, 1];
        header.Write(serials); // table, readings, readings, root page
        WriteVarint(header, (ulong)(textSerialBase + sql.Length + sql.Length));

        using var record = new MemoryStream();
        WriteVarint(record, (ulong)(header.Length + 1));
        header.Position = 0;
        header.CopyTo(record);
        record.Write("tablereadingsreadings"u8);
        record.WriteByte(pageCount);
        record.Write(sql);

        using var cell = new MemoryStream();
        WriteVarint(cell, (ulong)record.Length);
        WriteVarint(cell, 1);
        record.Position = 0;
        record.CopyTo(cell);

        var image = new byte[pageSize * pageCount];

        // SQLite header, two 512-byte pages, UTF-8, schema format 4 and one catalog leaf cell.
        Convert.FromHexString(
            "53514C69746520666F726D6174203300"
            + "02000101004020200000000100000002"
            + "00000000000000000000000100000004"
            + "00000000000000000000000100000000"
            + "00000000000000000000000000000000"
            + "00000000000000000000000000000001"
            + "002E63000D00000001").CopyTo(image, 0);
        var offset = pageSize - (int)cell.Length;
        if (offset < catalogHeaderEnd)
        {
            throw new ArgumentException("The catalog DDL is too large for the fixture page.", nameof(ddl));
        }

        BinaryPrimitives.WriteUInt16BigEndian(image.AsSpan(cellStart), (ushort)offset);
        BinaryPrimitives.WriteUInt16BigEndian(image.AsSpan(cellPointer), (ushort)offset);
        cell.GetBuffer().AsSpan(0, (int)cell.Length).CopyTo(image.AsSpan(offset));

        // Table leaf with two row pointers, then (1, 10, 'a') and (2, 20, NULL).
        Convert.FromHexString("0D0000000201F10001F801F1").CopyTo(image, pageSize);
        ReadOnlySpan<byte> rows = [5, 2, 4, 0, 1, 0, 20, 6, 1, 4, 0, 1, 15, 10, (byte)'a'];
        rows.CopyTo(image.AsSpan(^rows.Length..));
        return new(image);
    }

    /// <summary>Writes a SQLite varint.</summary>
    /// <param name="stream">The destination stream.</param>
    /// <param name="value">The value to encode.</param>
    private static void WriteVarint(Stream stream, ulong value)
    {
        Span<byte> bytes = stackalloc byte[9];
        var index = bytes.Length;
        index--;
        bytes[index] = (byte)(value & 0x7f);
        while ((value >>= 7) != 0)
        {
            index--;
            bytes[index] = (byte)((value & 0x7f) | 0x80);
        }

        stream.Write(bytes[index..]);
    }
}
