// Copyright (c) 2019-2026 Chris Pulman and contributors. All rights reserved.
// Chris Pulman and contributors licenses this file to you under the MIT license.
// See the LICENSE file in the project root for full license information.

namespace ReactiveDB.Tests;

/// <summary>Map interoperability and validation tests.</summary>
public sealed class AvroMapTests
{
    /// <summary>Encoded One.</summary>
    private const int EncodedOne = 2;

    /// <summary>Sized Length.</summary>
    private const int SizedLength = 6;

    /// <summary>Key Byte.</summary>
    private const int KeyByte = 97;

    /// <summary>Encoded Seven.</summary>
    private const int EncodedSeven = 14;

    /// <summary>Sample Value.</summary>
    private const int SampleValue = 7;

    /// <summary>Encoded Eight.</summary>
    private const int EncodedEight = 16;

    /// <summary>Map field schema.</summary>
    private const string MapSchema = "{\"type\":\"map\",\"values\":\"int\"}";

    /// <summary>Reads independently encoded positive and sized map blocks.</summary>
    /// <param name="sized">Whether the collection block includes a byte size.</param>
    /// <returns>Test completion.</returns>
    [Test]
    [Arguments(false)]
    [Arguments(true)]
    public async Task ReadsIndependentBlocks(bool sized)
    {
        byte[] payload = sized ? [1, SizedLength, EncodedOne, KeyByte, EncodedSeven, 0] : [EncodedOne, EncodedOne, KeyByte, EncodedSeven, 0];
        await using var source = AvroFixture.Open(MapSchema, payload);
        var rows = await AvroFile.ReadAsync(source).ToArrayAsync();
        var map = (IReadOnlyDictionary<string, object?>)rows[0]["v"]!;
        await Assert.That(map.Count).IsEqualTo(1);
        await Assert.That(map["a"]).IsEqualTo(SampleValue);
    }

    /// <summary>Rejects duplicate keys across collection blocks.</summary>
    /// <returns>Test completion.</returns>
    [Test]
    public async Task RejectsDuplicateKeys()
    {
        await using var source = AvroFixture.Open(MapSchema, [EncodedOne, EncodedOne, KeyByte, EncodedSeven, EncodedOne, EncodedOne, KeyByte, EncodedEight, 0]);
        await Assert.That(async () => await AvroFile.ReadAsync(source).ToArrayAsync()).Throws<InvalidDataException>();
    }

    /// <summary>Rejects a cumulative collection count exceeding the entry limit.</summary>
    /// <returns>Test completion.</returns>
    [Test]
    public async Task RejectsCumulativeEntryLimit()
    {
        await using var source = AvroFixture.Open(MapSchema, Convert.FromHexString("0202610E80897A00"));
        await Assert.That(async () => await AvroFile.ReadAsync(source).ToArrayAsync()).Throws<InvalidDataException>();
    }

    /// <summary>Round trips empty maps and maps nested inside maps.</summary>
    /// <param name="nested">Whether the map contains another map.</param>
    /// <returns>Test completion.</returns>
    [Test]
    [Arguments(false)]
    [Arguments(true)]
    public async Task RoundTripsMaps(bool nested)
    {
        var field = nested ? $$"""{"type":"map","values":{{MapSchema}}}""" : MapSchema;
        var value = new Dictionary<string, object?>();
        if (nested)
        {
            value.Add("outer", new Dictionary<string, object?> { ["inner"] = SampleValue });
        }

        var schema = $$"""{"type":"record","name":"MapRow","fields":[{"name":"v","type":{{field}}}]}""";
        await using var stream = new MemoryStream();
        await AvroFile.WriteAsync(stream, schema, Rows(value));
        stream.Position = 0;
        var rows = await AvroFile.ReadAsync(stream).ToArrayAsync();
        var map = (IReadOnlyDictionary<string, object?>)rows[0]["v"]!;
        await Assert.That(map.Count).IsEqualTo(nested ? 1 : 0);
        if (!nested)
        {
            return;
        }

        var inner = (IReadOnlyDictionary<string, object?>)map["outer"]!;
        await Assert.That(inner["inner"]).IsEqualTo(SampleValue);
    }

    /// <summary>Rejects an incompatible map value.</summary>
    /// <returns>Test completion.</returns>
    [Test]
    public async Task RejectsInvalidMapType()
    {
        const string schema = "{\"type\":\"record\",\"name\":\"MapRow\",\"fields\":[{\"name\":\"v\",\"type\":{\"type\":\"map\",\"values\":\"int\"}}]}";
        await using var stream = new MemoryStream();
        await Assert.That(async () => await AvroFile.WriteAsync(stream, schema, Rows("invalid"))).Throws<InvalidDataException>();
    }

    /// <summary>Produces a single record asynchronously.</summary>
    /// <param name="value">Field value.</param>
    /// <returns>The record sequence.</returns>
    private static async IAsyncEnumerable<IReadOnlyDictionary<string, object?>> Rows(object value)
    {
        await Task.CompletedTask;
        yield return new Dictionary<string, object?> { ["v"] = value };
    }
}
