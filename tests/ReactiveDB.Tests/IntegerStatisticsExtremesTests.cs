// Copyright (c) 2019-2026 Chris Pulman and contributors. All rights reserved.
// Chris Pulman and contributors licenses this file to you under the MIT license.
// See the LICENSE file in the project root for full license information.

namespace ReactiveDB.Tests;

/// <summary>Checks exact integer moment and regression sums at numeric extremes.</summary>
public sealed class IntegerStatisticsExtremesTests
{
    /// <summary>Repeated logical selections used to exceed signed 64-bit accumulators.</summary>
    private const int Repetitions = 4096;

    /// <summary>Full signed-width extremes in a balanced Cartesian ordering.</summary>
    private static readonly int[] XExtremes = [int.MinValue, int.MinValue, int.MaxValue, int.MaxValue];

    /// <summary>Reordered extremes producing a centered product of exactly zero.</summary>
    private static readonly int[] YExtremes = [int.MinValue, int.MaxValue, int.MinValue, int.MaxValue];

    /// <summary>Near-constant large predictors.</summary>
    private static readonly int[] HighPredictors = [int.MaxValue - 3, int.MaxValue - 2, int.MaxValue - 1, int.MaxValue];

    /// <summary>Responses with an exact slope of two.</summary>
    private static readonly int[] Responses = [10, 12, 14, 16];

    /// <summary>Repeated minimum values retain an exact square sum without 32-bit or 64-bit overflow.</summary>
    /// <returns>Test completion.</returns>
    [Test]
    public async Task MinimumValues_RetainExactWideSquares()
    {
        int[] physical = [int.MinValue];
        var batch = new IntegerBatch(physical, null, new int[Repetitions]);
        var moments = batch.MeasureIntegers(CancellationToken.None);
        var expectedSum = (Int128)int.MinValue * Repetitions;
        var expectedSquares = (Int128)int.MinValue * int.MinValue * Repetitions;
        await Assert.That(moments.Count).IsEqualTo((long)Repetitions);
        await Assert.That(moments.Sum).IsEqualTo(expectedSum);
        await Assert.That(moments.SumSquares).IsEqualTo(expectedSquares);
        await Assert.That(moments.Mean).IsEqualTo((double)int.MinValue);
        await Assert.That(moments.PopulationVariance).IsEqualTo(0D);
        await Assert.That(moments.SampleVariance).IsEqualTo(0D);
    }

    /// <summary>Mixed-sign full-range products cancel exactly even though individual terms exceed signed 64-bit range in aggregate.</summary>
    /// <returns>Test completion.</returns>
    [Test]
    public async Task MixedExtremes_RetainExactProductCancellation()
    {
        var x = new IntegerBatch(XExtremes, null, null);
        var y = new IntegerBatch(YExtremes, null, null);
        var regression = x.RegressIntegers(y, CancellationToken.None);
        const int twice = 2;
        const int negativeSum = -2;
        var squareSum = (Int128)twice * (((Int128)int.MinValue * int.MinValue) + ((Int128)int.MaxValue * int.MaxValue));
        const long expectedCount = 4;
        await Assert.That(regression.Count).IsEqualTo(expectedCount);
        await Assert.That(regression.X.Sum).IsEqualTo((Int128)negativeSum);
        await Assert.That(regression.Y.Sum).IsEqualTo((Int128)negativeSum);
        await Assert.That(regression.X.SumSquares).IsEqualTo(squareSum);
        await Assert.That(regression.Y.SumSquares).IsEqualTo(squareSum);
        await Assert.That(regression.SumProducts).IsEqualTo((Int128)1);
        await Assert.That(regression.PopulationCovariance).IsEqualTo(0D);
        await Assert.That(regression.Slope).IsEqualTo(0D);
    }

    /// <summary>Repeated extreme products retain their sign and full precision in a wide accumulator.</summary>
    /// <returns>Test completion.</returns>
    [Test]
    public async Task RepeatedExtremePairs_AccumulateWideSignedProducts()
    {
        int[] predictors = [int.MaxValue];
        int[] responses = [int.MinValue];
        var selection = new int[Repetitions];
        var x = new IntegerBatch(predictors, null, selection);
        var y = new IntegerBatch(responses, null, selection);
        var regression = x.RegressIntegers(y, CancellationToken.None);
        var productSum = (Int128)int.MaxValue * int.MinValue * Repetitions;
        await Assert.That(regression.Count).IsEqualTo((long)Repetitions);
        await Assert.That(regression.SumProducts).IsEqualTo(productSum);
        await Assert.That(regression.PopulationCovariance).IsEqualTo(0D);
        await Assert.That(regression.Slope).IsNull();
        await Assert.That(regression.Correlation).IsNull();
    }

    /// <summary>Small differences at a large offset retain variance, covariance and an exact regression line.</summary>
    /// <returns>Test completion.</returns>
    [Test]
    public async Task NearConstantHighValues_RetainCenteredPrecision()
    {
        var x = new IntegerBatch(HighPredictors, null, null);
        var y = new IntegerBatch(Responses, null, null);
        var regression = x.RegressIntegers(y, CancellationToken.None);
        const double variance = 1.25D;
        const double covariance = 2.5D;
        const double slope = 2D;
        const double intercept = -4_294_967_278D;
        await Assert.That(regression.X.PopulationVariance).IsEqualTo(variance);
        await Assert.That(regression.PopulationCovariance).IsEqualTo(covariance);
        await Assert.That(regression.Slope).IsEqualTo(slope);
        await Assert.That(regression.Intercept).IsEqualTo(intercept);
        await Assert.That(regression.Correlation).IsEqualTo(1D);
        await Assert.That(regression.RSquared).IsEqualTo(1D);
    }
}
