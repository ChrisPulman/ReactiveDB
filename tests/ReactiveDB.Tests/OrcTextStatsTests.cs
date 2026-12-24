// Copyright (c) 2019-2026 Chris Pulman and contributors. All rights reserved.
// Chris Pulman and contributors licenses this file to you under the MIT license.
// See the LICENSE file in the project root for full license information.

using static ReactiveDB.Tests.OrcMetadataFixture;

namespace ReactiveDB.Tests;

/// <summary>Checks independent string and exact decimal statistics metadata.</summary>
public sealed class OrcTextStatsTests
{
    /// <summary>String statistics field identifier.</summary>
    private const int StringStats = 4;

    /// <summary>Decimal statistics field identifier.</summary>
    private const int DecimalStats = 6;

    /// <summary>Maximum field identifier.</summary>
    private const int Maximum = 2;

    /// <summary>Sum field identifier.</summary>
    private const int Sum = 3;

    /// <summary>Upper bound field identifier.</summary>
    private const int UpperBound = 5;

    /// <summary>UTF-8 endpoints and conservative bounds are preserved independently of one another.</summary>
    /// <returns>Test completion.</returns>
    [Test]
    public async Task StringStatisticsPreserveUtf8AndByteSumAsync()
    {
        const string minimum = "café";
        const string maximum = "雪😀";
        const long byteSum = 123_456_789;
        byte[] text =
        [
            .. Text(1, minimum),
            .. Text(Maximum, maximum),
            .. Signed(Sum, byteSum),
            .. Text(StringStats, "a"),
            .. Text(UpperBound, "龥"),
        ];
        var metadata = Read(stats: Blob(StringStats, text));
        var value = metadata.Statistics[0].Text!;
        await Assert.That(value.Minimum).IsEqualTo(minimum);
        await Assert.That(value.Maximum).IsEqualTo(maximum);
        await Assert.That(value.Sum).IsEqualTo(byteSum);
        await Assert.That(value.LowerBound).IsEqualTo("a");
        await Assert.That(value.UpperBound).IsEqualTo("龥");
    }

    /// <summary>Missing nested fields remain nullable and bounds do not masquerade as exact endpoints.</summary>
    /// <returns>Test completion.</returns>
    [Test]
    public async Task MissingStringAndDecimalMembersRemainNullAsync()
    {
        var metadata = Read(stats: [.. Blob(StringStats, Text(StringStats, "lower")), .. Blob(DecimalStats, [])]);
        var text = metadata.Statistics[0].Text!;
        await Assert.That(text.Minimum).IsNull();
        await Assert.That(text.Maximum).IsNull();
        await Assert.That(text.Sum).IsNull();
        await Assert.That(text.UpperBound).IsNull();
        await Assert.That(text.LowerBound).IsEqualTo("lower");
        var number = metadata.Statistics[0].Decimal!;
        await Assert.That(number.Minimum).IsNull();
        await Assert.That(number.Maximum).IsNull();
        await Assert.That(number.Sum).IsNull();
    }

    /// <summary>Decimal endpoints and sums retain exact text beyond double and ordinary decimal precision.</summary>
    /// <returns>Test completion.</returns>
    [Test]
    public async Task DecimalStatisticsRemainExactStringsAsync()
    {
        const string minimum = "-12345678901234567890123456789012345678.01";
        const string maximum = "12345678901234567890123456789012345678.02";
        const string sum = "0.010000000000000000000000000000000001";
        byte[] number = [.. Text(1, minimum), .. Text(Maximum, maximum), .. Text(Sum, sum)];
        var value = Read(stats: Blob(DecimalStats, number)).Statistics[0].Decimal!;
        await Assert.That(value.Minimum).IsEqualTo(minimum);
        await Assert.That(value.Maximum).IsEqualTo(maximum);
        await Assert.That(value.Sum).IsEqualTo(sum);
    }

    /// <summary>Wrong nested wire types are rejected instead of silently dropping supplied statistics.</summary>
    /// <param name="decimalField">Whether the nested structure is decimal statistics.</param>
    /// <returns>Test completion.</returns>
    [Test]
    [Arguments(false)]
    [Arguments(true)]
    public async Task WrongStringWireTypeIsRejectedAsync(bool decimalField)
    {
        var field = decimalField ? DecimalStats : StringStats;
        var malformed = Blob(field, Int(1, 1));
        await Assert.That(() => Read(stats: malformed)).Throws<FormatException>();
    }
}
