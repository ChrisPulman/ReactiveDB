// Copyright (c) 2019-2026 Chris Pulman and contributors. All rights reserved.
// Chris Pulman and contributors licenses this file to you under the MIT license.
// See the LICENSE file in the project root for full license information.

namespace ReactiveDB.Tests;

/// <summary>Exercises invalid wide decimal Delta Lake partitions.</summary>
public sealed class DeltaLakeWideInvalidTests
{
    /// <summary>The fixture data file.</summary>
    private const string DataPath = "a.parquet";

    /// <summary>The fixture partition column.</summary>
    private const string PartitionColumn = "p";

    /// <summary>Rejects invalid wide decimal values without rounding or truncating.</summary>
    /// <param name="type">The declared decimal type.</param>
    /// <param name="value">The invalid partition value.</param>
    /// <returns>Assertion completion.</returns>
    [Test]
    [Arguments("decimal(29,0)", "100000000000000000000000000000")]
    [Arguments("decimal(38,0)", "100000000000000000000000000000000000000")]
    [Arguments("decimal(38,2)", "1000000000000000000000000000000000000.00")]
    [Arguments("decimal(38,2)", "1.001")]
    [Arguments("decimal(38,38)", "1")]
    [Arguments("decimal(29,0)", "1.1")]
    [Arguments("decimal(38,2)", "1e2")]
    [Arguments("decimal(38,2)", "1,23")]
    [Arguments("decimal(38,2)", " 1.23")]
    [Arguments("decimal(38,2)", "1.")]
    [Arguments("decimal(38,2)", "+")]
    public async Task GetPartitionValues_InvalidWideDecimal_ThrowsFormatException(string type, string value) =>
        await Assert.That(async () =>
        {
            var snapshot = await DeltaLakeFixture.LoadAsync(type, value);
            _ = snapshot.GetPartitionValues(DataPath)[PartitionColumn];
        }).Throws<FormatException>();

    /// <summary>Rejects unsupported decimal dimensions even when the partition is null.</summary>
    /// <param name="type">The unsupported decimal declaration.</param>
    /// <returns>Assertion completion.</returns>
    [Test]
    [Arguments("decimal(39,0)")]
    [Arguments("decimal(38,39)")]
    [Arguments("decimal(29,30)")]
    [Arguments("decimal(38,-1)")]
    public async Task LoadAsync_InvalidWideDecimalDimensions_ThrowsNotSupportedException(string type) =>
        await Assert.That(async () => await DeltaLakeFixture.LoadAsync(type, null)).Throws<NotSupportedException>();
}
