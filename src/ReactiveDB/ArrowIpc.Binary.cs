// Copyright (c) 2019-2026 Chris Pulman and contributors. All rights reserved.
// Chris Pulman and contributors licenses this file to you under the MIT license.
// See the LICENSE file in the project root for full license information.

using System.Buffers.Binary;
using System.Text;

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

    /// <summary>Reserves the final aligned payload once and writes directly into the record body.</summary>
    /// <param name="values">Validated strings, byte arrays or nulls.</param>
    /// <param name="body">Message body.</param>
    /// <param name="buffers">Buffer offset and length words.</param>
    private static void WriteVariable(ReadOnlySpan<object?> values, MemoryStream body, List<long> buffers)
    {
        var offsets = new byte[(values.Length + 1) * OffsetWidth];
        var size = 0;
        for (var row = 0; row < values.Length; row++)
        {
            var width = values[row] switch
            {
                byte[] binary => binary.Length,
                string text => Encoding.UTF8.GetByteCount(text),
                _ => 0,
            };
            size = checked(size + width);
            BinaryPrimitives.WriteInt32LittleEndian(offsets.AsSpan((row + 1) * OffsetWidth), size);
        }

        WriteBuffer(body, buffers, offsets);
        var start = checked((int)body.Length);
        buffers.Add(start);
        buffers.Add(size);
        body.SetLength((body.Length + size + Alignment - 1) & -Alignment);
        body.Position = body.Length;
        var destination = body.GetBuffer().AsSpan(start, size);
        foreach (var value in values)
        {
            if (value is byte[] binary)
            {
                binary.CopyTo(destination);
                destination = destination[binary.Length..];
            }
            else if (value is string text)
            {
                var written = Encoding.UTF8.GetBytes(text, destination);
                destination = destination[written..];
            }
        }
    }
}
