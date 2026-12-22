// Copyright (c) 2019-2026 Chris Pulman and contributors. All rights reserved.
// Chris Pulman and contributors licenses this file to you under the MIT license.
// See the LICENSE file in the project root for full license information.

using System.Globalization;

namespace ReactiveDB.Tests;

/// <summary>Exercises wide Delta Lake decimal partitions across their precision and scale ranges.</summary>
public sealed class DeltaLakeWideMatrixTests
{
    /// <summary>Fixture data path.</summary>
    private const string DataPath = "a.parquet";

    /// <summary>Fixture partition column.</summary>
    private const string PartitionColumn = "p";

    /// <summary>Largest supported decimal precision.</summary>
    private const int MaximumPrecision = 38;

    /// <summary>Checks every scale at each wide precision using the largest signed coefficient.</summary>
    /// <param name="precision">The declared decimal precision.</param>
    /// <returns>Assertion completion.</returns>
    [Test]
    [Arguments(29)]
    [Arguments(30)]
    [Arguments(31)]
    [Arguments(32)]
    [Arguments(33)]
    [Arguments(34)]
    [Arguments(35)]
    [Arguments(36)]
    [Arguments(37)]
    [Arguments(38)]
    public async Task ParsesEveryWideScale(int precision)
    {
        var digits = new string('9', precision);
        var coefficient = Int128.Parse(digits, CultureInfo.InvariantCulture);

        for (var scale = 0; scale <= precision; scale++)
        {
            var integerDigits = precision - scale;
            var value = digits;
            if (scale != 0)
            {
                value = integerDigits == 0 ? $"0.{digits}" : $"{digits[..integerDigits]}.{digits[integerDigits..]}";
            }

            var type = string.Create(CultureInfo.InvariantCulture, $"decimal({precision},{scale})");

            await AssertPartitionAsync(type, value, coefficient, scale);
            await AssertPartitionAsync(type, $"-{value}", -coefficient, scale);

            if (precision != MaximumPrecision)
            {
                continue;
            }

            // Leading and trailing zeros must not alter the extreme coefficient.
            var equivalent = scale == 0 ? $"00{value}.00" : $"00{value}00";
            await AssertPartitionAsync(type, $"+{equivalent}", coefficient, scale);
            await AssertPartitionAsync(type, $"-{equivalent}", -coefficient, scale);
        }
    }

    /// <summary>Verifies both the unscaled coefficient and declared scale.</summary>
    /// <param name="type">Declared decimal type.</param>
    /// <param name="value">Partition text.</param>
    /// <param name="coefficient">Expected signed coefficient.</param>
    /// <param name="scale">Expected scale.</param>
    /// <returns>Assertion completion.</returns>
    private static async Task AssertPartitionAsync(string type, string value, Int128 coefficient, int scale)
    {
        var snapshot = await DeltaLakeFixture.LoadAsync(type, value);
        var parsed = await Assert.That(snapshot.GetPartitionValues(DataPath)[PartitionColumn]).IsTypeOf<ExactDecimal>();
        await Assert.That(parsed.Coefficient).IsEqualTo(coefficient);
        await Assert.That(parsed.Scale).IsEqualTo(scale);
    }
}
