// Copyright (c) 2019-2026 Chris Pulman and contributors. All rights reserved.
// Chris Pulman and contributors licenses this file to you under the MIT license.
// See the LICENSE file in the project root for full license information.

using System.Numerics;

namespace ReactiveDB.Tests;

/// <summary>Checks decimal annotations during logical Avro schema resolution.</summary>
public sealed class AvroResolvedDecimalTests
{
    /// <summary>Decimal scale shared by the main fixtures.</summary>
    private const int Scale = 2;

    /// <summary>Bytes decimal declaration.</summary>
    private const string BytesDecimal = """{"type":"bytes","logicalType":"decimal","precision":6,"scale":2}""";

    /// <summary>Bytes decimal with different precision.</summary>
    private const string BytesPrecision = """{"type":"bytes","logicalType":"decimal","precision":7,"scale":2}""";

    /// <summary>Bytes decimal with different scale.</summary>
    private const string BytesScale = """{"type":"bytes","logicalType":"decimal","precision":6,"scale":1}""";

    /// <summary>Fixed decimal declaration.</summary>
    private const string FixedDecimal = """{"type":"fixed","name":"Money","size":4,"logicalType":"decimal","precision":6,"scale":2}""";

    /// <summary>Fixed decimal with different precision.</summary>
    private const string FixedPrecision = """{"type":"fixed","name":"Money","size":4,"logicalType":"decimal","precision":7,"scale":2}""";

    /// <summary>Fixed decimal with different scale.</summary>
    private const string FixedScale = """{"type":"fixed","name":"Money","size":4,"logicalType":"decimal","precision":6,"scale":1}""";

    /// <summary>Unannotated bytes schema.</summary>
    private const string PlainBytes = "\"bytes\"";

    /// <summary>Unannotated fixed schema.</summary>
    private const string PlainFixed = """{"type":"fixed","name":"Money","size":4}""";

    /// <summary>Compatible decimal schemas decode physical coefficients using the reader annotation.</summary>
    /// <param name="writer">Writer field schema.</param>
    /// <param name="reader">Reader field schema.</param>
    /// <param name="hex">Physical big-endian coefficient.</param>
    /// <param name="coefficient">Expected unscaled value.</param>
    /// <returns>Test completion.</returns>
    [Test]
    [Arguments(BytesDecimal, BytesDecimal, "3039", 12_345L)]
    [Arguments(BytesDecimal, BytesDecimal, "CFC7", -12_345L)]
    [Arguments(FixedDecimal, FixedDecimal, "00003039", 12_345L)]
    [Arguments(FixedDecimal, FixedDecimal, "FFFFCFC7", -12_345L)]
    [Arguments(PlainBytes, BytesDecimal, "00", 0L)]
    [Arguments(PlainFixed, FixedDecimal, "00000000", 0L)]
    public async Task CompatibleDecimal(string writer, string reader, string hex, long coefficient)
    {
        var value = await AvroLogicalResolutionFixture.ValueAsync(writer, reader, Convert.FromHexString(hex));
        await Assert.That(value).IsEqualTo((object)new AvroDecimal(new BigInteger(coefficient), Scale));
    }

    /// <summary>The writer annotation does not impose a logical type on an unannotated reader.</summary>
    /// <param name="writer">Writer field schema.</param>
    /// <param name="reader">Reader field schema.</param>
    /// <param name="hex">Physical coefficient bytes.</param>
    /// <returns>Test completion.</returns>
    [Test]
    [Arguments(BytesDecimal, PlainBytes, "3039")]
    [Arguments(FixedDecimal, PlainFixed, "FFFFCFC7")]
    public async Task UnannotatedReaderPreservesPhysicalBytes(string writer, string reader, string hex)
    {
        var bytes = Convert.FromHexString(hex);
        var result = await AvroLogicalResolutionFixture.ValueAsync(writer, reader, bytes);
        await Assert.That(result is byte[]).IsTrue();
        await Assert.That(((byte[])result!).AsSpan().SequenceEqual(bytes)).IsTrue();
    }

    /// <summary>Both annotated schemas must agree on precision and scale for bytes and fixed.</summary>
    /// <param name="writer">Writer field schema.</param>
    /// <param name="reader">Reader field schema.</param>
    /// <param name="hex">Valid writer coefficient bytes.</param>
    /// <returns>Test completion.</returns>
    [Test]
    [Arguments(BytesDecimal, BytesPrecision, "3039")]
    [Arguments(BytesPrecision, BytesDecimal, "3039")]
    [Arguments(BytesDecimal, BytesScale, "3039")]
    [Arguments(BytesScale, BytesDecimal, "3039")]
    [Arguments(FixedDecimal, FixedPrecision, "00003039")]
    [Arguments(FixedPrecision, FixedDecimal, "00003039")]
    [Arguments(FixedDecimal, FixedScale, "00003039")]
    [Arguments(FixedScale, FixedDecimal, "00003039")]
    public async Task RejectsMismatchedAnnotations(string writer, string reader, string hex) =>
        await Assert.That(async () => await AvroLogicalResolutionFixture.ValueAsync(writer, reader, Convert.FromHexString(hex)))
            .Throws<InvalidDataException>();

    /// <summary>Omitted decimal scale is equivalent to an explicit zero scale.</summary>
    /// <returns>Test completion.</returns>
    [Test]
    public async Task OmittedScaleDefaultsToZero()
    {
        const string omitted = """{"type":"bytes","logicalType":"decimal","precision":6}""";
        const string explicitZero = """{"type":"bytes","logicalType":"decimal","precision":6,"scale":0}""";
        var value = await AvroLogicalResolutionFixture.ValueAsync(omitted, explicitZero, Convert.FromHexString("01"));
        await Assert.That(value).IsEqualTo((object)new AvroDecimal(BigInteger.One, 0));
    }

    /// <summary>Reader defaults are converted from Avro JSON bytes into logical decimals.</summary>
    /// <param name="type">Reader field schema.</param>
    /// <param name="json">Encoded Avro JSON default.</param>
    /// <param name="coefficient">Expected unscaled value.</param>
    /// <returns>Test completion.</returns>
    [Test]
    [Arguments(BytesDecimal, "\"\\u0001\\u00f4\"", 500L)]
    [Arguments(BytesDecimal, "\"\\u00ff\"", -1L)]
    [Arguments(FixedDecimal, "\"\\u00ff\\u00ff\\u00ff\\u00ff\"", -1L)]
    public async Task DecimalDefaults(string type, string json, long coefficient)
    {
        var value = await AvroLogicalResolutionFixture.DefaultAsync(type, json);
        await Assert.That(value).IsEqualTo((object)new AvroDecimal(new BigInteger(coefficient), Scale));
    }

    /// <summary>Decimal defaults with missing bytes, invalid fixed width or excessive precision fail.</summary>
    /// <param name="type">Reader field schema.</param>
    /// <param name="json">Invalid Avro JSON default.</param>
    /// <returns>Test completion.</returns>
    [Test]
    [Arguments(BytesDecimal, "\"\"")]
    [Arguments(BytesDecimal, "\"\\u000f\\u0042\\u0040\"")]
    [Arguments(FixedDecimal, "\"\\u00ff\"")]
    public async Task RejectsInvalidDecimalDefaults(string type, string json) =>
        await Assert.That(async () => await AvroLogicalResolutionFixture.DefaultAsync(type, json)).Throws<InvalidDataException>();
}
