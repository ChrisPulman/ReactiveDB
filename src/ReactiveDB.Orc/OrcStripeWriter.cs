// Copyright (c) 2019-2026 Chris Pulman and contributors. All rights reserved.
// Chris Pulman and contributors licenses this file to you under the MIT license.
// See the LICENSE file in the project root for full license information.

using System.Buffers;

namespace ReactiveDB;

/// <summary>Builds uncompressed ORC stripe footer descriptors.</summary>
internal static class OrcStripeWriter
{
    /// <summary>Protobuf field number for the column identifier.</summary>
    private const int ColumnField = 2;

    /// <summary>Protobuf field number for the stream byte length.</summary>
    private const int LengthField = 3;

    /// <summary>Protobuf field number for column encodings.</summary>
    private const int EncodingField = 2;

    /// <summary>Protobuf field number for the writer time zone.</summary>
    private const int TimeZoneField = 3;

    /// <summary>Appends the descriptor for one physical column stream.</summary>
    /// <param name="footer">Stripe footer buffer.</param>
    /// <param name="column">Physical column identifier.</param>
    /// <param name="kind">ORC stream kind.</param>
    /// <param name="length">Encoded stream length in bytes.</param>
    internal static void Stream(ArrayBufferWriter<byte> footer, int column, int kind, int length)
    {
        var descriptor = new ArrayBufferWriter<byte>();
        OrcWire.Integer(descriptor, 1, (ulong)kind);
        OrcWire.Integer(descriptor, ColumnField, (ulong)column);
        OrcWire.Integer(descriptor, LengthField, (ulong)length);
        OrcWire.Blob(footer, 1, descriptor.WrittenSpan);
    }

    /// <summary>Appends DIRECT encodings for the root and every column, then the UTC writer zone.</summary>
    /// <param name="footer">Stripe footer buffer.</param>
    /// <param name="columnCount">Number of data columns, excluding the root.</param>
    internal static void Complete(ArrayBufferWriter<byte> footer, int columnCount)
    {
        var direct = new ArrayBufferWriter<byte>();
        OrcWire.Integer(direct, 1, 0);
        for (var column = 0; column <= columnCount; column++)
        {
            OrcWire.Blob(footer, EncodingField, direct.WrittenSpan);
        }

        OrcWire.Text(footer, TimeZoneField, "UTC");
    }
}
