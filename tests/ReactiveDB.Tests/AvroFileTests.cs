// Copyright (c) 2019-2026 Chris Pulman and contributors. All rights reserved.
// Chris Pulman and contributors licenses this file to you under the MIT license.
// See the LICENSE file in the project root for full license information.

using System.IO.Compression;
using System.Text;

namespace ReactiveDB.Tests;

/// <summary>Encoded Avro container interoperability and corruption checks.</summary>
public sealed class AvroFileTests
{
    /// <summary>Reads nullable strings and arrays under both supported codecs.</summary>
    /// <param name="deflate">Whether the block uses raw deflate compression.</param>
    /// <returns>Test completion.</returns>
    [Test]
    [Arguments(false)]
    [Arguments(true)]
    public async Task ReadsRecords(bool deflate)
    {
        using var stream = Container(deflate);
        var rows = await AvroFile.ReadAsync(stream).ToArrayAsync();
        await Assert.That(rows.Length).IsEqualTo(2);
        await Assert.That(rows[0]["id"]).IsEqualTo(7L);
        await Assert.That(rows[0]["name"]).IsEqualTo("hello");
        await Assert.That((object?[])rows[0]["items"]!).IsEquivalentTo(new object?[] { 1, -2 });
        await Assert.That(rows[1]["name"]).IsNull();
        await Assert.That(stream.CanRead).IsTrue();
    }

    /// <summary>Rejects a corrupted synchronization marker.</summary>
    /// <returns>Test completion.</returns>
    [Test]
    public async Task RejectsSyncMismatch()
    {
        using var encoded = Container(false);
        var bytes = encoded.ToArray();
        bytes[^1] ^= 1;
        using var source = new MemoryStream(bytes);
        await Assert.That(async () => await AvroFile.ReadAsync(source).ToArrayAsync()).Throws<InvalidDataException>();
    }

    /// <summary>Rejects invalid magic and unsupported codecs before yielding records.</summary>
    /// <returns>Test completion.</returns>
    [Test]
    public async Task RejectsInvalidHeader()
    {
        using var encoded = Container(false);
        var bytes = encoded.ToArray();
        bytes[0] = 0;
        using var badMagic = new MemoryStream(bytes);
        await Assert.That(async () => await AvroFile.ReadAsync(badMagic).ToArrayAsync()).Throws<InvalidDataException>();
        bytes = encoded.ToArray();
        var codec = bytes.AsSpan().IndexOf("avro.codec"u8) + "avro.codec"u8.Length + 1;
        "brot"u8.CopyTo(bytes.AsSpan(codec));
        using var badCodec = new MemoryStream(bytes);
        await Assert.That(async () => await AvroFile.ReadAsync(badCodec).ToArrayAsync()).Throws<InvalidDataException>();
    }

    /// <summary>Rejects a truncated block and observes pre-cancellation.</summary>
    /// <returns>Test completion.</returns>
    [Test]
    public async Task RejectsTruncationAndCancellation()
    {
        using var encoded = Container(false);
        using var truncated = new MemoryStream(encoded.ToArray()[..^1]);
        await Assert.That(async () => await AvroFile.ReadAsync(truncated).ToArrayAsync()).Throws<EndOfStreamException>();
        using var cancellation = new CancellationTokenSource();
        await cancellation.CancelAsync();
        await Assert.That(async () => await AvroFile.ReadAsync(encoded, cancellation.Token).ToArrayAsync()).Throws<OperationCanceledException>();
    }

    /// <summary>Creates independent wire bytes for two records.</summary>
    private static MemoryStream Container(bool deflate)
    {
        const string schema = """{"type":"record","name":"sample","fields":[{"name":"id","type":"long"},{"name":"name","type":["null","string"]},{"name":"items","type":{"type":"array","items":"int"}}]}""";
        var output = new MemoryStream();
        output.Write("Obj\u0001"u8);
        WriteLong(output, 2);
        WriteBytes(output, Encoding.UTF8.GetBytes("avro.schema"));
        WriteBytes(output, Encoding.UTF8.GetBytes(schema));
        WriteBytes(output, Encoding.UTF8.GetBytes("avro.codec"));
        WriteBytes(output, Encoding.UTF8.GetBytes(deflate ? "deflate" : "null"));
        WriteLong(output, 0);
        var sync = new byte[16];
        output.Write(sync);
        using var records = new MemoryStream();
        WriteLong(records, 7);
        WriteLong(records, 1);
        WriteBytes(records, "hello"u8.ToArray());
        WriteLong(records, -2);
        WriteLong(records, 2);
        WriteLong(records, 1);
        WriteLong(records, -2);
        WriteLong(records, 0);
        WriteLong(records, 8);
        WriteLong(records, 0);
        WriteLong(records, 0);
        var payload = records.ToArray();
        if (deflate)
        {
            using var compressed = new MemoryStream();
            using (var encoder = new DeflateStream(compressed, CompressionLevel.Fastest, true))
            {
                encoder.Write(payload);
            }

            payload = compressed.ToArray();
        }

        WriteLong(output, 2);
        WriteBytes(output, payload);
        output.Write(sync);
        output.Position = 0;
        return output;
    }

    /// <summary>Writes a length-prefixed value.</summary>
    private static void WriteBytes(Stream output, byte[] bytes)
    {
        WriteLong(output, bytes.Length);
        output.Write(bytes);
    }

    /// <summary>Writes a zigzag integer.</summary>
    private static void WriteLong(Stream output, long value)
    {
        var encoded = (ulong)((value << 1) ^ (value >> 63));
        while (encoded >= 128)
        {
            output.WriteByte((byte)((encoded & 127) | 128));
            encoded >>= 7;
        }

        output.WriteByte((byte)encoded);
    }
}

