// Copyright (c) 2019-2026 Chris Pulman and contributors. All rights reserved.
// Chris Pulman and contributors licenses this file to you under the MIT license.
// See the LICENSE file in the project root for full license information.

namespace ReactiveDB.Tests;

/// <summary>Checks numerical cancellation near integer limits using exact rational references.</summary>
public sealed class IntegerStatisticsPrecisionTests
{
    /// <summary>Headroom for generated integer offsets.</summary>
    private const int Headroom = 1000;

    /// <summary>Even input count gives a nonintegral predictor mean.</summary>
    private const int SampleCount = 100;

    /// <summary>Single response perturbation adjacent to the predictor mean.</summary>
    private const int Perturbation = SampleCount / 2;

    /// <summary>Relative comparison tolerance.</summary>
    private const double Tolerance = 1e-12;

    /// <summary>Small intercepts survive cancellation in both arithmetic paths.</summary>
    /// <returns>Verification completion.</returns>
    [Test]
    public async Task FractionalInterceptSurvivesRepeatedMerges()
    {
        const int doublings = 16;
        const double expected = 1D / 3D;
        int[] x = [2_147_483_641, 2_147_483_644];
        int[] y = [1_431_655_761, 1_431_655_763];
        var result = new IntegerBatch(x, null, null).RegressIntegers(new(y, null, null), CancellationToken.None);
        await Assert.That(result.Intercept).IsEqualTo((double?)expected);
        for (var i = 0; i < doublings; i++)
        {
            result = result.Merge(result);
        }

        await Assert.That(result.Intercept).IsEqualTo((double?)expected);
    }

    /// <summary>Checks a centered cross-product of one over the number of pairs.</summary>
    /// <returns>Verification completion.</returns>
    [Test]
    public async Task TinyCovarianceRetainsItsSignBeyondDoubleIntegerPrecision()
    {
        const int exponent = 53;
        const long half = 1L << exponent;
        const long count = (half * 2) + 1;
        const int ones = 2;
        var result = new IntegerRegression(new(count, ones, ones), new(count, half, half), 1);
        const double expected = 1D / count / count;
        await Assert.That(result.PopulationCovariance).IsEqualTo((double?)expected);
    }

    /// <summary>Empty moments contain no centered contribution.</summary>
    /// <returns>Verification completion.</returns>
    [Test]
    public async Task EmptyMomentsHaveNoOffset()
    {
        IntegerMoments empty = default;
        await Assert.That(empty.Center).IsEqualTo(Int128.Zero);
        await Assert.That(empty.Remainder).IsEqualTo(Int128.Zero);
        await Assert.That(empty.CenteredSquares).IsEqualTo(0D);
    }

    /// <summary>Nonintegral means retain exact zero covariance despite large common offsets.</summary>
    /// <param name="negative">Whether predictor values are near the negative integer limit.</param>
    /// <returns>Verification completion.</returns>
    [Test]
    [Arguments(false)]
    [Arguments(true)]
    public async Task ExactZeroCovarianceDoesNotAcquireCancellationNoise(bool negative)
    {
        var origin = negative ? int.MinValue + Headroom : int.MaxValue - Headroom;
        const int second = 2;
        const int third = 3;
        int[] x = [origin, origin + 1, origin + second, origin + third];
        int[] y = [origin, origin + 1, origin + 1, origin];
        var actual = new IntegerBatch(x, null, null).RegressIntegers(new(y, null, null), CancellationToken.None);
        await Assert.That(actual.PopulationCovariance).IsEqualTo((double?)0D);
        await Assert.That(actual.SampleCovariance).IsEqualTo((double?)0D);
        await Assert.That(actual.Slope).IsEqualTo((double?)0D);
        await Assert.That(actual.Correlation).IsEqualTo((double?)0D);
        await Assert.That(actual.RSquared).IsEqualTo((double?)0D);
        await CheckReferenceAsync(x, y, actual);
    }

    /// <summary>A small nonzero covariance survives offsets near opposite integer extremes.</summary>
    /// <param name="negative">Whether predictor values lie near the negative limit.</param>
    /// <returns>Verification completion.</returns>
    [Test]
    [Arguments(false)]
    [Arguments(true)]
    public async Task TinyCovarianceRetainsItsSignAndMagnitude(bool negative)
    {
        var predictorOrigin = negative ? int.MinValue + Headroom : int.MaxValue - Headroom;
        var responseOrigin = negative ? int.MaxValue - Headroom : int.MinValue + Headroom;
        var x = new int[SampleCount];
        var y = new int[SampleCount];
        for (var index = 0; index < SampleCount; index++)
        {
            x[index] = predictorOrigin + index;
            y[index] = responseOrigin + (index == Perturbation ? 1 : 0);
        }

        var actual = new IntegerBatch(x, null, null).RegressIntegers(new(y, null, null), CancellationToken.None);
        await Assert.That(actual.PopulationCovariance.GetValueOrDefault()).IsGreaterThan(0D);
        await CheckReferenceAsync(x, y, actual);
    }

    /// <summary>Computes independent integer numerators before converting the final rational quantities.</summary>
    /// <param name="x">Predictor values.</param>
    /// <param name="y">Response values.</param>
    /// <param name="actual">Public regression result.</param>
    /// <returns>Verification completion.</returns>
    private static async Task CheckReferenceAsync(int[] x, int[] y, IntegerRegression actual)
    {
        Int128 sx = 0;
        Int128 sy = 0;
        Int128 xx = 0;
        Int128 yy = 0;
        Int128 xy = 0;
        for (var index = 0; index < x.Length; index++)
        {
            sx += x[index];
            sy += y[index];
            xx += (Int128)x[index] * x[index];
            yy += (Int128)y[index] * y[index];
            xy += (Int128)x[index] * y[index];
        }

        var n = (Int128)x.Length;
        var cross = (n * xy) - (sx * sy);
        var centeredX = (n * xx) - (sx * sx);
        var centeredY = (n * yy) - (sy * sy);
        await CloseAsync(actual.PopulationCovariance, (double)cross / (double)(n * n));
        await CloseAsync(actual.SampleCovariance, (double)cross / (double)(n * (n - 1)));
        await CloseAsync(actual.Slope, (double)cross / (double)centeredX);
        await CloseAsync(actual.Intercept, (double)((sy * centeredX) - (cross * sx)) / (double)(n * centeredX));
        await CloseAsync(actual.RSquared, (double)(cross * cross) / (double)(centeredX * centeredY));
    }

    /// <summary>Checks a finite nullable statistic with a scaled numerical tolerance.</summary>
    /// <param name="actual">Computed public statistic.</param>
    /// <param name="expected">Independent rational reference.</param>
    /// <returns>Verification completion.</returns>
    private static async Task CloseAsync(double? actual, double expected)
    {
        await Assert.That(actual.HasValue).IsTrue();
        var error = Math.Abs(actual.GetValueOrDefault() - expected);
        await Assert.That(error).IsLessThanOrEqualTo(Tolerance * Math.Max(1D, Math.Abs(expected)));
    }
}
