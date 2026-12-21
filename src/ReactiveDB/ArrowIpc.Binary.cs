// Copyright (c) 2019-2026 Chris Pulman and contributors. All rights reserved.
// Chris Pulman and contributors licenses this file to you under the MIT license.
// See the LICENSE file in the project root for full license information.

using System.Buffers.Binary;
using System.Text;

namespace ReactiveDB;

/// <summary>Arrow IPC variable-size binary decoding and encoding.</summary>
public static partial class ArrowIpc
{
    /// <summary>Decodes fixed-size binary slots into owned arrays, including zero-width slots.</summary>
    /// <param name="validity">The validated validity bitmap.</param>
    /// <param name="data">The contiguous slot bytes.</param>
    /// <param name="rows">The array length.</param>
    /// <param name="width">The nonnegative slot width.</param>
    /// <param name="name">The field name for diagnostics.</param>
    /// <returns>Owned byte arrays and nulls.</returns>
    /// <exception cref="FormatException">The value buffer is truncated.</exception>
    private static object?[] ReadFixedBinary(ReadOnlyMemory<byte> validity, ReadOnlyMemory<byte> data, int rows, int width, string name)
    {
        if ((long)rows * width > data.Length)
        {
            throw new FormatException($"Arrow binary buffer for field '{name}' is too short.");
        }

        var values = new object?[rows];
        var valid = validity.Span;
        var bytes = data.Span;
        for (var row = 0; row < rows; row++)
        {
            if (!IsNull(valid, row))
            {
                values[row] = bytes.Slice(row * width, width).ToArray();
            }
        }

        return values;
    }

    /// <summary>Reserves the final aligned payload once and writes directly into the record body.</summary>
    /// <param name="values">Validated strings, byte arrays or nulls.</param>
    /// <param name="body">Message body.</param>
    /// <param name="buffers">Buffer offset and length words.</param>
    /// <param name="largeOffsets">Whether to encode offsets as signed 64-bit values.</param>
    private static void WriteVariable(ReadOnlySpan<object?> values, MemoryStream body, List<long> buffers, bool largeOffsets)
    {
        var offsetWidth = largeOffsets ? sizeof(long) : OffsetWidth;
        var offsets = ReserveBuffer(body, buffers, checked((values.Length + 1) * offsetWidth));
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
            var offset = offsets[((row + 1) * offsetWidth)..];
            if (largeOffsets)
            {
                BinaryPrimitives.WriteInt64LittleEndian(offset, size);
            }
            else
            {
                BinaryPrimitives.WriteInt32LittleEndian(offset, size);
            }
        }

        var destination = ReserveBuffer(body, buffers, size);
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
