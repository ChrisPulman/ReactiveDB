// Copyright (c) 2019-2026 Chris Pulman and contributors. All rights reserved.
// Chris Pulman and contributors licenses this file to you under the MIT license.
// See the LICENSE file in the project root for full license information.

using System.Text;

namespace ReactiveDB.Tests;

/// <summary>Builds independently encoded Avro object containers for tests.</summary>
internal static class AvroFixture
{
    /// <summary>Length of an Avro synchronization marker.</summary>
    private const int SyncLength = 16;

    /// <summary>Payload bits per variable-length integer byte.</summary>
    private const int VarintBits = 7;

    /// <summary>Continuation flag for a variable-length integer.</summary>
    private const ulong Continuation = 128;

    /// <summary>Mask for variable-length integer payload bits.</summary>
    private const ulong PayloadMask = 127;

    /// <summary>Creates an uncompressed container with one record and one field named v.</summary>
    /// <param name="fieldSchema">Raw JSON schema for the field's type.</param>
    /// <param name="payload">Encoded record datum.</param>
    /// <returns>A stream positioned at the beginning of the container.</returns>
    internal static MemoryStream Open(string fieldSchema, byte[] payload)
    {
        var schema = Encoding.UTF8.GetBytes($"{{\"type\":\"record\",\"name\":\"sample\",\"fields\":[{{\"name\":\"v\",\"type\":{fieldSchema}}}]}}");
        var output = new MemoryStream();
        output.Write("Obj\u0001"u8);
        WriteLong(output, 1);
        WriteBytes(output, "avro.schema"u8);
        WriteBytes(output, schema);
        WriteLong(output, 0);
        var sync = new byte[SyncLength];
        output.Write(sync);
        WriteLong(output, 1);
        WriteBytes(output, payload);
        output.Write(sync);
        output.Position = 0;
        return output;
    }

    /// <summary>Writes a length-prefixed sequence of bytes.</summary>
    /// <param name="output">Destination stream.</param>
    /// <param name="bytes">Bytes to write.</param>
    private static void WriteBytes(Stream output, ReadOnlySpan<byte> bytes)
    {
        WriteLong(output, bytes.Length);
        output.Write(bytes);
    }

    /// <summary>Writes a zigzag encoded signed integer.</summary>
    /// <param name="output">Destination stream.</param>
    /// <param name="value">Signed value.</param>
    private static void WriteLong(Stream output, long value)
    {
        var encoded = (ulong)((value << 1) ^ (value >> 63));
        while (encoded >= Continuation)
        {
            output.WriteByte((byte)((encoded & PayloadMask) | Continuation));
            encoded >>= VarintBits;
        }

        output.WriteByte((byte)encoded);
    }
}
