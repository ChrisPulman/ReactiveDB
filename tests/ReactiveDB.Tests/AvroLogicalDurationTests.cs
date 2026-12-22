// Copyright (c) 2019-2026 Chris Pulman and contributors. All rights reserved.
// Chris Pulman and contributors licenses this file to you under the MIT license.
// See the LICENSE file in the project root for full license information.

namespace ReactiveDB.Tests;

/// <summary>Checks opt-in Avro duration semantics against independently encoded fixed bytes.</summary>
public sealed class AvroLogicalDurationTests
{
    /// <summary>One record per output block.</summary>
    private const int BlockRecords = 1;

    /// <summary>Duration fixed width.</summary>
    private const int DurationSize = 12;

    /// <summary>Nontrivial unsigned month count.</summary>
    private const uint Months = 0x04030201;

    /// <summary>Nontrivial unsigned day count.</summary>
    private const uint Days = 0x08070605;

    /// <summary>Nontrivial unsigned millisecond count.</summary>
    private const uint Milliseconds = 0x0c0b0a09;

    /// <summary>Annotated fixed schema.</summary>
    private const string Field = "{\"type\":\"fixed\",\"name\":\"duration_value\",\"size\":12,\"logicalType\":\"duration\"}";

    /// <summary>Named reference field.</summary>
    private const string Again = "again";

    /// <summary>Physical duration bytes in little endian component order.</summary>
    private static readonly byte[] Wire = [1, 2, 3, 4, 5, 6, 7, 8, 9, 10, 11, 12];

    /// <summary>Logical reads decode all three unsigned little endian components.</summary>
    /// <returns>Test completion.</returns>
    [Test]
    public async Task IndependentWireDecodesDuration()
    {
        await using var stream = AvroFixture.Open(Field, Wire);
        var logical = await AvroFile.ReadLogicalAsync(stream, CancellationToken.None).SingleAsync();
        await Assert.That(logical["v"]).IsEqualTo(new AvroDuration(Months, Days, Milliseconds));
        stream.Position = 0;
        var physical = await AvroFile.ReadAsync(stream, CancellationToken.None).SingleAsync();
        await Assert.That((byte[])physical["v"]!).IsEquivalentTo(Wire);
    }

    /// <summary>Logical writes retain physical fixed bytes and named-reference semantics.</summary>
    /// <returns>Test completion.</returns>
    [Test]
    public async Task NamedReferencesWriteExactFixedBytes()
    {
        const string schema = $"{{\"type\":\"record\",\"name\":\"sample\",\"fields\":[{{\"name\":\"v\",\"type\":{Field}}},{{\"name\":\"again\",\"type\":\"duration_value\"}}]}}";
        var first = new AvroDuration(Months, Days, Milliseconds);
        var second = new AvroDuration(uint.MaxValue, 0, uint.MaxValue);
        IReadOnlyDictionary<string, object?>[] input = [new Dictionary<string, object?> { ["v"] = first, [Again] = second }];
        await using var stream = new MemoryStream();
        await AvroFile.WriteLogicalAsync(stream, schema, input.ToAsyncEnumerable(), AvroCodec.None, BlockRecords, CancellationToken.None);
        stream.Position = 0;
        var row = await AvroFile.ReadAsync(stream, CancellationToken.None).SingleAsync();
        await Assert.That((byte[])row["v"]!).IsEquivalentTo(Wire);
        var reference = (byte[])row[Again]!;
        await Assert.That(reference.Length).IsEqualTo(DurationSize);
        await Assert.That(System.Buffers.Binary.BinaryPrimitives.ReadUInt32LittleEndian(reference)).IsEqualTo(uint.MaxValue);
        stream.Position = 0;
        var logical = await AvroFile.ReadLogicalAsync(stream, CancellationToken.None).SingleAsync();
        await Assert.That(logical[Again]).IsEqualTo(new AvroDuration(uint.MaxValue, 0, uint.MaxValue));
    }

    /// <summary>Invalid duration annotations fall back to physical values.</summary>
    /// <param name="schema">Invalid annotated schema.</param>
    /// <param name="payload">Independent datum.</param>
    /// <returns>Test completion.</returns>
    [Test]
    [Arguments("{\"type\":\"fixed\",\"name\":\"short_duration\",\"size\":1,\"logicalType\":\"duration\"}", new byte[] { 7 })]
    [Arguments("{\"type\":\"bytes\",\"logicalType\":\"duration\"}", new byte[] { 2, 7 })]
    public async Task InvalidAnnotationsRemainPhysical(string schema, byte[] payload)
    {
        await using var stream = AvroFixture.Open(schema, payload);
        var row = await AvroFile.ReadLogicalAsync(stream, CancellationToken.None).SingleAsync();
        await Assert.That(row["v"]).IsTypeOf<byte[]>();
    }

    /// <summary>Logical writes reject physical bytes and null for a required duration.</summary>
    /// <param name="useNull">Whether the wrong input is null.</param>
    /// <returns>Test completion.</returns>
    [Test]
    [Arguments(false)]
    [Arguments(true)]
    public async Task InvalidLogicalWritesAreRejected(bool useNull)
    {
        const string schema = $"{{\"type\":\"record\",\"name\":\"sample\",\"fields\":[{{\"name\":\"v\",\"type\":{Field}}}]}}";
        IReadOnlyDictionary<string, object?>[] input = [new Dictionary<string, object?> { ["v"] = useNull ? null : Wire }];
        await using var stream = new MemoryStream();
        await Assert.That(async () => await AvroFile.WriteLogicalAsync(stream, schema, input.ToAsyncEnumerable(), AvroCodec.None, BlockRecords, CancellationToken.None)).Throws<InvalidDataException>();
    }
}
