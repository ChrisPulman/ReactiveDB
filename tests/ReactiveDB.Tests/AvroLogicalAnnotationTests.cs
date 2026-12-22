// Copyright (c) 2019-2026 Chris Pulman and contributors. All rights reserved.
// Chris Pulman and contributors licenses this file to you under the MIT license.
// See the LICENSE file in the project root for full license information.

namespace ReactiveDB.Tests;

/// <summary>Checks invalid logical annotations retain their physical Avro representation.</summary>
public sealed class AvroLogicalAnnotationTests
{
    /// <summary>One record per container block.</summary>
    private const int BlockSize = 1;

    /// <summary>A physical numeric fixture value.</summary>
    private const int Seven = 7;

    /// <summary>The record payload field.</summary>
    private const string ValueField = "value";

    /// <summary>The physical byte payload.</summary>
    private static readonly byte[] Payload = [1];

    /// <summary>Invalid decimal annotations are ignored by logical reads and writes.</summary>
    /// <param name="annotation">Decimal schema properties.</param>
    /// <returns>Test completion.</returns>
    [Test]
    [Arguments("\"logicalType\":\"decimal\"")]
    [Arguments("\"logicalType\":\"decimal\",\"precision\":0")]
    [Arguments("\"logicalType\":\"decimal\",\"precision\":-1")]
    [Arguments("\"logicalType\":\"decimal\",\"precision\":1.5")]
    [Arguments("\"logicalType\":\"decimal\",\"precision\":\"2\"")]
    [Arguments("\"logicalType\":\"decimal\",\"precision\":2,\"scale\":-1")]
    [Arguments("\"logicalType\":\"decimal\",\"precision\":2,\"scale\":3")]
    [Arguments("\"logicalType\":\"decimal\",\"precision\":2,\"scale\":1.5")]
    [Arguments("\"logicalType\":\"decimal\",\"precision\":2,\"scale\":\"1\"")]
    [Arguments("\"logicalType\":\"decimal\",\"precision\":null")]
    public async Task InvalidDecimalFallsBack(string annotation)
    {
        var type = $"{{\"type\":\"bytes\",{annotation}}}";
        await CheckAsync(type, Payload);
    }

    /// <summary>Malformed, unknown and physically mismatched annotations retain raw values.</summary>
    /// <param name="type">Annotated Avro field schema.</param>
    /// <param name="physical">Physical fixture kind.</param>
    /// <returns>Test completion.</returns>
    [Test]
    [Arguments("{\"type\":\"int\",\"logicalType\":42}", "int")]
    [Arguments("{\"type\":\"int\",\"logicalType\":null}", "int")]
    [Arguments("{\"type\":\"int\",\"logicalType\":{}}", "int")]
    [Arguments("{\"type\":\"int\",\"logicalType\":\"future-type\"}", "int")]
    [Arguments("{\"type\":\"long\",\"logicalType\":\"date\"}", "long")]
    [Arguments("{\"type\":\"long\",\"logicalType\":\"time-millis\"}", "long")]
    [Arguments("{\"type\":\"int\",\"logicalType\":\"time-micros\"}", "int")]
    [Arguments("{\"type\":\"int\",\"logicalType\":\"timestamp-millis\"}", "int")]
    [Arguments("{\"type\":\"int\",\"logicalType\":\"local-timestamp-micros\"}", "int")]
    [Arguments("{\"type\":\"int\",\"logicalType\":\"uuid\"}", "int")]
    [Arguments("{\"type\":\"bytes\",\"logicalType\":\"duration\"}", "bytes")]
    [Arguments("{\"type\":\"int\",\"logicalType\":\"decimal\",\"precision\":2}", "int")]
    [Arguments("{\"type\":\"fixed\",\"name\":\"Small\",\"size\":1,\"logicalType\":\"decimal\",\"precision\":3}", "bytes")]
    public async Task InvalidAnnotationFallsBack(string type, string physical)
    {
        object value = physical switch
        {
            "bytes" => Payload,
            "long" => (long)Seven,
            _ => Seven,
        };
        await CheckAsync(type, value);
    }

    /// <summary>Checks logical decoding of an independently physical encoding and physical decoding of logical writes.</summary>
    /// <param name="type">Annotated field schema.</param>
    /// <param name="value">Expected physical CLR value.</param>
    /// <returns>Assertion completion.</returns>
    private static async Task CheckAsync(string type, object value)
    {
        var schema = $"{{\"type\":\"record\",\"name\":\"Row\",\"fields\":[{{\"name\":\"value\",\"type\":{type}}}]}}";
        await using var physical = new MemoryStream();
        await AvroFile.WriteAsync(physical, schema, Rows(value), false, BlockSize, CancellationToken.None);
        physical.Position = 0;
        var decoded = await AvroFile.ReadLogicalAsync(physical, CancellationToken.None).SingleAsync();
        await EqualAsync(decoded[ValueField], value);
        await using var logical = new MemoryStream();
        await AvroFile.WriteLogicalAsync(logical, schema, Rows(value), AvroCodec.None, BlockSize, CancellationToken.None);
        logical.Position = 0;
        var raw = await AvroFile.ReadAsync(logical, CancellationToken.None).SingleAsync();
        await EqualAsync(raw[ValueField], value);
    }

    /// <summary>Compares physical scalar or byte payload values.</summary>
    /// <param name="actual">Decoded payload.</param>
    /// <param name="expected">Original payload.</param>
    /// <returns>Assertion completion.</returns>
    private static async Task EqualAsync(object? actual, object expected)
    {
        if (expected is byte[] bytes)
        {
            await Assert.That(actual).IsTypeOf<byte[]>();
            await Assert.That(Convert.ToHexString((byte[])actual!)).IsEqualTo(Convert.ToHexString(bytes));
        }
        else
        {
            await Assert.That(actual).IsEqualTo(expected);
        }
    }

    /// <summary>Produces one physical value.</summary>
    /// <param name="value">Physical record value.</param>
    /// <returns>The single record.</returns>
    private static async IAsyncEnumerable<IReadOnlyDictionary<string, object?>> Rows(object value)
    {
        await Task.CompletedTask;
        yield return new Dictionary<string, object?> { [ValueField] = value };
    }
}
