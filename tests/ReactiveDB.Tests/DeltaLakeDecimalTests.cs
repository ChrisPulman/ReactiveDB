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
    [Arguments("decimal(29,0)")]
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
