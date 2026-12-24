// Copyright (c) 2019-2026 Chris Pulman and contributors. All rights reserved.
// Chris Pulman and contributors licenses this file to you under the MIT license.
// See the LICENSE file in the project root for full license information.

namespace ReactiveDB.Tests;

/// <summary>Checks integer regression against independent numerical baselines.</summary>
public sealed class IntegerStatisticsRegressionTests
{
    /// <summary>Pair count.</summary>
    private const int Count = 4;

    /// <summary>Rows in each streaming segment.</summary>
    private const int Half = 2;

    /// <summary>Tolerance for floating-point results.</summary>
    private const double Tolerance = 1e-12;

    /// <summary>Predictor values shared by the fixtures.</summary>
    private static readonly int[] Predictor = [1, 2, 3, 4];

    /// <summary>Positive linear response with slope two.</summary>
    private static readonly int[] Positive = [5, 7, 9, 11];

    /// <summary>Negative linear response with slope minus two.</summary>
    private static readonly int[] Negative = [9, 7, 5, 3];

    /// <summary>Nonlinear response with nonzero residuals.</summary>
    private static readonly int[] Nonlinear = [1, 4, 2, 5];

    /// <summary>Checks perfect positive and negative trends in direct and streaming execution.</summary>
    /// <param name="negative">Whether the response decreases with the predictor.</param>
    /// <returns>Test completion.</returns>
    [Test]
    [Arguments(false)]
    [Arguments(true)]
    public async Task PerfectTrends(bool negative)
    {
        const long positiveProducts = 90;
        const long negativeProducts = 50;
        const double populationMagnitude = 2.5;
        const double slopeMagnitude = 2;
        const double positiveIntercept = 3;
        const double negativeIntercept = 11;
        var sign = negative ? -1D : 1D;
        await CheckBothAsync(
            negative ? Negative : Positive,
            negative ? negativeProducts : positiveProducts,
            sign * populationMagnitude,
            sign * slopeMagnitude,
            negative ? negativeIntercept : positiveIntercept,
            sign,
            1D);
    }

    /// <summary>Checks a nonperfect fit with independently calculated covariance and correlation.</summary>
    /// <returns>Test completion.</returns>
    [Test]
    public async Task NonlinearTrend()
    {
        const long sumProducts = 35;
        const double populationCovariance = 1.25;
        const double intercept = 0.5;
        const double squaredCorrelation = 0.5;
        await CheckBothAsync(Nonlinear, sumProducts, populationCovariance, 1, intercept, Math.Sqrt(squaredCorrelation), squaredCorrelation);
    }

    /// <summary>Checks a complete batch and the same data split into two streamed batches.</summary>
    /// <param name="response">Response values.</param>
    /// <param name="products">Expected sum of products.</param>
    /// <param name="population">Expected population covariance.</param>
    /// <param name="slope">Expected slope.</param>
    /// <param name="intercept">Expected intercept.</param>
    /// <param name="correlation">Expected correlation.</param>
    /// <param name="squared">Expected coefficient of determination.</param>
    /// <returns>Assertion completion.</returns>
    private static async Task CheckBothAsync(int[] response, long products, double population, double slope, double intercept, double correlation, double squared)
    {
        var x = new IntegerBatch(Predictor, null, null);
        var y = new IntegerBatch(response, null, null);
        var direct = x.RegressIntegers(y, CancellationToken.None);
        await CheckFitAsync(direct, products, population, slope, intercept, correlation, squared);
        (IntegerBatch X, IntegerBatch Y)[] batches =
        [
            (new(Predictor.AsMemory(0, Half), null, null), new(response.AsMemory(0, Half), null, null)),
            (new(Predictor.AsMemory(Half, Half), null, null), new(response.AsMemory(Half, Half), null, null)),
        ];
        var streamed = await batches.ToAsyncEnumerable().RegressIntegersAsync(CancellationToken.None);
        await CheckFitAsync(streamed, products, population, slope, intercept, correlation, squared);
    }

    /// <summary>Checks exact pair counts and all requested derived statistics.</summary>
    /// <param name="fit">Computed regression.</param>
    /// <param name="products">Expected sum of products.</param>
    /// <param name="population">Expected population covariance.</param>
    /// <param name="slope">Expected slope.</param>
    /// <param name="intercept">Expected intercept.</param>
    /// <param name="correlation">Expected correlation.</param>
    /// <param name="squared">Expected coefficient of determination.</param>
    /// <returns>Assertion completion.</returns>
    private static async Task CheckFitAsync(IntegerRegression fit, long products, double population, double slope, double intercept, double correlation, double squared)
    {
        await Assert.That(fit.Count).IsEqualTo((long)Count);
        await Assert.That(fit.SumProducts).IsEqualTo((Int128)products);
        await CheckNearAsync(fit.PopulationCovariance, population);
        await CheckNearAsync(fit.SampleCovariance, population * Count / (Count - 1));
        await CheckNearAsync(fit.Slope, slope);
        await CheckNearAsync(fit.Intercept, intercept);
        await CheckNearAsync(fit.Correlation, correlation);
        await CheckNearAsync(fit.RSquared, squared);
    }

    /// <summary>Checks a non-null floating-point value against an absolute tolerance.</summary>
    /// <param name="actual">Computed result.</param>
    /// <param name="expected">Expected value.</param>
    /// <returns>Assertion completion.</returns>
    private static async Task CheckNearAsync(double? actual, double expected)
    {
        await Assert.That(actual).IsNotNull();
        await Assert.That(Math.Abs(actual.GetValueOrDefault() - expected)).IsLessThan(Tolerance);
    }
}
