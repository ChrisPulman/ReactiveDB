// Copyright (c) 2019-2026 Chris Pulman and contributors. All rights reserved.
// Chris Pulman and contributors licenses this file to you under the MIT license.
// See the LICENSE file in the project root for full license information.

namespace ReactiveDB.Tests;

/// <summary>Verifies numeric Delta Lake partition value conversion.</summary>
public sealed class DeltaLakeNumericTests
{
    /// <summary>Parquet file represented by the fixture.</summary>
    private const string FilePath = "a.parquet";

    /// <summary>Partition column represented by the fixture.</summary>
    private const string Partition = "p";

    /// <summary>Expected floating-point partition value.</summary>
    private const float FloatValue = 1.5F;

    /// <summary>Expected double-precision partition value.</summary>
    private const double DoubleValue = -2.25D;

    /// <summary>Verifies that numeric values retain their declared CLR types and values.</summary>
    /// <param name="type">Delta partition type.</param>
    /// <param name="value">Encoded partition value.</param>
    /// <param name="expected">Expected typed value.</param>
    /// <returns>A task representing the asynchronous test.</returns>
    [Test]
    [Arguments("byte", "-128", sbyte.MinValue)]
    [Arguments("short", "-32768", short.MinValue)]
    [Arguments("integer", "-2147483648", int.MinValue)]
    [Arguments("long", "-9223372036854775808", long.MinValue)]
    [Arguments("float", "1.5", FloatValue)]
    [Arguments("double", "-2.25", DoubleValue)]
    public async Task NumericPartitionValuesPreserveTypeAndValue(string type, string value, object expected)
    {
        var snapshot = await DeltaLakeFixture.LoadAsync(type, value);
        var parsed = snapshot.GetPartitionValues(FilePath)[Partition];

        await Assert.That(parsed?.GetType()).IsEqualTo(expected.GetType());
        await Assert.That(parsed).IsEqualTo(expected);
    }

    /// <summary>Verifies that malformed and out-of-range numeric values are rejected.</summary>
    /// <param name="type">Delta partition type.</param>
    /// <param name="value">Invalid encoded partition value.</param>
    /// <returns>A task representing the asynchronous test.</returns>
    [Test]
    [Arguments("byte", "bad")]
    [Arguments("short", "bad")]
    [Arguments("integer", "bad")]
    [Arguments("long", "bad")]
    [Arguments("float", "bad")]
    [Arguments("double", "bad")]
    [Arguments("byte", "128")]
    [Arguments("short", "32768")]
    [Arguments("integer", "2147483648")]
    [Arguments("long", "9223372036854775808")]
    [Arguments("float", "1e9999")]
    [Arguments("double", "1e9999")]
    public async Task InvalidNumericPartitionValuesThrowFormatException(string type, string value) =>
        await Assert.That(async () =>
        {
            var snapshot = await DeltaLakeFixture.LoadAsync(type, value);
            _ = snapshot.GetPartitionValues(FilePath)[Partition];
        }).Throws<FormatException>();
}
