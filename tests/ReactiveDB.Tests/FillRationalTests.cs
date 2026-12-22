// Copyright (c) 2019-2026 Chris Pulman and contributors. All rights reserved.
// Chris Pulman and contributors licenses this file to you under the MIT license.
// See the LICENSE file in the project root for full license information.

using System.Numerics;

namespace ReactiveDB.Tests;

/// <summary>Verifies exact rational interpolation of wide integer values.</summary>
public sealed class FillRationalTests
{
    /// <summary>Checks midpoint rounding of the final value for both signs and parities.</summary>
    /// <returns>Completion.</returns>
    [Test]
    public async Task MidpointsRoundToEven()
    {
        const decimal midpoint = 0.5M;
        const decimal left = 0M;
        const decimal right = 1M;
        const int two = 2;
        const int three = 3;
        (int A, int B, int Expected)[] cases =
        [
            (0, 1, 0),
            (1, two, two),
            (two, three, two),
            (0, -1, 0),
            (-1, -two, -two),
            (-two, -three, -two),
        ];

        foreach (var (a, b, expected) in cases)
        {
            await Assert.That(SqlFillWide.Interpolate(a, b, midpoint, left, right)).IsEqualTo(new(expected));
        }
    }

    /// <summary>Checks scale alignment and values beyond decimal's integer range.</summary>
    /// <returns>Completion.</returns>
    [Test]
    public async Task ScaledCoordinatesAndWideValues()
    {
        const decimal half = 0.5M;
        const decimal tiny = 0.0000000000000000000000000001M;
        const decimal twiceTiny = 0.0000000000000000000000000002M;
        const decimal quarter = 0.25M;
        const decimal scaledLeft = 0.00M;
        const decimal scaledRight = 1.000M;
        const int increment = 4;
        const int radix = 10;
        const int exponent = 40;
        const int midpointIncrement = 2;
        var wide = BigInteger.Pow(radix, exponent);

        await Assert.That(SqlFillWide.Interpolate(wide, wide + increment, tiny, 0M, twiceTiny)).IsEqualTo(wide + midpointIncrement);
        await Assert.That(SqlFillWide.Interpolate(-wide, -wide - increment, quarter, scaledLeft, scaledRight)).IsEqualTo(-wide - 1);
        await Assert.That(SqlFillWide.Interpolate(wide + 1, wide + midpointIncrement, half, 0M, 1M)).IsEqualTo(wide + midpointIncrement);
    }

    /// <summary>Checks extreme decimal coordinates and extrapolation on both sides.</summary>
    /// <returns>Completion.</returns>
    [Test]
    public async Task ExtremeCoordinatesAndExtrapolation()
    {
        const int distance = 10;
        const int halfDistance = 5;
        const int twiceDistance = 20;
        const decimal before = -0.5M;
        const decimal after = 1.5M;
        const decimal left = 0M;
        const decimal right = 1M;
        const int afterResult = 15;
        const decimal thirdDenominator = 3M;
        const int roundedThird = 3;
        const int roundedTwoThirds = 7;

        await Assert.That(SqlFillWide.Interpolate(0, distance, 0M, decimal.MinValue, decimal.MaxValue)).IsEqualTo(new(halfDistance));
        await Assert.That(SqlFillWide.Interpolate(0, distance, decimal.MaxValue, decimal.MinValue, 0M)).IsEqualTo(new(twiceDistance));
        await Assert.That(SqlFillWide.Interpolate(0, distance, before, left, right)).IsEqualTo(new(-halfDistance));
        await Assert.That(SqlFillWide.Interpolate(0, distance, after, left, right)).IsEqualTo(new(afterResult));
        await Assert.That(SqlFillWide.Interpolate(0, distance, right, left, thirdDenominator)).IsEqualTo(new(roundedThird));
        await Assert.That(SqlFillWide.Interpolate(0, -distance, right, thirdDenominator, left)).IsEqualTo(new(-roundedTwoThirds));
    }
}
