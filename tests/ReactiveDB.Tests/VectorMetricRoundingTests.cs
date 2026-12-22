// Copyright (c) 2019-2026 Chris Pulman and contributors. All rights reserved.
// Chris Pulman and contributors licenses this file to you under the MIT license.
// See the LICENSE file in the project root for full license information.

namespace ReactiveDB.Tests;

/// <summary>Checks final rounding after exact cancellation of overflowing dot products.</summary>
public sealed class VectorMetricRoundingTests
{
    /// <summary>Multiplier producing an overflowing product from the maximum finite value.</summary>
    private const double OverflowMultiplier = 2D;

    /// <summary>Half of one ulp at one.</summary>
    private const double HalfUlp = 1.1102230246251565E-16;

    /// <summary>Three half-ulps at one.</summary>
    private const double ThreeHalfUlps = 3.3306690738754696E-16;

    /// <summary>Half multiplier for subnormal ties.</summary>
    private const double Half = 0.5D;

    /// <summary>One-and-a-half multiplier for subnormal ties.</summary>
    private const double OneAndHalf = 1.5D;

    /// <summary>Preserves contributions smaller than the least representable component.</summary>
    /// <returns>Verification completion.</returns>
    [Test]
    public async Task IndividualProductsUnderflow()
    {
        double[] left = [double.Epsilon, double.Epsilon, 0, 1];
        double[] right = [Half, Half, 1, 0];
        await Assert.That(SqlVector.Dot(left, right)).IsEqualTo(double.Epsilon);
        await Assert.That(SqlVector.Dot(right, left)).IsEqualTo(double.Epsilon);
    }

    /// <summary>Checks overflow when accumulated low order terms finally round the sum up.</summary>
    /// <returns>Verification completion.</returns>
    [Test]
    public async Task CompensationOverflows()
    {
        const int exponent = 969;
        var term = Math.ScaleB(1D, exponent);
        double[] left = [double.MaxValue, term, term];
        double[] right = [1, 1, 1];
        await Assert.That(double.IsPositiveInfinity(SqlVector.Dot(left, right))).IsTrue();
    }

    /// <summary>Normal rounding chooses the even significand on either side of a tie.</summary>
    /// <param name="residual">Exact residual added to one.</param>
    /// <param name="roundUp">Whether the tie rounds to the second successor of one.</param>
    /// <returns>Verification completion.</returns>
    [Test]
    [Arguments(HalfUlp, false)]
    [Arguments(ThreeHalfUlps, true)]
    public async Task CancelledOverflowRoundsNormalTiesToEven(double residual, bool roundUp)
    {
        double[] left = [double.MaxValue, -double.MaxValue, 1D, residual];
        double[] right = [OverflowMultiplier, OverflowMultiplier, 1D, 1D];
        var expected = roundUp ? Math.BitIncrement(Math.BitIncrement(1D)) : 1D;
        await Assert.That(SqlVector.Dot(left, right)).IsEqualTo(expected);
    }

    /// <summary>Subnormal ties round to even and negative underflow retains its sign.</summary>
    /// <param name="multiplier">Multiplier applied to the smallest positive subnormal.</param>
    /// <param name="negative">Whether the residual is negative.</param>
    /// <returns>Verification completion.</returns>
    [Test]
    [Arguments(Half, false)]
    [Arguments(OneAndHalf, false)]
    [Arguments(Half, true)]
    [Arguments(OneAndHalf, true)]
    public async Task CancelledOverflowRoundsSubnormalTies(double multiplier, bool negative)
    {
        double[] left = [double.MaxValue, -double.MaxValue, negative ? -double.Epsilon : double.Epsilon];
        double[] right = [OverflowMultiplier, OverflowMultiplier, multiplier];
        var magnitude = multiplier < 1D ? 0D : double.Epsilon + double.Epsilon;
        var expected = negative ? -magnitude : magnitude;
        await Assert.That(BitConverter.DoubleToInt64Bits(SqlVector.Dot(left, right))).IsEqualTo(BitConverter.DoubleToInt64Bits(expected));
    }

    /// <summary>A late NaN in either operand preserves nonfinite arithmetic semantics.</summary>
    /// <param name="leftNaN">Whether the NaN appears in the left operand.</param>
    /// <returns>Verification completion.</returns>
    [Test]
    [Arguments(false)]
    [Arguments(true)]
    public async Task LateNaNAfterOverflowCancellationIsObserved(bool leftNaN)
    {
        double[] left = [double.MaxValue, -double.MaxValue, leftNaN ? double.NaN : 1D];
        double[] right = [OverflowMultiplier, OverflowMultiplier, leftNaN ? 1D : double.NaN];
        await Assert.That(double.IsNaN(SqlVector.Dot(left, right))).IsTrue();
    }
}
