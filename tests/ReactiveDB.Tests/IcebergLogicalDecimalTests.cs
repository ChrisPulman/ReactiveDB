// Copyright (c) 2019-2026 Chris Pulman and contributors. All rights reserved.
// Chris Pulman and contributors licenses this file to you under the MIT license.
// See the LICENSE file in the project root for full license information.

using System.Globalization;
using System.Numerics;

namespace ReactiveDB.Tests;

/// <summary>Checks equality-delete keys across logical decimal representations.</summary>
public sealed class IcebergLogicalDecimalTests
{
    /// <summary>Scale of the short representation.</summary>
    private const int ShortScale = 1;

    /// <summary>Scale of the padded representation.</summary>
    private const int PaddedScale = 3;

    /// <summary>Maximum scale of a CLR decimal.</summary>
    private const byte ClrScale = 28;

    /// <summary>Scale used for the maximum precision fixture.</summary>
    private const int WideScale = 38;

    /// <summary>Maximum 38-digit coefficient.</summary>
    private const string Widest = "99999999999999999999999999999999999999";

    /// <summary>Coefficient with all CLR decimal magnitude bits set.</summary>
    private const string ClrMaximum = "79228162514264337593543950335";

    /// <summary>Compares positive and negative values with different trailing zeros.</summary>
    /// <param name="sign">Sign of the test value.</param>
    /// <returns>Test completion.</returns>
    [Test]
    [Arguments(1)]
    [Arguments(-1)]
    public async Task DifferentDecimalRepresentationsCompareByValue(int sign)
    {
        const int shortCoefficient = 125;
        const int paddedCoefficient = 12_500;
        const decimal shortValue = 12.5M;
        const decimal paddedValue = 12.500M;
        object[] values =
        [
            sign * shortValue,
            sign * paddedValue,
            new ExactDecimal(sign * shortCoefficient, ShortScale),
            new ExactDecimal(sign * paddedCoefficient, PaddedScale),
            new AvroDecimal(sign * shortCoefficient, ShortScale),
            new AvroDecimal(sign * paddedCoefficient, PaddedScale),
            new OrcDecimal(sign * shortCoefficient, ShortScale),
            new OrcDecimal(sign * paddedCoefficient, PaddedScale),
        ];
        await AssertEquivalent(values);
    }

    /// <summary>Normalizes signed zero and zero values with different scales.</summary>
    /// <returns>Test completion.</returns>
    [Test]
    public async Task ZeroRepresentationsCompareByValue()
    {
        object[] values =
        [
            0M,
            new decimal(0, 0, 0, true, ClrScale),
            new ExactDecimal(0, 0),
            new ExactDecimal(0, WideScale),
            new AvroDecimal(BigInteger.Zero, ShortScale),
            new AvroDecimal(BigInteger.Zero, WideScale),
            new OrcDecimal(BigInteger.Zero, PaddedScale),
            new OrcDecimal(BigInteger.Zero, WideScale),
        ];
        await AssertEquivalent(values);
    }

    /// <summary>Preserves all 38 digits and distinguishes adjacent coefficients.</summary>
    /// <param name="sign">Sign of the test value.</param>
    /// <returns>Test completion.</returns>
    [Test]
    [Arguments(1)]
    [Arguments(-1)]
    public async Task WideDecimalsCompareExactly(int sign)
    {
        var coefficient = BigInteger.Parse(Widest, CultureInfo.InvariantCulture) * sign;
        var exact = new ExactDecimal((Int128)coefficient, WideScale);
        object[] values = [exact, new AvroDecimal(coefficient, WideScale), new OrcDecimal(coefficient, WideScale)];
        await AssertEquivalent(values);

        var neighbor = coefficient - sign;
        object[] neighbors = [new ExactDecimal((Int128)neighbor, WideScale), new AvroDecimal(neighbor, WideScale), new OrcDecimal(neighbor, WideScale)];
        await AssertDistinct(values, neighbors);
    }

    /// <summary>Preserves the high magnitude words of a scale-28 CLR decimal.</summary>
    /// <param name="sign">Sign of the test value.</param>
    /// <returns>Test completion.</returns>
    [Test]
    [Arguments(1)]
    [Arguments(-1)]
    public async Task ClrDecimalHighWordsCompareExactly(int sign)
    {
        const decimal clrValue = 7.9228162514264337593543950335M;
        var coefficient = BigInteger.Parse(ClrMaximum, CultureInfo.InvariantCulture) * sign;
        object[] values =
        [
            sign * clrValue,
            new ExactDecimal((Int128)coefficient, ClrScale),
            new AvroDecimal(coefficient, ClrScale),
            new OrcDecimal(coefficient, ClrScale),
        ];
        await AssertEquivalent(values);

        var neighbor = coefficient - sign;
        object[] neighbors = [new ExactDecimal((Int128)neighbor, ClrScale), new AvroDecimal(neighbor, ClrScale), new OrcDecimal(neighbor, ClrScale)];
        await AssertDistinct(values, neighbors);
    }

    /// <summary>Checks every pair for symmetric equality, matching hashes and set lookup.</summary>
    /// <param name="values">Representations of one numeric value.</param>
    /// <returns>Test completion.</returns>
    private static async Task AssertEquivalent(object[] values)
    {
        foreach (var leftValue in values)
        {
            var left = new IcebergEqualityKey([leftValue]);
            var set = new HashSet<IcebergEqualityKey> { left };
            foreach (var rightValue in values)
            {
                var right = new IcebergEqualityKey([rightValue]);
                await Assert.That(left.Equals(right)).IsTrue();
                await Assert.That(right.Equals(left)).IsTrue();
                await Assert.That(left.GetHashCode()).IsEqualTo(right.GetHashCode());
                await Assert.That(set.Contains(right)).IsTrue();
            }
        }
    }

    /// <summary>Checks that adjacent values differ in both directions across representations.</summary>
    /// <param name="values">Representations of the first value.</param>
    /// <param name="neighbors">Representations of the neighboring value.</param>
    /// <returns>Test completion.</returns>
    private static async Task AssertDistinct(object[] values, object[] neighbors)
    {
        foreach (var value in values)
        {
            var left = new IcebergEqualityKey([value]);
            foreach (var neighbor in neighbors)
            {
                var right = new IcebergEqualityKey([neighbor]);
                await Assert.That(left.Equals(right)).IsFalse();
                await Assert.That(right.Equals(left)).IsFalse();
            }
        }
    }
}
