// Copyright (c) 2019-2026 Chris Pulman and contributors. All rights reserved.
// Chris Pulman and contributors licenses this file to you under the MIT license.
// See the LICENSE file in the project root for full license information.

namespace ReactiveDB.Tests;

/// <summary>Checks finite dot products when individual products or intermediate sums overflow.</summary>
public sealed class VectorMetricOverflowTests
{
    /// <summary>Finite factor whose square overflows.</summary>
    private const double Huge = 1e300;

    /// <summary>Finite residual surviving cancellation.</summary>
    private const double Residual = 1.25;

    /// <summary>Opposite overflowing products cancel while a finite or subnormal residual survives.</summary>
    /// <param name="residual">Exact expected remaining contribution.</param>
    /// <param name="reverse">Whether the overflowing terms have reversed signs.</param>
    /// <returns>Test completion.</returns>
    [Test]
    [Arguments(Residual, false)]
    [Arguments(-Residual, false)]
    [Arguments(double.Epsilon, false)]
    [Arguments(-double.Epsilon, false)]
    [Arguments(Residual, true)]
    [Arguments(-Residual, true)]
    [Arguments(double.Epsilon, true)]
    [Arguments(0D, false)]
    public async Task OverflowingProductsCancelExactly(double residual, bool reverse)
    {
        var signed = reverse ? -Huge : Huge;
        double[] left = [signed, -signed, residual];
        double[] right = [Huge, Huge, 1];
        await Assert.That(SqlVector.Dot(left, right)).IsEqualTo(residual);
        double[] firstResidual = [residual, signed, -signed];
        double[] firstWeights = [1, Huge, Huge];
        await Assert.That(SqlVector.Dot(firstResidual, firstWeights)).IsEqualTo(residual);
    }

    /// <summary>Overflowing finite partial sums cancel before the final residual is rounded.</summary>
    /// <returns>Test completion.</returns>
    [Test]
    public async Task IntermediateAccumulationOverflowCancels()
    {
        double[] left = [double.MaxValue, double.MaxValue, -double.MaxValue, -double.MaxValue, Residual];
        double[] right = [1, 1, 1, 1, 1];
        await Assert.That(SqlVector.Dot(left, right)).IsEqualTo(Residual);
    }

    /// <summary>A truly out-of-range result remains the correctly signed infinity.</summary>
    /// <param name="negative">Whether the final result is negative.</param>
    /// <returns>Test completion.</returns>
    [Test]
    [Arguments(false)]
    [Arguments(true)]
    public async Task ActualOverflowRetainsSign(bool negative)
    {
        double[] left = [negative ? -Huge : Huge];
        double[] right = [Huge];
        var expected = negative ? double.NegativeInfinity : double.PositiveInfinity;
        await Assert.That(SqlVector.Dot(left, right)).IsEqualTo(expected);
        var largest = negative ? -double.MaxValue : double.MaxValue;
        double[] summands = [largest, largest];
        double[] weights = [1, 1];
        await Assert.That(SqlVector.Dot(summands, weights)).IsEqualTo(expected);
    }

    /// <summary>Zero terms do not introduce invalid products when finite large terms are present.</summary>
    /// <returns>Test completion.</returns>
    [Test]
    public async Task ZeroTermsRemainZero()
    {
        double[] left = [Huge, -Huge, 0, -0D];
        double[] right = [0, -0D, Huge, Huge];
        await Assert.That(SqlVector.Dot(left, right)).IsEqualTo(0D);
        await Assert.That(SqlVector.Dot(Array.Empty<double>(), Array.Empty<double>())).IsEqualTo(0D);
    }
}
