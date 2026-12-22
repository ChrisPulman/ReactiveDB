// Copyright (c) 2019-2026 Chris Pulman and contributors. All rights reserved.
// Chris Pulman and contributors licenses this file to you under the MIT license.
// See the LICENSE file in the project root for full license information.

using System.Text;

namespace ReactiveDB.Tests;

/// <summary>Checks primitive Avro values and malformed datum encodings.</summary>
public sealed class AvroValueCoverageTests
{
    /// <summary>Avro synchronization marker length.</summary>
    private const int SyncLength = 16;

    /// <summary>Payload bits per variable-length integer byte.</summary>
    private const int VarintBits = 7;

    /// <summary>Continuation flag for a variable-length integer.</summary>
    private const ulong Continuation = 128;

    /// <summary>Mask for variable-length integer payload bits.</summary>
    private const ulong PayloadMask = 127;

    /// <summary>Expected float value.</summary>
    private const float ExpectedFloat = 1.5F;

    /// <summary>Expected double value.</summary>
    private const double ExpectedDouble = -2.25;

    /// <summary>Reads booleans, floating point values and arbitrary bytes in schema order.</summary>
    /// <returns>Test completion.</returns>
    [Test]
    public async Task ReadsPrimitives()
    {
        const string fields = """
            {"name":"flag","type":"boolean"},{"name":"f","type":"float"},
            {"name":"d","type":"double"},{"name":"b","type":"bytes"}
            """;
        await using var stream = Container(fields, "010000C03F00000000000002C00600FF80");
        var row = await AvroFile.ReadAsync(stream).SingleAsync();
        await Assert.That((bool)row["flag"]!).IsTrue();
        await Assert.That(row["f"]).IsEqualTo(ExpectedFloat);
        await Assert.That(row["d"]).IsEqualTo(ExpectedDouble);
        var bytes = (byte[])row["b"]!;
        await Assert.That(Convert.ToHexString(bytes)).IsEqualTo("00FF80");
    }

    /// <summary>Rejects malformed booleans, union indices, integer overflow and sized arrays.</summary>
    /// <param name="type">JSON schema type.</param>
    /// <param name="payload">Hexadecimal encoded record.</param>
    /// <returns>Test completion.</returns>
    [Test]
    [Arguments("\"boolean\"", "02")]
    [Arguments("[\"null\",\"int\"]", "04")]
    [Arguments("[\"null\",\"int\"]", "01")]
    [Arguments("\"int\"", "8080808010")]
    [Arguments("{\"type\":\"array\",\"items\":\"int\"}", "01040200")]
    public async Task RejectsMalformedValues(string type, string payload)
    {
        await using var stream = Container($"{{\"name\":\"v\",\"type\":{type}}}", payload);
        await Assert.That(async () => await AvroFile.ReadAsync(stream).ToArrayAsync()).Throws<InvalidDataException>();
    }

    /// <summary>Rejects truncated primitive values.</summary>
    /// <param name="type">JSON schema type.</param>
    /// <param name="payload">Hexadecimal encoded record.</param>
    /// <returns>Test completion.</returns>
    [Test]
    [Arguments("\"long\"", "80")]
    [Arguments("\"boolean\"", "")]
    [Arguments("\"float\"", "0000")]
    [Arguments("\"double\"", "00000000")]
    public async Task RejectsTruncatedValues(string type, string payload)
    {
        await using var stream = Container($"{{\"name\":\"v\",\"type\":{type}}}", payload);
        await Assert.That(async () => await AvroFile.ReadAsync(stream).ToArrayAsync()).Throws<EndOfStreamException>();
    }

    /// <summary>Builds an uncompressed one-record object container.</summary>
    /// <param name="fields">JSON fields of the record schema.</param>
    /// <param name="payloadHex">Encoded record bytes in hexadecimal.</param>
    /// <returns>A stream positioned at its beginning.</returns>
    private static MemoryStream Container(string fields, string payloadHex)
    {
        var schema = Encoding.UTF8.GetBytes($"{{\"type\":\"record\",\"name\":\"sample\",\"fields\":[{fields}]}}");
        var payload = Convert.FromHexString(payloadHex);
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

    /// <summary>Writes a length-prefixed byte sequence.</summary>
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
