// Copyright (c) 2019-2026 Chris Pulman and contributors. All rights reserved.
// Chris Pulman and contributors licenses this file to you under the MIT license.
// See the LICENSE file in the project root for full license information.

namespace ReactiveDB.Tests;

/// <summary>Checks logical reader resolution against independently encoded physical Avro data.</summary>
public sealed class AvroLogicalWireResolutionTests
{
    /// <summary>The resolved root field.</summary>
    private const string Value = "v";

    /// <summary>Reader dates decode raw signed-day wire values without a logical writer.</summary>
    /// <param name="hex">Independently encoded integer bytes.</param>
    /// <param name="days">Expected epoch-relative day count.</param>
    /// <returns>Test completion.</returns>
    [Test]
    [Arguments("02", 1)]
    [Arguments("01", -1)]
    public async Task DateFromPhysicalWire(string hex, int days)
    {
        await using var stream = AvroFixture.Open("\"int\"", Convert.FromHexString(hex));
        const string reader = """
            {"type":"record","name":"sample","fields":[{"name":"v","type":{"type":"int","logicalType":"date"}}]}
            """;
        var row = await AvroFile.ReadResolvedLogicalAsync(stream, reader, CancellationToken.None).SingleAsync();
        await Assert.That(row[Value]).IsEqualTo(DateOnly.FromDateTime(DateTime.UnixEpoch).AddDays(days));
    }

    /// <summary>Integer-to-long promotion occurs before applying the reader timestamp annotation.</summary>
    /// <returns>Test completion.</returns>
    [Test]
    public async Task TimestampFromPromotedIntegerWire()
    {
        await using var stream = AvroFixture.Open("\"int\"", Convert.FromHexString("02"));
        const string reader = """
            {"type":"record","name":"sample","fields":[{"name":"v","type":{"type":"long","logicalType":"timestamp-millis"}}]}
            """;
        var row = await AvroFile.ReadResolvedLogicalAsync(stream, reader).SingleAsync();
        await Assert.That(row[Value]).IsEqualTo(DateTime.UnixEpoch.AddMilliseconds(1));
        await Assert.That(((DateTime)row[Value]!).Kind).IsEqualTo(DateTimeKind.Utc);
    }

    /// <summary>Discarded writer-only fields are consumed physically without validating their logical values.</summary>
    /// <param name="discardedType">Annotated writer-only field type.</param>
    /// <param name="discardedHex">Physically valid bytes with an invalid logical value.</param>
    /// <returns>Test completion.</returns>
    [Test]
    [Arguments("{\"type\":\"string\",\"logicalType\":\"uuid\"}", "06626164")]
    [Arguments("{\"type\":\"int\",\"logicalType\":\"date\"}", "FEFFFFFF0F")]
    [Arguments("{\"type\":\"int\",\"logicalType\":\"time-millis\"}", "01")]
    [Arguments("{\"type\":\"long\",\"logicalType\":\"timestamp-millis\"}", "FEFFFFFFFFFFFFFFFF01")]
    public async Task WriterOnlyLogicalValuesAreDiscarded(string discardedType, string discardedHex)
    {
        var writerType = $$$"""{"type":"record","name":"Payload","fields":[{"name":"kept","type":"int"},{"name":"discarded","type":{{{discardedType}}}}]}""";
        var bytes = Convert.FromHexString($"02{discardedHex}");
        await using var stream = AvroFixture.Open(writerType, bytes);
        const string reader = """
            {"type":"record","name":"sample","fields":[{"name":"v","type":{"type":"record","name":"Payload",
            "fields":[{"name":"kept","type":{"type":"int","logicalType":"date"}}]}}]}
            """;
        var row = await AvroFile.ReadResolvedLogicalAsync(stream, reader, CancellationToken.None).SingleAsync();
        var payload = (IReadOnlyDictionary<string, object?>)row[Value]!;
        await Assert.That(payload.Count).IsEqualTo(1);
        await Assert.That(payload["kept"]).IsEqualTo(DateOnly.FromDateTime(DateTime.UnixEpoch).AddDays(1));
    }
}
