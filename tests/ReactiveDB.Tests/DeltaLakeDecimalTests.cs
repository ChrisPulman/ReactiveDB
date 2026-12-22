// Copyright (c) 2019-2026 Chris Pulman and contributors. All rights reserved.
// Chris Pulman and contributors licenses this file to you under the MIT license.
// See the LICENSE file in the project root for full license information.

using System.Globalization;

namespace ReactiveDB.Tests;

/// <summary>Exercises decimal Delta Lake partition declarations and values.</summary>
public sealed class DeltaLakeDecimalTests
{
    /// <summary>Fixture data path.</summary>
    private const string DataPath = "a.parquet";

    /// <summary>Scale for integral partition values.</summary>
    private const int IntegralScale = 0;

    /// <summary>Scale for hundredths.</summary>
    private const int HundredthsScale = 2;

    /// <summary>Scale for ten-thousandths.</summary>
    private const int TenThousandthsScale = 4;

    /// <summary>Maximum supported decimal scale.</summary>
    private const int MaximumScale = 38;

    /// <summary>Returns exact decimal values at supported precision and scale boundaries.</summary>
    /// <param name="type">Declared decimal type.</param>
    /// <param name="value">Partition value in invariant notation.</param>
    /// <param name="expected">Expected decimal in invariant notation.</param>
    /// <returns>Assertion completion.</returns>
    [Test]
    [Arguments("decimal(1,0)", "9", "9")]
    [Arguments("decimal(3,2)", "-1.23", "-1.23")]
    [Arguments("decimal(3,3)", "0.123", "0.123")]
    [Arguments("decimal(5,2)", "+001.2300", "1.23")]
    [Arguments("decimal(28,0)", "9999999999999999999999999999", "9999999999999999999999999999")]
    [Arguments("decimal(28,28)", "0.0000000000000000000000000001", "0.0000000000000000000000000001")]
    public async Task ParsesDecimalPartition(string type, string value, string expected)
    {
        var snapshot = await DeltaLakeFixture.LoadAsync(type, value);
        var parsed = await Assert.That(snapshot.GetPartitionValues(DataPath)["p"]).IsTypeOf<decimal>();
        await Assert.That(parsed).IsEqualTo(decimal.Parse(expected, CultureInfo.InvariantCulture));
    }

    /// <summary>Preserves the exact coefficient and declared scale of wide decimal partitions.</summary>
    /// <param name="type">Declared decimal type.</param>
    /// <param name="value">Partition value in invariant notation.</param>
    /// <param name="coefficient">Expected unscaled integer.</param>
    /// <param name="scale">Expected declared scale.</param>
    /// <returns>Assertion completion.</returns>
    [Test]
    [Arguments("decimal(38,0)", "99999999999999999999999999999999999999", "99999999999999999999999999999999999999", IntegralScale)]
    [Arguments("decimal(38,0)", "-99999999999999999999999999999999999999", "-99999999999999999999999999999999999999", IntegralScale)]
    [Arguments("decimal(38,38)", "0.00000000000000000000000000000000000001", "1", MaximumScale)]
    [Arguments("decimal(38,2)", "+0001.2300", "123", HundredthsScale)]
    [Arguments("decimal(38,4)", "1.2300", "12300", TenThousandthsScale)]
    [Arguments("decimal(29,2)", "0", "0", HundredthsScale)]
    [Arguments("decimal(29,2)", "1.2", "120", HundredthsScale)]
    [Arguments("decimal(29,0)", "1", "1", IntegralScale)]
    public async Task ParsesWideDecimalPartition(string type, string value, string coefficient, int scale)
    {
        var snapshot = await DeltaLakeFixture.LoadAsync(type, value);
        var parsed = await Assert.That(snapshot.GetPartitionValues(DataPath)["p"]).IsTypeOf<ExactDecimal>();
        await Assert.That(parsed.Coefficient).IsEqualTo(Int128.Parse(coefficient, CultureInfo.InvariantCulture));
        await Assert.That(parsed.Scale).IsEqualTo(scale);
    }

    /// <summary>Preserves null decimal partition values.</summary>
    /// <returns>Assertion completion.</returns>
    [Test]
    public async Task PreservesNullDecimalPartition()
    {
        var snapshot = await DeltaLakeFixture.LoadAsync("decimal(5,2)", null);
        await Assert.That(snapshot.GetPartitionValues(DataPath)["p"]).IsNull();
    }

    /// <summary>Rejects malformed or unsupported decimal type declarations even for null values.</summary>
    /// <param name="type">Unsupported decimal declaration.</param>
    /// <returns>Assertion completion.</returns>
    [Test]
    [Arguments("decimal")]
    [Arguments("decimal(0,0)")]
    [Arguments("decimal(39,0)")]
    [Arguments("decimal(2,3)")]
    [Arguments("decimal(2,-1)")]
    [Arguments("decimal(2)")]
    [Arguments("decimal(x,2)")]
    [Arguments("decimal(2,1)extra")]
    public async Task RejectsUnsupportedDecimalDeclaration(string type) =>
        await Assert.That(async () => await DeltaLakeFixture.LoadAsync(type, null)).Throws<NotSupportedException>();

    /// <summary>Rejects malformed or out-of-range values without rounding.</summary>
    /// <param name="type">Declared decimal type.</param>
    /// <param name="value">Invalid or unrepresentable partition value.</param>
    /// <returns>Assertion completion.</returns>
    [Test]
    [Arguments("decimal(3,2)", "12.34")]
    [Arguments("decimal(3,2)", "1.234")]
    [Arguments("decimal(3,0)", "1.1")]
    [Arguments("decimal(3,3)", "1")]
    [Arguments("decimal(28,0)", "10000000000000000000000000000")]
    [Arguments("decimal(5,2)", "1e2")]
    [Arguments("decimal(5,2)", "1,23")]
    [Arguments("decimal(5,2)", " 1.23")]
    [Arguments("decimal(5,2)", "1.")]
    [Arguments("decimal(5,2)", "+")]
    public async Task RejectsInvalidDecimalValue(string type, string value) =>
        await Assert.That(async () =>
        {
            var snapshot = await DeltaLakeFixture.LoadAsync(type, value);
            _ = snapshot.GetPartitionValues(DataPath)["p"];
        }).Throws<FormatException>();
}
