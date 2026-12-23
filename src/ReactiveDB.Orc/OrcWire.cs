// Copyright (c) 2019-2026 Chris Pulman and contributors. All rights reserved.
// Chris Pulman and contributors licenses this file to you under the MIT license.
// See the LICENSE file in the project root for full license information.

using System.Buffers;
using System.Text;

namespace ReactiveDB;

/// <summary>Writes protobuf scalar fields directly into an owned ORC metadata buffer.</summary>
internal static class OrcWire
{
    /// <summary>Protobuf field-key shift.</summary>
    private const int WireBits = 3;

    /// <summary>Length-delimited protobuf wire type.</summary>
    private const ulong BytesWireType = 2;

    /// <summary>Payload bits in one protobuf variable integer byte.</summary>
    private const int VarintBits = 7;

    /// <summary>Continuation flag for a variable integer byte.</summary>
    private const byte Continuation = 128;

    /// <summary>Payload mask for one variable integer byte.</summary>
    private const ulong VarintMask = 127;

    /// <summary>Largest encoded unsigned 64-bit variable integer.</summary>
    private const int MaximumVarintBytes = 10;

    /// <summary>Strict UTF-8 encoder for validated metadata strings.</summary>
    private static readonly UTF8Encoding Utf8 = new(false, true);

    /// <summary>Appends an unsigned protobuf integer field.</summary>
    /// <param name="buffer">Destination metadata buffer.</param>
    /// <param name="field">Positive protobuf field identifier.</param>
    /// <param name="value">Unsigned integer payload.</param>
    internal static void Integer(ArrayBufferWriter<byte> buffer, int field, ulong value)
    {
        Varint(buffer, (ulong)field << WireBits);
        Varint(buffer, value);
    }

    /// <summary>Appends a length-delimited field without an intermediate array.</summary>
    /// <param name="buffer">Destination metadata buffer.</param>
    /// <param name="field">Positive protobuf field identifier.</param>
    /// <param name="value">Encoded field payload.</param>
    internal static void Blob(ArrayBufferWriter<byte> buffer, int field, ReadOnlySpan<byte> value)
    {
        Varint(buffer, ((ulong)field << WireBits) | BytesWireType);
        Varint(buffer, (ulong)value.Length);
        buffer.Write(value);
    }

    /// <summary>Appends strict UTF-8 text directly into the destination buffer.</summary>
    /// <param name="buffer">Destination metadata buffer.</param>
    /// <param name="field">Positive protobuf field identifier.</param>
    /// <param name="value">Validated metadata text.</param>
    /// <exception cref="EncoderFallbackException">Text contains invalid UTF-16.</exception>
    internal static void Text(ArrayBufferWriter<byte> buffer, int field, string value)
    {
        var count = Utf8.GetByteCount(value);
        Varint(buffer, ((ulong)field << WireBits) | BytesWireType);
        Varint(buffer, (ulong)count);
        var written = Utf8.GetBytes(value.AsSpan(), buffer.GetSpan(count));
        buffer.Advance(written);
    }

    /// <summary>Appends the canonical unsigned base-128 integer representation.</summary>
    /// <param name="buffer">Destination metadata buffer.</param>
    /// <param name="value">Unsigned integer.</param>
    private static void Varint(ArrayBufferWriter<byte> buffer, ulong value)
    {
        var bytes = buffer.GetSpan(MaximumVarintBytes);
        var count = 0;
        while (value >= Continuation)
        {
            bytes[count] = (byte)((value & VarintMask) | Continuation);
            count++;
            value >>= VarintBits;
        }

        bytes[count] = (byte)value;
        buffer.Advance(count + 1);
    }
}
