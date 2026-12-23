// Copyright (c) 2019-2026 Chris Pulman and contributors. All rights reserved.
// Chris Pulman and contributors licenses this file to you under the MIT license.
// See the LICENSE file in the project root for full license information.

namespace ReactiveDB.Tests;

/// <summary>Checks signed integer and binary-size statistics from independently encoded metadata fields.</summary>
public sealed class OrcIntegerStatsTests
{
    /// <summary>Integer statistics nested-message field.</summary>
    private const int IntegerField = 2;

    /// <summary>Binary statistics nested-message field.</summary>
    private const int BinaryField = 8;

    /// <summary>Maximum statistic field.</summary>
    private const int MaximumField = 2;

    /// <summary>Sum statistic field.</summary>
    private const int SumField = 3;

    /// <summary>Preserves full signed long extrema and zigzag sums without narrowing.</summary>
    /// <returns>Test completion.</returns>
    [Test]
    public async Task IntegerExtremaAndSumAreSigned()
    {
        byte[] integer =
        [
            .. OrcMetadataFixture.Signed(1, long.MinValue),
            .. OrcMetadataFixture.Signed(MaximumField, long.MaxValue),
            .. OrcMetadataFixture.Signed(SumField, -1),
        ];
        var metadata = OrcMetadataFixture.Read(stats: OrcMetadataFixture.Blob(IntegerField, integer));
        var range = metadata.Statistics[0].Integer!;
        await Assert.That(range.Minimum).IsEqualTo((long?)long.MinValue);
        await Assert.That(range.Maximum).IsEqualTo((long?)long.MaxValue);
        await Assert.That(range.Sum).IsEqualTo((long?)-1);
    }

    /// <summary>Individual integer statistics remain independent when neighboring fields are absent.</summary>
    /// <param name="field">Present nested statistic field.</param>
    /// <returns>Test completion.</returns>
    [Test]
    [Arguments(1)]
    [Arguments(MaximumField)]
    [Arguments(SumField)]
    public async Task PartialIntegerStatisticsPreserveMissingValues(int field)
    {
        const long value = -7;
        var metadata = OrcMetadataFixture.Read(stats: OrcMetadataFixture.Blob(IntegerField, OrcMetadataFixture.Signed(field, value)));
        var range = metadata.Statistics[0].Integer!;
        await Assert.That(range.Minimum).IsEqualTo(field == 1 ? value : (long?)null);
        await Assert.That(range.Maximum).IsEqualTo(field == MaximumField ? value : (long?)null);
        await Assert.That(range.Sum).IsEqualTo(field == SumField ? value : (long?)null);
    }

    /// <summary>Binary length sums use signed zigzag decoding rather than unsigned varint interpretation.</summary>
    /// <param name="value">Signed wire value.</param>
    /// <returns>Test completion.</returns>
    [Test]
    [Arguments(long.MinValue)]
    [Arguments(-1L)]
    [Arguments(0L)]
    [Arguments(long.MaxValue)]
    public async Task BinarySumUsesNestedFieldOne(long value)
    {
        var metadata = OrcMetadataFixture.Read(stats: OrcMetadataFixture.Blob(BinaryField, OrcMetadataFixture.Signed(1, value)));
        await Assert.That(metadata.Statistics[0].BinarySum).IsEqualTo((long?)value);
    }

    /// <summary>Empty and absent statistics preserve nullable metadata.</summary>
    /// <returns>Test completion.</returns>
    [Test]
    public async Task MissingIntegerAndBinaryValuesRemainNull()
    {
        var absent = OrcMetadataFixture.Read(stats: []);
        await Assert.That(absent.Statistics[0].Integer).IsNull();
        await Assert.That(absent.Statistics[0].BinarySum).IsNull();
        byte[] fields = [.. OrcMetadataFixture.Blob(IntegerField, []), .. OrcMetadataFixture.Blob(BinaryField, [])];
        var empty = OrcMetadataFixture.Read(stats: fields).Statistics[0];
        await Assert.That(empty.Integer).IsNotNull();
        await Assert.That(empty.Integer!.Minimum).IsNull();
        await Assert.That(empty.Integer.Maximum).IsNull();
        await Assert.That(empty.Integer.Sum).IsNull();
        await Assert.That(empty.BinarySum).IsNull();
    }

    /// <summary>Rejects a length-delimited value where nested signed-varint statistics are required.</summary>
    /// <param name="field">Statistics container field.</param>
    /// <returns>Test completion.</returns>
    [Test]
    [Arguments(IntegerField)]
    [Arguments(BinaryField)]
    public async Task WrongNestedWireTypeIsRejected(int field)
    {
        var stats = OrcMetadataFixture.Blob(field, OrcMetadataFixture.Blob(1, []));
        await Assert.That(() => OrcMetadataFixture.Read(stats: stats)).Throws<FormatException>();
    }
}
