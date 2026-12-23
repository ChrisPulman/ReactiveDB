// Copyright (c) 2019-2026 Chris Pulman and contributors. All rights reserved.
// Chris Pulman and contributors licenses this file to you under the MIT license.
// See the LICENSE file in the project root for full license information.

namespace ReactiveDB.Tests;

/// <summary>Checks degenerate integer regression cases.</summary>
public sealed class IntegerStatisticsRegressionEdgeTests
{
    /// <summary>Second small input value.</summary>
    private const int Two = 2;

    /// <summary>Third small input value.</summary>
    private const int Three = 3;

    /// <summary>Constant response.</summary>
    private const int Five = 5;

    /// <summary>Varying values with a nonzero centered square sum.</summary>
    private static readonly int[] Varying = [1, Two, Three];

    /// <summary>Constant predictor values.</summary>
    private static readonly int[] FixedX = [Two, Two, Two];

    /// <summary>Constant response values.</summary>
    private static readonly int[] FixedY = [Five, Five, Five];

    /// <summary>Validity bitmap with no selected values.</summary>
    private static readonly ulong[] NoneValid = [0];

    /// <summary>No pairs, including all-null pairs, produce null regression statistics.</summary>
    /// <returns>A task representing the asynchronous test.</returns>
    [Test]
    public async Task EmptyAndAllNullPairs()
    {
        var empty = default(IntegerBatch).RegressIntegers(default, CancellationToken.None);
        var invalid = new IntegerBatch(Varying, NoneValid, null);
        var allNull = invalid.RegressIntegers(new(Varying, null, null), CancellationToken.None);
        foreach (var result in new[] { empty, allNull })
        {
            await Assert.That(result.Count).IsEqualTo(0L);
            await Assert.That(result.PopulationCovariance).IsNull();
            await Assert.That(result.SampleCovariance).IsNull();
            await Assert.That(result.Correlation).IsNull();
            await Assert.That(result.Slope).IsNull();
            await Assert.That(result.Intercept).IsNull();
            await Assert.That(result.RSquared).IsNull();
        }
    }

    /// <summary>A singleton has zero population covariance but no sample or fitted regression.</summary>
    /// <returns>A task representing the asynchronous test.</returns>
    [Test]
    public async Task Singleton()
    {
        var result = Regress([Two], [Five]);
        await Assert.That(result.Count).IsEqualTo(1L);
        await Assert.That(result.PopulationCovariance).IsEqualTo(0D);
        await Assert.That(result.SampleCovariance).IsNull();
        await Assert.That(result.Correlation).IsNull();
        await Assert.That(result.Slope).IsNull();
        await Assert.That(result.Intercept).IsNull();
        await Assert.That(result.RSquared).IsNull();
    }

    /// <summary>A constant predictor makes slope, intercept and fit undefined even for a constant response.</summary>
    /// <param name="bothConstant">Whether the response is also constant.</param>
    /// <returns>A task representing the asynchronous test.</returns>
    [Test]
    [Arguments(false)]
    [Arguments(true)]
    public async Task ConstantPredictor(bool bothConstant)
    {
        var result = Regress(FixedX, bothConstant ? FixedY : Varying);
        await Assert.That(result.Count).IsEqualTo((long)Three);
        await Assert.That(result.PopulationCovariance).IsEqualTo(0D);
        await Assert.That(result.SampleCovariance).IsEqualTo(0D);
        await Assert.That(result.Correlation).IsNull();
        await Assert.That(result.Slope).IsNull();
        await Assert.That(result.Intercept).IsNull();
        await Assert.That(result.RSquared).IsNull();
    }

    /// <summary>A constant response with varying predictor has zero slope and a perfect fit.</summary>
    /// <returns>A task representing the asynchronous test.</returns>
    [Test]
    public async Task ConstantResponse()
    {
        var result = Regress(Varying, FixedY);
        await Assert.That(result.Count).IsEqualTo((long)Three);
        await Assert.That(result.PopulationCovariance).IsEqualTo(0D);
        await Assert.That(result.SampleCovariance).IsEqualTo(0D);
        await Assert.That(result.Correlation).IsNull();
        await Assert.That(result.Slope).IsEqualTo(0D);
        await Assert.That(result.Intercept).IsEqualTo((double)Five);
        await Assert.That(result.RSquared).IsEqualTo(1D);
    }

    /// <summary>Computes an unmasked regression from paired arrays.</summary>
    /// <param name="x">Predictor values.</param>
    /// <param name="y">Response values.</param>
    /// <returns>The resulting regression.</returns>
    [System.Runtime.CompilerServices.MethodImpl(System.Runtime.CompilerServices.MethodImplOptions.AggressiveInlining)]
    private static IntegerRegression Regress(int[] x, int[] y) =>
        new IntegerBatch(x, null, null).RegressIntegers(new(y, null, null), CancellationToken.None);
}
