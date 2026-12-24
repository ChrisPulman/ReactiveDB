// Copyright (c) 2019-2026 Chris Pulman and contributors. All rights reserved.
// Chris Pulman and contributors licenses this file to you under the MIT license.
// See the LICENSE file in the project root for full license information.

#if FULL_RELEASE
using ReactiveDB;

namespace Smoke;

/// <summary>Checks exact integer accumulators and nullable async regression under Native AOT.</summary>
internal static class IntegerStatisticsChecks
{
    /// <summary>Large predictor offset exposing cancellation in floating-point raw moments.</summary>
    private const int Offset = 2_000_000_000;

    /// <summary>Validity of the three retained moment observations.</summary>
    private static readonly ulong[] MomentValidity = [0b0111];

    /// <summary>Predictor validity excluding the fourth physical lane.</summary>
    private static readonly ulong[] PredictorValidity = [0b10111];

    /// <summary>Response validity excluding the fifth physical lane.</summary>
    private static readonly ulong[] ResponseValidity = [0b01111];

    /// <summary>Verifies public asynchronous moments and pairwise-null regression APIs.</summary>
    /// <returns>Whether exact totals and derived statistical values agree with their references.</returns>
    internal static async Task<bool> VerifyAsync()
    {
        const int third = 2;
        const double centeredSquares = 2D;
        const long count = 3L;
        int[] values = [Offset, Offset + 1, Offset + third, int.MinValue];
        var batch = new IntegerBatch(values, MomentValidity, null);
        var moments = await Batches(default(IntegerBatch), batch).MeasureIntegersAsync(CancellationToken.None).ConfigureAwait(false);
        var expectedSum = ((Int128)Offset * count) + count;
        var expectedSquares = ((Int128)Offset * Offset) + ((Int128)(Offset + 1) * (Offset + 1))
            + ((Int128)(Offset + third) * (Offset + third));
        if (moments.Count != count || moments.Sum != expectedSum || moments.SumSquares != expectedSquares)
        {
            return false;
        }

        if (!Close(moments.Mean, Offset + 1D) || !Close(moments.PopulationVariance, centeredSquares / count)
            || !Close(moments.SampleVariance, 1D))
        {
            return false;
        }

        return await VerifyRegressionAsync().ConfigureAwait(false);
    }

    /// <summary>Checks that each side's validity independently excludes unpaired observations.</summary>
    /// <returns>Whether the retained pairs describe the expected exact line.</returns>
    private static async Task<bool> VerifyRegressionAsync()
    {
        const int third = 2;
        const int firstResponse = 3;
        const int middleResponse = 5;
        const int finalResponse = 7;
        const int ignoredX = 123;
        const int ignoredY = 456;
        const double expectedSlope = 2D;
        const long expectedCount = 3L;
        const double expectedIntercept = 3D - (2D * Offset);
        int[] predictors = [Offset, Offset + 1, Offset + third, ignoredX, ignoredY];
        int[] responses = [firstResponse, middleResponse, finalResponse, ignoredY, ignoredX];
        var x = new IntegerBatch(predictors, PredictorValidity, null);
        var y = new IntegerBatch(responses, ResponseValidity, null);
        var regression = await Batches((x, y)).RegressIntegersAsync(CancellationToken.None).ConfigureAwait(false);
        return regression.Count == expectedCount && regression.X.Count == expectedCount && regression.Y.Count == expectedCount
            && Close(regression.Slope, expectedSlope) && Close(regression.Intercept, expectedIntercept)
            && Close(regression.Correlation, 1D) && Close(regression.RSquared, 1D);
    }

    /// <summary>Compares a finite nullable statistic with its analytic reference.</summary>
    /// <param name="actual">Derived statistic.</param>
    /// <param name="expected">Reference value.</param>
    /// <returns>Whether the statistic exists and is sufficiently close.</returns>
    private static bool Close(double? actual, double expected)
    {
        const double tolerance = 1e-12;
        return actual is { } value && double.IsFinite(value) && Math.Abs(value - expected) <= tolerance;
    }

    /// <summary>Streams stable borrowed batches without an engine-specific source.</summary>
    /// <typeparam name="T">Batch or paired-batch type.</typeparam>
    /// <param name="batches">Stable backing buffers for the duration of enumeration.</param>
    /// <returns>The asynchronous batch source.</returns>
    private static async IAsyncEnumerable<T> Batches<T>(params T[] batches)
    {
        await Task.CompletedTask.ConfigureAwait(false);
        foreach (var batch in batches)
        {
            yield return batch;
        }
    }
}
#endif
