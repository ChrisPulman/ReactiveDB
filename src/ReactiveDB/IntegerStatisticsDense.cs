// Copyright (c) 2019-2026 Chris Pulman and contributors. All rights reserved.
// Chris Pulman and contributors licenses this file to you under the MIT license.
// See the LICENSE file in the project root for full license information.

namespace ReactiveDB;

/// <summary>Accumulates exact statistics over dense integer spans.</summary>
internal static class IntegerStatisticsDense
{
    /// <summary>Maximum values processed between cancellation checks.</summary>
    private const int CancellationBlockSize = 4096;

    /// <summary>Accumulates count, sum and sum of squares for a dense span.</summary>
    /// <param name="values">Values to measure.</param>
    /// <param name="token">Cancellation signal.</param>
    /// <returns>Exact accumulated moments.</returns>
    /// <exception cref="OperationCanceledException">Cancellation was requested.</exception>
    internal static IntegerMoments Measure(ReadOnlySpan<int> values, CancellationToken token)
    {
        long sum = 0;
        Int128 squares = 0;
        var start = 0;
        while (start < values.Length)
        {
            token.ThrowIfCancellationRequested();
            var count = Math.Min(values.Length - start, CancellationBlockSize);
            var block = values.Slice(start, count);
            for (var index = 0; index < block.Length; index++)
            {
                long value = block[index];
                sum += value;
                squares += (Int128)(value * value);
            }

            start += count;
        }

        token.ThrowIfCancellationRequested();
        return new(values.Length, sum, squares);
    }

    /// <summary>Accumulates exact paired moments and cross products for equal-length dense spans.</summary>
    /// <param name="x">Predictor values.</param>
    /// <param name="y">Response values.</param>
    /// <param name="token">Cancellation signal.</param>
    /// <returns>Exact paired regression state.</returns>
    /// <exception cref="OperationCanceledException">Cancellation was requested.</exception>
    internal static IntegerRegression Regress(ReadOnlySpan<int> x, ReadOnlySpan<int> y, CancellationToken token)
    {
        long predictorSum = 0;
        long responseSum = 0;
        Int128 predictorSquares = 0;
        Int128 responseSquares = 0;
        Int128 products = 0;
        var start = 0;
        while (start < x.Length)
        {
            token.ThrowIfCancellationRequested();
            var count = Math.Min(x.Length - start, CancellationBlockSize);
            var predictorBlock = x.Slice(start, count);
            var responseBlock = y.Slice(start, count);
            for (var index = 0; index < predictorBlock.Length; index++)
            {
                long a = predictorBlock[index];
                long b = responseBlock[index];
                predictorSum += a;
                responseSum += b;
                predictorSquares += (Int128)(a * a);
                responseSquares += (Int128)(b * b);
                products += (Int128)(a * b);
            }

            start += count;
        }

        token.ThrowIfCancellationRequested();
        return new(new IntegerMoments(x.Length, predictorSum, predictorSquares), new IntegerMoments(y.Length, responseSum, responseSquares), products);
    }
}
