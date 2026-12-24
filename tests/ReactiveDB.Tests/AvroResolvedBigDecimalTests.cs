// Copyright (c) 2019-2026 Chris Pulman and contributors. All rights reserved.
// Chris Pulman and contributors licenses this file to you under the MIT license.
// See the LICENSE file in the project root for full license information.

using System.Numerics;

namespace ReactiveDB.Tests;

/// <summary>Checks reader-side resolution of variable-scale Avro big-decimal values.</summary>
public sealed class AvroResolvedBigDecimalTests
{
    /// <summary>Physical bytes schema.</summary>
    private const string BytesType = "\"bytes\"";

    /// <summary>Reader big-decimal logical schema.</summary>
    private const string BigDecimalType = """{"type":"bytes","logicalType":"big-decimal"}""";

    /// <summary>Writer decimal annotation, ignored by a big-decimal reader.</summary>
    private const string DecimalType = """{"type":"bytes","logicalType":"decimal","precision":5,"scale":2}""";

    /// <summary>Applies the reader annotation to physical bytes regardless of writer annotation.</summary>
    /// <param name="hex">Physical big-decimal payload.</param>
    /// <param name="unscaled">Expected signed unscaled integer.</param>
    /// <param name="scale">Expected variable scale.</param>
    /// <param name="annotated">Whether the writer has a big-decimal annotation.</param>
    /// <returns>Test completion.</returns>
    [Test]
    [Arguments("04008004", 128, 2, false)]
    [Arguments("04FF7F03", -129, -2, false)]
    [Arguments("020000", 0, 0, false)]
    [Arguments("02018001", 1, 64, true)]
    [Arguments("02FF8101", -1, -65, true)]
    public async Task ResolvesVariableScale(string hex, int unscaled, int scale, bool annotated)
    {
        var value = await AvroLogicalResolutionFixture.ValueAsync(annotated ? BigDecimalType : BytesType, BigDecimalType, Convert.FromHexString(hex));
        await Assert.That(value).IsEqualTo(new AvroDecimal(new BigInteger(unscaled), scale));
    }

    /// <summary>Does not interpret the writer's different logical annotation during resolution.</summary>
    /// <returns>Test completion.</returns>
    [Test]
    public async Task ReaderLogicalTypeOverridesWriterAnnotation()
    {
        const int unscaled = 128;
        const int scale = 2;
        var value = await AvroLogicalResolutionFixture.ValueAsync(DecimalType, BigDecimalType, Convert.FromHexString("04008004"));
        await Assert.That(value).IsEqualTo(new AvroDecimal(new BigInteger(unscaled), scale));
    }

    /// <summary>Applies the logical reader conversion to absent-field byte defaults.</summary>
    /// <param name="json">JSON string containing encoded default bytes.</param>
    /// <param name="unscaled">Expected signed unscaled integer.</param>
    /// <param name="scale">Expected scale.</param>
    /// <returns>Test completion.</returns>
    [Test]
    [Arguments("\"\\u0004\\u0000\\u0080\\u0004\"", 128, 2)]
    [Arguments("\"\\u0004\\u00ff\\u007f\\u0003\"", -129, -2)]
    [Arguments("\"\\u0002\\u0000\\u0000\"", 0, 0)]
    public async Task ResolvesByteDefaults(string json, int unscaled, int scale)
    {
        var value = await AvroLogicalResolutionFixture.DefaultAsync(BigDecimalType, json);
        await Assert.That(value).IsEqualTo(new AvroDecimal(new BigInteger(unscaled), scale));
    }

    /// <summary>Rejects malformed physical payloads after schema resolution.</summary>
    /// <param name="hex">Malformed bytes payload.</param>
    /// <returns>Test completion.</returns>
    [Test]
    [Arguments("")]
    [Arguments("00")]
    [Arguments("0400")]
    [Arguments("020080")]
    [Arguments("02000000")]
    public async Task RejectsMalformedPayload(string hex) =>
        await Assert.That(async () => await AvroLogicalResolutionFixture.ValueAsync(BytesType, BigDecimalType, Convert.FromHexString(hex))).Throws<InvalidDataException>();

    /// <summary>Rejects malformed default bytes when the reader logical type is applied.</summary>
    /// <param name="json">JSON string containing malformed default bytes.</param>
    /// <returns>Test completion.</returns>
    [Test]
    [Arguments("\"\"")]
    [Arguments("\"\\u0000\"")]
    [Arguments("\"\\u0002\\u0000\\u0000\\u0000\"")]
    public async Task RejectsMalformedDefaults(string json) =>
        await Assert.That(async () => await AvroLogicalResolutionFixture.DefaultAsync(BigDecimalType, json)).Throws<InvalidDataException>();
}
