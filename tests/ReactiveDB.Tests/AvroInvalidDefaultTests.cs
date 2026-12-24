// Copyright (c) 2019-2026 Chris Pulman and contributors. All rights reserved.
// Chris Pulman and contributors licenses this file to you under the MIT license.
// See the LICENSE file in the project root for full license information.

namespace ReactiveDB.Tests;

/// <summary>Checks reader defaults are valid for their declared Avro schema.</summary>
public sealed class AvroInvalidDefaultTests
{
    /// <summary>Writer record has no field corresponding to the reader default.</summary>
    private const string Writer = """{"type":"record","name":"Data","fields":[]}""";

    /// <summary>Two-byte fixed field schema.</summary>
    private const string Fixed = """{"type":"fixed","name":"F","size":2}""";

    /// <summary>Enum field schema with two valid symbols.</summary>
    private const string Enum = """{"type":"enum","name":"E","symbols":["A","B"]}""";

    /// <summary>Reader field name.</summary>
    private const string Field = "extra";

    /// <summary>Rejects values of the wrong JSON kind and numeric values outside the target range.</summary>
    /// <param name="type">Raw JSON Avro type.</param>
    /// <param name="value">Raw JSON field default.</param>
    /// <returns>Test completion.</returns>
    [Test]
    [Arguments("\"null\"", "false")]
    [Arguments("\"boolean\"", "0")]
    [Arguments("\"boolean\"", "\"true\"")]
    [Arguments("\"int\"", "true")]
    [Arguments("\"int\"", "1.5")]
    [Arguments("\"int\"", "2147483648")]
    [Arguments("\"int\"", "-2147483649")]
    [Arguments("\"long\"", "9223372036854775808")]
    [Arguments("\"long\"", "-9223372036854775809")]
    [Arguments("\"long\"", "\"1\"")]
    [Arguments("\"float\"", "\"1.5\"")]
    [Arguments("\"double\"", "false")]
    [Arguments("\"float\"", "1e80")]
    [Arguments("\"double\"", "1e900")]
    [Arguments("\"string\"", "\"\\uD800\"")]
    [Arguments("\"string\"", "null")]
    [Arguments("\"string\"", "42")]
    [Arguments("\"bytes\"", "\"\\u0100\"")]
    [Arguments("\"bytes\"", "\"😀\"")]
    [Arguments("\"bytes\"", "42")]
    [Arguments(Fixed, "\"a\"")]
    [Arguments(Fixed, "\"abc\"")]
    [Arguments(Fixed, "\"a\\u0100\"")]
    [Arguments(Fixed, "false")]
    [Arguments(Enum, "\"C\"")]
    [Arguments(Enum, "0")]
    public async Task RejectsInvalidDefault(string type, string value)
    {
        var reader = Reader(type, value);
        await Assert.That(async () => await AvroResolutionFixture.ResolveAsync(Writer, reader, new Dictionary<string, object?>()))
            .Throws<InvalidDataException>();
    }

    /// <summary>Accepts valid reader-only scalar and enum defaults.</summary>
    /// <param name="type">Raw JSON Avro type.</param>
    /// <param name="value">Raw JSON field default.</param>
    /// <param name="expected">Expected resolved value.</param>
    /// <returns>Test completion.</returns>
    [Test]
    [Arguments("\"int\"", "42", 42)]
    [Arguments("\"boolean\"", "true", true)]
    [Arguments("\"string\"", "\"text\"", "text")]
    [Arguments(Enum, "\"B\"", "B")]
    public async Task AcceptsValidDefault(string type, string value, object expected)
    {
        var row = await AvroResolutionFixture.ResolveAsync(Writer, Reader(type, value), new Dictionary<string, object?>());
        await Assert.That(row[Field]).IsEqualTo(expected);
    }

    /// <summary>Maps JSON code points through 255 to individual fixed bytes.</summary>
    /// <returns>Test completion.</returns>
    [Test]
    public async Task FixedDefaultUsesByteCodePoints()
    {
        var row = await AvroResolutionFixture.ResolveAsync(Writer, Reader(Fixed, "\"\\u0000\\u00ff\""), new Dictionary<string, object?>());
        await Assert.That(Convert.ToHexString((byte[])row[Field]!)).IsEqualTo("00FF");
    }

    /// <summary>Builds a reader record containing one field with the supplied default.</summary>
    /// <param name="type">Raw JSON type.</param>
    /// <param name="value">Raw JSON default.</param>
    /// <returns>Reader schema.</returns>
    private static string Reader(string type, string value) =>
        $"{{\"type\":\"record\",\"name\":\"Data\",\"fields\":[{{\"name\":\"extra\",\"type\":{type},\"default\":{value}}}]}}";
}
