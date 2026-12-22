// Copyright (c) 2019-2026 Chris Pulman and contributors. All rights reserved.
// Chris Pulman and contributors licenses this file to you under the MIT license.
// See the LICENSE file in the project root for full license information.

namespace ReactiveDB.Tests;

/// <summary>Checks fixed-size Avro values and their schema validation.</summary>
public sealed class AvroFixedTests
{
    /// <summary>High Bit.</summary>
    private const int HighBit = 128;

    /// <summary>Fixed-size field schema.</summary>
    private const string FieldSchema = """{"type":"fixed","name":"Digest","size":3}""";

    /// <summary>Record schema containing a fixed-size field.</summary>
    private const string Schema = """{"type":"record","name":"sample","fields":[{"name":"v","type":{"type":"fixed","name":"Digest","size":3}}]}""";

    /// <summary>Reads the raw fixed bytes without a length prefix.</summary>
    /// <returns>Test completion.</returns>
    [Test]
    public async Task Read_Fixed_ReturnsBytes()
    {
        await using var stream = AvroFixture.Open(FieldSchema, [0, HighBit, byte.MaxValue]);
        var row = await AvroFile.ReadAsync(stream, CancellationToken.None).SingleAsync(CancellationToken.None);
        await Assert.That(Convert.ToHexString((byte[])row["v"]!)).IsEqualTo("0080FF");
    }

    /// <summary>Writes and reads fixed bytes with either supported codec.</summary>
    /// <param name="deflate">Whether to compress the block.</param>
    /// <returns>Test completion.</returns>
    [Test]
    [Arguments(false)]
    [Arguments(true)]
    public async Task Write_Fixed_RoundTrips(bool deflate)
    {
        IReadOnlyDictionary<string, object?>[] rows = [new Dictionary<string, object?> { ["v"] = new byte[] { 0, HighBit, byte.MaxValue } }];
        await using var stream = new MemoryStream();
        await AvroFile.WriteAsync(stream, Schema, rows.ToAsyncEnumerable(), deflate, cancellationToken: CancellationToken.None);
        stream.Position = 0;
        var row = await AvroFile.ReadAsync(stream, CancellationToken.None).SingleAsync(CancellationToken.None);
        await Assert.That(Convert.ToHexString((byte[])row["v"]!)).IsEqualTo("0080FF");
    }

    /// <summary>Rejects missing, malformed, or unsupported fixed sizes.</summary>
    /// <param name="fieldSchema">The fixed schema to validate.</param>
    /// <returns>Test completion.</returns>
    [Test]
    [Arguments("{\"type\":\"fixed\",\"name\":\"Digest\"}")]
    [Arguments("{\"type\":\"fixed\",\"name\":\"Digest\",\"size\":-1}")]
    [Arguments("{\"type\":\"fixed\",\"name\":\"Digest\",\"size\":0}")]
    [Arguments("{\"type\":\"fixed\",\"name\":\"Digest\",\"size\":67108865}")]
    [Arguments("{\"type\":\"fixed\",\"name\":\"Digest\",\"size\":1.5}")]
    [Arguments("{\"type\":\"fixed\",\"name\":\"Digest\",\"size\":\"3\"}")]
    public async Task Read_InvalidFixedSize_Throws(string fieldSchema)
    {
        await using var stream = AvroFixture.Open(fieldSchema, []);
        await Assert.That(async () => await AvroFile.ReadAsync(stream, CancellationToken.None).ToArrayAsync(CancellationToken.None)).Throws<InvalidDataException>();
    }

    /// <summary>Rejects fixed data shorter than the size in its schema.</summary>
    /// <returns>Test completion.</returns>
    [Test]
    public async Task Read_TruncatedFixed_Throws()
    {
        await using var stream = AvroFixture.Open(FieldSchema, [0, HighBit]);
        await Assert.That(async () => await AvroFile.ReadAsync(stream, CancellationToken.None).ToArrayAsync(CancellationToken.None)).Throws<EndOfStreamException>();
    }

    /// <summary>Rejects a fixed value with an incompatible CLR type.</summary>
    /// <returns>Test completion.</returns>
    [Test]
    public async Task Write_FixedWrongType_Throws()
    {
        IReadOnlyDictionary<string, object?>[] rows = [new Dictionary<string, object?> { ["v"] = "abc" }];
        await using var stream = new MemoryStream();
        await Assert.That(async () => await AvroFile.WriteAsync(stream, Schema, rows.ToAsyncEnumerable(), cancellationToken: CancellationToken.None)).Throws<InvalidDataException>();
    }

    /// <summary>Rejects fixed byte arrays whose lengths differ from the schema.</summary>
    /// <param name="length">Number of bytes in the value.</param>
    /// <returns>Test completion.</returns>
    [Test]
    [Arguments(2)]
    [Arguments(4)]
    public async Task Write_FixedWrongLength_Throws(int length)
    {
        IReadOnlyDictionary<string, object?>[] rows = [new Dictionary<string, object?> { ["v"] = new byte[length] }];
        await using var stream = new MemoryStream();
        await Assert.That(async () => await AvroFile.WriteAsync(stream, Schema, rows.ToAsyncEnumerable(), cancellationToken: CancellationToken.None)).Throws<InvalidDataException>();
    }
}
