// Copyright (c) 2019-2026 Chris Pulman and contributors. All rights reserved.
// Chris Pulman and contributors licenses this file to you under the MIT license.
// See the LICENSE file in the project root for full license information.

namespace ReactiveDB.Tests;

/// <summary>Reads independently encoded Zstandard Avro blocks through the public reader.</summary>
public sealed class AvroCodecZstandardTests
{
    /// <summary>Known integer encoded by the raw frame datum.</summary>
    private const int ExpectedValue = 42;

    /// <summary>Length of the synchronization marker.</summary>
    private const int SyncLength = 16;

    /// <summary>Number of metadata pairs.</summary>
    private const int MetadataCount = 2;

    /// <summary>Number of payload bits per varint byte.</summary>
    private const int PayloadBits = 7;

    /// <summary>Varint continuation flag.</summary>
    private const ulong Continuation = 128;

    /// <summary>Varint payload mask.</summary>
    private const ulong PayloadMask = 127;

    /// <summary>Single-segment frame with one last raw block containing zigzag integer 42.</summary>
    private const string KnownFrame = "28B52FFD200109000054";

    /// <summary>Decodes a known raw frame without using the production writer or compressor.</summary>
    /// <returns>Test completion.</returns>
    [Test]
    public async Task ReadsKnownRawFrame()
    {
        await using var source = Container(KnownFrame);
        var rows = await AvroFile.ReadAsync(source).ToArrayAsync();
        await Assert.That(rows.Length).IsEqualTo(1);
        await Assert.That(rows[0]["v"]).IsEqualTo(ExpectedValue);
    }

    /// <summary>Rejects corrupted frames, truncated raw blocks and excessive advertised content lengths.</summary>
    /// <param name="frame">Independent malformed Zstandard frame bytes.</param>
    /// <returns>Test completion.</returns>
    [Test]
    [Arguments("00B52FFD200109000054")]
    [Arguments("28B52FFD2001090000")]
    [Arguments("28B52FFDE0FFFFFFFFFFFFFFFF09000054")]
    public async Task RejectsMalformedFrames(string frame)
    {
        await using var source = Container(frame);
        await Assert.That(async () => await AvroFile.ReadAsync(source).ToArrayAsync()).Throws<InvalidDataException>();
    }

    /// <summary>Builds a single-record object container with literal codec metadata.</summary>
    /// <param name="frame">Hexadecimal compressed block.</param>
    /// <returns>Container positioned at its header.</returns>
    private static MemoryStream Container(string frame)
    {
        var output = new MemoryStream();
        output.Write("Obj\u0001"u8);
        WriteLong(output, MetadataCount);
        WriteBytes(output, "avro.schema"u8);
        WriteBytes(output, "{\"type\":\"record\",\"name\":\"Row\",\"fields\":[{\"name\":\"v\",\"type\":\"int\"}]}"u8);
        WriteBytes(output, "avro.codec"u8);
        WriteBytes(output, "zstandard"u8);
        WriteLong(output, 0);
        output.Write(new byte[SyncLength]);
        WriteLong(output, 1);
        WriteBytes(output, Convert.FromHexString(frame));
        output.Write(new byte[SyncLength]);
        output.Position = 0;
        return output;
    }

    /// <summary>Writes length-prefixed metadata or block bytes.</summary>
    /// <param name="output">Destination.</param>
    /// <param name="bytes">Payload.</param>
    private static void WriteBytes(Stream output, ReadOnlySpan<byte> bytes)
    {
        WriteLong(output, bytes.Length);
        output.Write(bytes);
    }

    /// <summary>Writes a positive Avro long with independent zigzag varint encoding.</summary>
    /// <param name="output">Destination.</param>
    /// <param name="value">Nonnegative value.</param>
    private static void WriteLong(Stream output, long value)
    {
        var encoded = (ulong)value << 1;
        while (encoded >= Continuation)
        {
            output.WriteByte((byte)((encoded & PayloadMask) | Continuation));
            encoded >>= PayloadBits;
        }

        output.WriteByte((byte)encoded);
    }
}
