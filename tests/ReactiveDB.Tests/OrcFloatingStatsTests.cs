// Copyright (c) 2019-2026 Chris Pulman and contributors. All rights reserved.
// Chris Pulman and contributors licenses this file to you under the MIT license.
// See the LICENSE file in the project root for full license information.

namespace ReactiveDB.Tests;

/// <summary>Checks floating-point ORC column statistics and protobuf wire validation.</summary>
public sealed class OrcFloatingStatsTests
{
    /// <summary>Column statistics floating-point message field.</summary>
    private const int FloatingField = 3;

    /// <summary>Minimum field in the floating-point message.</summary>
    private const int MinimumField = 1;

    /// <summary>Maximum field in the floating-point message.</summary>
    private const int MaximumField = 2;

    /// <summary>Sum field in the floating-point message.</summary>
    private const int SumField = 3;

    /// <summary>Finite test value for each optional statistic.</summary>
    private const double Sample = 3.25;

    /// <summary>Reads each optional fixed64 field without inventing the missing values.</summary>
    /// <param name="field">Floating-point statistic field number.</param>
    /// <returns>Test completion.</returns>
    [Test]
    [Arguments(MinimumField)]
    [Arguments(MaximumField)]
    [Arguments(SumField)]
    public async Task PartialStatistics(int field)
    {
        var payload = OrcMetadataFixture.Double(field, Sample);
        var metadata = OrcMetadataFixture.Read(stats: OrcMetadataFixture.Blob(FloatingField, payload));
        var statistics = metadata.Statistics[0].FloatingPoint;
        await Assert.That(statistics).IsNotNull();
        await Assert.That(statistics!.Minimum).IsEqualTo(field == MinimumField ? Sample : (double?)null);
        await Assert.That(statistics.Maximum).IsEqualTo(field == MaximumField ? Sample : (double?)null);
        await Assert.That(statistics.Sum).IsEqualTo(field == SumField ? Sample : (double?)null);
    }

    /// <summary>Preserves infinities, NaN and the sign of a negative-zero fixed64 value.</summary>
    /// <returns>Test completion.</returns>
    [Test]
    public async Task SpecialValuesPreserveBits()
    {
        var negativeZero = BitConverter.Int64BitsToDouble(long.MinValue);
        byte[] payload =
        [
            .. OrcMetadataFixture.Double(MinimumField, double.NegativeInfinity),
            .. OrcMetadataFixture.Double(MaximumField, double.PositiveInfinity),
            .. OrcMetadataFixture.Double(SumField, double.NaN),
        ];
        var metadata = OrcMetadataFixture.Read(stats: OrcMetadataFixture.Blob(FloatingField, payload));
        var statistics = metadata.Statistics[0].FloatingPoint!;
        await Assert.That(statistics.Minimum).IsEqualTo(double.NegativeInfinity);
        await Assert.That(statistics.Maximum).IsEqualTo(double.PositiveInfinity);
        await Assert.That(statistics.Sum.HasValue && double.IsNaN(statistics.Sum.Value)).IsTrue();

        var zero = OrcMetadataFixture.Read(stats: OrcMetadataFixture.Blob(FloatingField, OrcMetadataFixture.Double(SumField, negativeZero)));
        var sum = zero.Statistics[0].FloatingPoint!.Sum;
        await Assert.That(sum.HasValue).IsTrue();
        await Assert.That(BitConverter.DoubleToInt64Bits(sum.GetValueOrDefault())).IsEqualTo(long.MinValue);
    }

    /// <summary>Distinguishes an absent floating message from one with no optional fields.</summary>
    /// <returns>Test completion.</returns>
    [Test]
    public async Task AbsentAndEmptyMessage()
    {
        var missing = OrcMetadataFixture.Read(stats: []);
        await Assert.That(missing.Statistics[0].FloatingPoint).IsNull();
        var empty = OrcMetadataFixture.Read(stats: OrcMetadataFixture.Blob(FloatingField, []));
        var statistics = empty.Statistics[0].FloatingPoint;
        await Assert.That(statistics).IsNotNull();
        await Assert.That(statistics!.Minimum).IsNull();
        await Assert.That(statistics.Maximum).IsNull();
        await Assert.That(statistics.Sum).IsNull();
    }

    /// <summary>Rejects a length-delimited or varint wire type for fixed64 statistics.</summary>
    /// <param name="field">Floating-point statistic field number.</param>
    /// <param name="blob">Whether to encode a blob rather than a varint.</param>
    /// <returns>Test completion.</returns>
    [Test]
    [Arguments(MinimumField, false)]
    [Arguments(MinimumField, true)]
    [Arguments(MaximumField, false)]
    [Arguments(MaximumField, true)]
    [Arguments(SumField, false)]
    [Arguments(SumField, true)]
    public async Task WrongWireTypeIsRejected(int field, bool blob)
    {
        var payload = blob ? OrcMetadataFixture.Blob(field, [0, 0, 0, 0]) : OrcMetadataFixture.Int(field, 0);
        var stats = OrcMetadataFixture.Blob(FloatingField, payload);
        await Assert.That(() => OrcMetadataFixture.Read(stats: stats)).Throws<FormatException>();
    }

    /// <summary>Rejects a varint in place of the floating-point statistics message.</summary>
    /// <returns>Test completion.</returns>
    [Test]
    public async Task WrongMessageWireTypeIsRejected()
    {
        var stats = OrcMetadataFixture.Int(FloatingField, 0);
        await Assert.That(() => OrcMetadataFixture.Read(stats: stats)).Throws<FormatException>();
    }
}
