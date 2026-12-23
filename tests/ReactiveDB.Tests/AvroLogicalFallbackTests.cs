// Copyright (c) 2019-2026 Chris Pulman and contributors. All rights reserved.
// Chris Pulman and contributors licenses this file to you under the MIT license.
// See the LICENSE file in the project root for full license information.

namespace ReactiveDB.Tests;

/// <summary>Checks physical fallback for ignored Avro logical annotations during resolution.</summary>
public sealed class AvroLogicalFallbackTests
{
    /// <summary>Primitive integer schema.</summary>
    private const string Integer = "\"int\"";

    /// <summary>Primitive long schema.</summary>
    private const string Long = "\"long\"";

    /// <summary>Unknown annotation on an integer.</summary>
    private const string UnknownInt = "{\"type\":\"int\",\"logicalType\":\"future-type\"}";

    /// <summary>Date annotation with an incompatible physical type.</summary>
    private const string InvalidDate = "{\"type\":\"long\",\"logicalType\":\"date\"}";

    /// <summary>Valid physical date annotation.</summary>
    private const string Date = "{\"type\":\"int\",\"logicalType\":\"date\"}";

    /// <summary>Valid byte-backed decimal annotation.</summary>
    private const string Decimal = "{\"type\":\"bytes\",\"logicalType\":\"decimal\",\"precision\":2,\"scale\":1}";

    /// <summary>Invalid byte-backed decimal annotation.</summary>
    private const string InvalidDecimal = "{\"type\":\"bytes\",\"logicalType\":\"decimal\",\"precision\":0}";

    /// <summary>Primitive byte schema.</summary>
    private const string Bytes = "\"bytes\"";

    /// <summary>Byte payload containing both ordinary and high-bit values.</summary>
    private static readonly byte[] Payload = [1, 255];

    /// <summary>Ignores unknown and invalid annotations while retaining physical promotions.</summary>
    /// <param name="writer">Writer field schema.</param>
    /// <param name="reader">Reader field schema.</param>
    /// <param name="expected">Expected resolved CLR value.</param>
    /// <returns>Test completion.</returns>
    [Test]
    [Arguments(UnknownInt, Integer, 7)]
    [Arguments(UnknownInt, Long, 7L)]
    [Arguments(Date, Integer, 7)]
    [Arguments(Date, Long, 7L)]
    [Arguments(Integer, InvalidDate, 7L)]
    [Arguments(UnknownInt, InvalidDate, 7L)]
    [Arguments(Integer, "{\"type\":\"int\",\"logicalType\":42}", 7)]
    [Arguments(Integer, "{\"type\":\"int\",\"logicalType\":\"time-micros\"}", 7)]
    public async Task IgnoredAnnotations_ResolvePhysicalNumbers(string writer, string reader, object expected)
    {
        const int input = 7;
        var value = await AvroLogicalResolutionFixture.ValueAsync(writer, reader, input);
        await Assert.That(value).IsEqualTo(expected);
    }

    /// <summary>Dropping writer decimal annotations and ignoring invalid reader decimals both retain the byte payload.</summary>
    /// <param name="writer">Writer field schema.</param>
    /// <param name="reader">Reader field schema.</param>
    /// <returns>Test completion.</returns>
    [Test]
    [Arguments(Decimal, Bytes)]
    [Arguments(Decimal, InvalidDecimal)]
    [Arguments(InvalidDecimal, Bytes)]
    public async Task IgnoredDecimalAnnotations_RetainPhysicalBytes(string writer, string reader)
    {
        var value = await AvroLogicalResolutionFixture.ValueAsync(writer, reader, Payload);
        await Assert.That(Convert.ToHexString((byte[])value!)).IsEqualTo("01FF");
    }

    /// <summary>Reader-only defaults for invalid or unknown annotations retain their physical numeric types.</summary>
    /// <param name="reader">Reader field schema.</param>
    /// <param name="expected">Expected physical default.</param>
    /// <returns>Test completion.</returns>
    [Test]
    [Arguments(UnknownInt, 7)]
    [Arguments(InvalidDate, 7L)]
    [Arguments("{\"type\":\"long\",\"logicalType\":\"time-millis\"}", 7L)]
    public async Task IgnoredAnnotations_DefaultToPhysicalValue(string reader, object expected)
    {
        var value = await AvroLogicalResolutionFixture.DefaultAsync(reader, "7");
        await Assert.That(value).IsEqualTo(expected);
    }

    /// <summary>Invalid decimal annotation preserves the physical byte-string default.</summary>
    /// <returns>Test completion.</returns>
    [Test]
    public async Task InvalidDecimal_DefaultsToPhysicalBytes()
    {
        var value = await AvroLogicalResolutionFixture.DefaultAsync(InvalidDecimal, "\"\\u0001\\u00ff\"");
        await Assert.That(Convert.ToHexString((byte[])value!)).IsEqualTo("01FF");
    }

    /// <summary>Dropping a valid writer UUID annotation yields the reader's raw string.</summary>
    /// <returns>Test completion.</returns>
    [Test]
    public async Task DroppedUuidAnnotation_ReturnsPhysicalString()
    {
        const string uuid = "00112233-4455-6677-8899-aabbccddeeff";
        const string writer = "{\"type\":\"string\",\"logicalType\":\"uuid\"}";
        var value = await AvroLogicalResolutionFixture.ValueAsync(writer, "\"string\"", uuid);
        await Assert.That(value).IsEqualTo(uuid);
    }
}
