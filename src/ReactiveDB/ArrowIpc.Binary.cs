// Copyright (c) 2019-2026 Chris Pulman and contributors. All rights reserved.
// Chris Pulman and contributors licenses this file to you under the MIT license.
// See the LICENSE file in the project root for full license information.

using System.Buffers.Binary;

namespace ReactiveDB;

/// <summary>Arrow IPC variable-size binary decoding and encoding.</summary>
public static partial class ArrowIpc
{
    /// <summary>Decodes binary values with signed 32-bit offsets into owned byte arrays.</summary>
    /// <param name="validity">The validated bitmap.</param>
    /// <param name="offsets">The offsets buffer.</param>
    /// <param name="data">The value bytes.</param>
    /// <param name="rows">The array length.</param>
    /// <param name="name">The field name for diagnostics.</param>
    /// <returns>Byte arrays with nulls.</returns>
    /// <exception cref="FormatException">Offsets are truncated, negative, decreasing or outside the data buffer.</exception>
    private static object?[] ReadBinary(ReadOnlyMemory<byte> validity, ReadOnlyMemory<byte> offsets, ReadOnlyMemory<byte> data, int rows, string name)
    {
        var values = new object?[rows];
        if (rows == 0)
        {
            return values;
        }

        if (offsets.Length < ((long)rows + 1) * OffsetWidth)
        {
            throw new FormatException($"Arrow offsets buffer for field '{name}' is too short.");
        }

        var valid = validity.Span;
        var positions = offsets.Span;
        var bytes = data.Span;
        var start = BinaryPrimitives.ReadInt32LittleEndian(positions);
        for (var row = 0; row < rows; row++)
        {
            var end = BinaryPrimitives.ReadInt32LittleEndian(positions[((row + 1) * OffsetWidth)..]);
            if (start < 0 || end < start || end > bytes.Length)
            {
                throw new FormatException($"Invalid Arrow binary offsets for field '{name}'.");
            }

            if (!IsNull(valid, row))
            {
                values[row] = bytes[start..end].ToArray();
            }

            start = end;
        }

        return values;
    }

    /// <summary>Dispatches variable-width encoding without adding nested flow to fixed-width encoding.</summary>
    /// <param name="values">Validated values.</param>
    /// <param name="body">Message body.</param>
    /// <param name="buffers">Buffer offset and length words.</param>
    /// <param name="kind">Binary or UTF-8 type union identifier.</param>
    private static void WriteVariable(object?[] values, MemoryStream body, List<long> buffers, byte kind)
    {
        if (kind == BinaryType)
        {
            WriteBinary(values, body, buffers);
        }
        else
        {
            WriteStrings(values, body, buffers);
        }
    }

    /// <summary>Encodes binary offsets and uninterpreted value bytes.</summary>
    /// <param name="values">Validated byte arrays or nulls.</param>
    /// <param name="body">Message body.</param>
    /// <param name="buffers">Buffer offset and length words.</param>
    private static void WriteBinary(object?[] values, MemoryStream body, List<long> buffers)
    {
        var offsets = new byte[(values.Length + 1) * OffsetWidth];
        using var data = new MemoryStream();
        for (var row = 0; row < values.Length; row++)
        {
            if (values[row] is byte[] value)
            {
                data.Write(value);
            }

            BinaryPrimitives.WriteInt32LittleEndian(offsets.AsSpan((row + 1) * OffsetWidth), checked((int)data.Length));
        }

        WriteBuffer(body, buffers, offsets);
        WriteBuffer(body, buffers, data.ToArray());
    }
}
