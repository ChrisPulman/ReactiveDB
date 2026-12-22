// Copyright (c) 2019-2026 Chris Pulman and contributors. All rights reserved.
// Chris Pulman and contributors licenses this file to you under the MIT license.
// See the LICENSE file in the project root for full license information.

using System.Text;

namespace ReactiveDB.Tests;

/// <summary>Checks Avro UUID logical types against physical wire values.</summary>
public sealed class AvroLogicalUuidTests
{
    /// <summary>UUID with distinguishable byte order.</summary>
    private const string UuidText = "00112233-4455-6677-8899-aabbccddeeff";

    /// <summary>Network-order UUID bytes.</summary>
    private const string UuidHex = "00112233445566778899AABBCCDDEEFF";

    /// <summary>String-backed UUID field.</summary>
    private const string StringField = """{"type":"string","logicalType":"uuid"}""";

    /// <summary>Fixed-backed UUID field.</summary>
    private const string FixedField = """{"type":"fixed","name":"Uid","size":16,"logicalType":"uuid"}""";

    /// <summary>Named fixed definition and its reference in one nested record.</summary>
    private const string NamedField = """{"type":"record","name":"Named","namespace":"example","fields":["""
        + """{"name":"a","type":{"type":"fixed","name":"Uid","size":16,"logicalType":"uuid"}},{"name":"b","type":"example.Uid"}]}""";

    /// <summary>Synchronization marker byte count.</summary>
    private const int SyncLength = 16;

    /// <summary>Wrapped record field name.</summary>
    private const string ValueColumn = "v";

    /// <summary>Decodes independent string and fixed payloads to the same Guid.</summary>
    /// <param name="fixedValue">Whether to use fixed rather than string physical encoding.</param>
    /// <returns>Test completion.</returns>
    [Test]
    [Arguments(false)]
    [Arguments(true)]
    public async Task ReadsIndependentWireValues(bool fixedValue)
    {
        var payload = fixedValue ? Convert.FromHexString(UuidHex) : StringPayload(UuidText);
        await using var stream = AvroFixture.Open(fixedValue ? FixedField : StringField, payload);
        var row = await AvroFile.ReadLogicalAsync(stream, CancellationToken.None).SingleAsync();
        await Assert.That(row[ValueColumn]).IsEqualTo(Guid.Parse(UuidText));
    }

    /// <summary>Writes canonical text or network-order bytes and retains physical reader compatibility.</summary>
    /// <param name="fixedValue">Whether the field is fixed.</param>
    /// <returns>Test completion.</returns>
    [Test]
    [Arguments(false)]
    [Arguments(true)]
    public async Task WritesCanonicalWireValues(bool fixedValue)
    {
        var schema = RecordSchema(fixedValue ? FixedField : StringField);
        await using var stream = new MemoryStream();
        await AvroFile.WriteLogicalAsync(stream, schema, Rows(Guid.Parse(UuidText)), AvroCodec.None, 1, CancellationToken.None);
        var datum = fixedValue ? Convert.FromHexString(UuidHex) : StringPayload(UuidText);
        var bytes = stream.ToArray();
        await Assert.That(bytes.AsSpan(bytes.Length - SyncLength - datum.Length, datum.Length).SequenceEqual(datum)).IsTrue();
        stream.Position = 0;
        var physical = await AvroFile.ReadAsync(stream, CancellationToken.None).SingleAsync();
        if (fixedValue)
        {
            await Assert.That(Convert.ToHexString((byte[])physical[ValueColumn]!)).IsEqualTo(UuidHex);
        }
        else
        {
            await Assert.That(physical[ValueColumn]).IsEqualTo(UuidText);
        }

        stream.Position = 0;
        var logical = await AvroFile.ReadLogicalAsync(stream, CancellationToken.None).SingleAsync();
        await Assert.That(logical[ValueColumn]).IsEqualTo(Guid.Parse(UuidText));
    }

    /// <summary>Applies the logical type through a qualified named fixed reference.</summary>
    /// <returns>Test completion.</returns>
    [Test]
    public async Task NamedFixedReference()
    {
        var bytes = Convert.FromHexString(UuidHex);
        await using var stream = AvroFixture.Open(NamedField, [.. bytes, .. bytes]);
        var row = await AvroFile.ReadLogicalAsync(stream, CancellationToken.None).SingleAsync();
        var record = (IReadOnlyDictionary<string, object?>)row[ValueColumn]!;
        var expected = Guid.Parse(UuidText);
        await Assert.That(record["a"]).IsEqualTo(expected);
        await Assert.That(record["b"]).IsEqualTo(expected);

        IReadOnlyDictionary<string, object?> value = new Dictionary<string, object?> { ["a"] = expected, ["b"] = expected };
        await using var output = new MemoryStream();
        await AvroFile.WriteLogicalAsync(output, RecordSchema(NamedField), Rows(value), AvroCodec.None, 1, CancellationToken.None);
        output.Position = 0;
        var physical = await AvroFile.ReadAsync(output, CancellationToken.None).SingleAsync();
        var physicalRecord = (IReadOnlyDictionary<string, object?>)physical[ValueColumn]!;
        await Assert.That(Convert.ToHexString((byte[])physicalRecord["a"]!)).IsEqualTo(UuidHex);
        await Assert.That(Convert.ToHexString((byte[])physicalRecord["b"]!)).IsEqualTo(UuidHex);
    }

    /// <summary>Rejects noncanonical string payloads instead of silently accepting them as Guid.</summary>
    /// <param name="text">Invalid UUID text.</param>
    /// <returns>Test completion.</returns>
    [Test]
    [Arguments("not-a-uuid")]
    [Arguments("00112233445566778899aabbccddeeff")]
    [Arguments("{00112233-4455-6677-8899-aabbccddeeff}")]
    public async Task InvalidStringPayload(string text)
    {
        await using var stream = AvroFixture.Open(StringField, StringPayload(text));
        await Assert.That(async () => await AvroFile.ReadLogicalAsync(stream, CancellationToken.None).ToArrayAsync()).Throws<InvalidDataException>();
    }

    /// <summary>Rejects non-Guid logical values on either supported physical representation.</summary>
    /// <param name="fixedValue">Whether the field is fixed.</param>
    /// <returns>Test completion.</returns>
    [Test]
    [Arguments(false)]
    [Arguments(true)]
    public async Task InvalidLogicalWrite(bool fixedValue)
    {
        var schema = RecordSchema(fixedValue ? FixedField : StringField);
        foreach (var value in new object?[] { UuidText, null })
        {
            await using var stream = new MemoryStream();
            await Assert.That(async () => await AvroFile.WriteLogicalAsync(stream, schema, Rows(value), AvroCodec.None, 1, CancellationToken.None))
                .Throws<InvalidDataException>();
        }
    }

    /// <summary>Rejects a truncated fixed UUID datum.</summary>
    /// <returns>Test completion.</returns>
    [Test]
    public async Task TruncatedFixedPayload()
    {
        var bytes = Convert.FromHexString(UuidHex);
        await using var stream = AvroFixture.Open(FixedField, bytes[..^1]);
        await Assert.That(async () => await AvroFile.ReadLogicalAsync(stream, CancellationToken.None).ToArrayAsync()).Throws<EndOfStreamException>();
    }

    /// <summary>Falls back to the physical type for unknown or incompatible UUID annotations.</summary>
    /// <param name="field">Physical schema with unsupported annotation.</param>
    /// <param name="payloadHex">Independently encoded datum.</param>
    /// <param name="expected">Expected physical value.</param>
    /// <returns>Test completion.</returns>
    [Test]
    [Arguments("{\"type\":\"int\",\"logicalType\":\"uuid\"}", "0E", 7)]
    [Arguments("{\"type\":\"string\",\"logicalType\":\"future\"}", "06616263", "abc")]
    public async Task InvalidAnnotationsRemainPhysical(string field, string payloadHex, object expected)
    {
        await using var stream = AvroFixture.Open(field, Convert.FromHexString(payloadHex));
        var row = await AvroFile.ReadLogicalAsync(stream, CancellationToken.None).SingleAsync();
        await Assert.That(row[ValueColumn]).IsEqualTo(expected);
    }

    /// <summary>Wrong-size UUID fixed annotations retain fixed bytes instead of becoming Guid.</summary>
    /// <returns>Test completion.</returns>
    [Test]
    public async Task WrongFixedSizeRemainsPhysical()
    {
        const string field = """{"type":"fixed","name":"ShortUid","size":3,"logicalType":"uuid"}""";
        await using var stream = AvroFixture.Open(field, Convert.FromHexString("010203"));
        var row = await AvroFile.ReadLogicalAsync(stream, CancellationToken.None).SingleAsync();
        await Assert.That(Convert.ToHexString((byte[])row[ValueColumn]!)).IsEqualTo("010203");
    }

    /// <summary>Wraps one field schema in a record.</summary>
    /// <param name="field">Field type JSON.</param>
    /// <returns>Record schema JSON.</returns>
    private static string RecordSchema(string field) => $$"""{"type":"record","name":"sample","fields":[{"name":"v","type":{{field}}}]}""";

    /// <summary>Creates one record for the writer.</summary>
    /// <param name="value">Logical or physical value.</param>
    /// <returns>Record sequence.</returns>
    [System.Runtime.CompilerServices.MethodImpl(System.Runtime.CompilerServices.MethodImplOptions.AggressiveInlining)]
    private static IAsyncEnumerable<IReadOnlyDictionary<string, object?>> Rows(object? value) =>
        new IReadOnlyDictionary<string, object?>[] { new Dictionary<string, object?> { [ValueColumn] = value } }.ToAsyncEnumerable();

    /// <summary>Encodes a short UTF-8 string with its Avro zigzag length.</summary>
    /// <param name="value">String to encode.</param>
    /// <returns>Encoded datum.</returns>
    private static byte[] StringPayload(string value)
    {
        var bytes = Encoding.UTF8.GetBytes(value);
        const int zigzagMultiplier = 2;
        return [(byte)(bytes.Length * zigzagMultiplier), .. bytes];
    }
}
