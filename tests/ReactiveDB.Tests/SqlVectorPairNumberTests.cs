// Copyright (c) 2019-2026 Chris Pulman and contributors. All rights reserved.
// Chris Pulman and contributors licenses this file to you under the MIT license.
// See the LICENSE file in the project root for full license information.

namespace ReactiveDB.Tests;

/// <summary>Checks pair comparisons against the scalar SQL numeric order.</summary>
public sealed class SqlVectorPairNumberTests
{
    /// <summary>First integer beyond which adjacent integers need not be representable as doubles.</summary>
    private const long DoubleIntegerBoundary = 9_007_199_254_740_992L;

    /// <summary>A second NaN payload distinct from the platform's canonical NaN.</summary>
    private const ulong OtherNaNBits = 0x7ff8000000000001UL;

    /// <summary>A small fractional value for decimal rounding comparisons.</summary>
    private const double Fraction = 0.1D;

    /// <summary>Exercises floating comparisons across decimal limits, nonfinite values, and rounding ties.</summary>
    /// <returns>A task representing the asynchronous test.</returns>
    [Test]
    public async Task Compare_Doubles_MatchesScalarSqlOrder()
    {
        var values = DoubleValues();
        foreach (var left in values)
        {
            foreach (var right in values)
            {
                await Assert.That(Math.Sign(SqlPairNumber.Compare(left, right)))
                    .IsEqualTo(Math.Sign(SqlComparison.Values(left, right)));
            }
        }
    }

    /// <summary>Checks integer and floating operands in both directions without losing integer precision.</summary>
    /// <returns>A task representing the asynchronous test.</returns>
    [Test]
    public async Task Compare_MixedIntegerAndDouble_MatchesScalarSqlOrder()
    {
        long[] integers =
        [
            long.MinValue, -DoubleIntegerBoundary - 1, -DoubleIntegerBoundary,
            -DoubleIntegerBoundary + 1, -1, 0, 1, DoubleIntegerBoundary - 1,
            DoubleIntegerBoundary, DoubleIntegerBoundary + 1, long.MaxValue,
        ];
        foreach (var integer in integers)
        {
            foreach (var number in DoubleValues())
            {
                await Assert.That(Math.Sign(SqlPairNumber.Compare(integer, number)))
                    .IsEqualTo(Math.Sign(SqlComparison.Values(integer, number)));
                await Assert.That(Math.Sign(SqlPairNumber.Compare(number, integer)))
                    .IsEqualTo(Math.Sign(SqlComparison.Values(number, integer)));
            }
        }
    }

    /// <summary>Builds a double domain containing neighboring values at key numeric boundaries.</summary>
    /// <returns>Floating point values to compare pairwise.</returns>
    private static double[] DoubleValues()
    {
        const double minimum = (double)decimal.MinValue;
        const double maximum = (double)decimal.MaxValue;
        const double boundary = (double)DoubleIntegerBoundary;
        return
        [
            double.NegativeInfinity, -double.MaxValue,
            double.BitDecrement(minimum), minimum, double.BitIncrement(minimum),
            -boundary, double.BitDecrement(-boundary), double.BitIncrement(-boundary),
            -1D, -Fraction, -double.Epsilon, -0D, 0D, double.Epsilon,
            Fraction, double.BitIncrement(Fraction), 1D,
            double.BitDecrement(boundary), boundary, double.BitIncrement(boundary),
            double.BitDecrement(maximum), maximum, double.BitIncrement(maximum),
            double.MaxValue, double.PositiveInfinity, double.NaN,
            BitConverter.UInt64BitsToDouble(OtherNaNBits),
        ];
    }
}
