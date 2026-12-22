// Copyright (c) 2019-2026 Chris Pulman and contributors. All rights reserved.
// Chris Pulman and contributors licenses this file to you under the MIT license.
// See the LICENSE file in the project root for full license information.

using System.Buffers;
using System.Text;

namespace ReactiveDB;

/// <summary>Reads and writes Apache Avro object container files.</summary>
public static partial class AvroFile
{
    /// <summary>Writes a zigzag encoded variable length integer.</summary>
    /// <param name="output">Destination stream.</param>
    /// <param name="value">Signed integer value.</param>
    private static void WriteLong(Stream output, long value)
    {
        Span<byte> buffer = stackalloc byte[10];
        var encoded = unchecked((ulong)((value << 1) ^ (value >> LastShift)));
        var count = 0;
        while (encoded > PayloadMask)
        {
            buffer[count] = (byte)((encoded & PayloadMask) | Continuation);
            count++;
            encoded >>= VarintBits;
        }

        buffer[count] = (byte)encoded;
        count++;
        output.Write(buffer[..count]);
    }

    /// <summary>Writes length prefixed binary data.</summary>
    /// <param name="output">Destination stream.</param>
    /// <param name="bytes">Binary payload.</param>
    /// <exception cref="InvalidDataException">The payload exceeds the size limit.</exception>
    private static void WriteBytes(Stream output, ReadOnlySpan<byte> bytes)
    {
        CheckSize(bytes.Length);
        WriteLong(output, bytes.Length);
        output.Write(bytes);
    }

    /// <summary>Writes a strict UTF-8 length prefixed string.</summary>
    /// <param name="output">Destination stream.</param>
    /// <param name="value">Text payload.</param>
    /// <exception cref="InvalidDataException">The text is invalid or exceeds the size limit.</exception>
    private static void WriteString(Stream output, string value)
    {
        CheckSize(value.Length);
        int length;
        try
        {
            length = Utf8.GetByteCount(value);
        }
        catch (EncoderFallbackException exception)
        {
            throw new InvalidDataException("Avro string contains invalid Unicode.", exception);
        }

        CheckSize(length);
        const int StackBytes = 256;
        byte[]? rented = null;
        Span<byte> buffer = length <= StackBytes ? stackalloc byte[StackBytes] : (rented = ArrayPool<byte>.Shared.Rent(length));
        try
        {
            var written = Utf8.GetBytes(value.AsSpan(), buffer);
            WriteBytes(output, buffer[..written]);
        }
        finally
        {
            if (rented is not null)
            {
                ArrayPool<byte>.Shared.Return(rented);
            }
        }
    }
}
