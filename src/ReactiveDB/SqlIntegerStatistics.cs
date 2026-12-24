// Copyright (c) 2019-2026 Chris Pulman and contributors. All rights reserved.
// Chris Pulman and contributors licenses this file to you under the MIT license.
// See the LICENSE file in the project root for full license information.

namespace ReactiveDB;

/// <summary>Accumulates exact integer moments from SQL vector batches.</summary>
internal static class SqlIntegerStatistics
{
    /// <summary>Measures non-null logical lanes in a signed or unsigned 32-bit integer batch.</summary>
    /// <param name="input">Borrowed SQL integer values and selection.</param>
    /// <param name="token">Processing cancellation.</param>
    /// <returns>Exact moments over valid lanes.</returns>
    internal static IntegerMoments Measure(in VectorBatch<long> input, CancellationToken token)
    {
        token.ThrowIfCancellationRequested();
        long count = 0;
        Int128 sum = 0;
        Int128 squares = 0;
        for (var lane = 0; lane < input.Count; lane++)
        {
            token.ThrowIfCancellationRequested();
            if (!input.TryRead(lane, out var value))
            {
                continue;
            }

            count++;
            sum += value;
            squares += Math.BigMul(value, value);
        }

        token.ThrowIfCancellationRequested();
        return new(count, sum, squares);
    }

    /// <summary>Measures valid pairs of logical lanes in two signed or unsigned 32-bit integer batches.</summary>
    /// <param name="x">Predictor values and selection.</param>
    /// <param name="y">Response values and selection, with the same logical count.</param>
    /// <param name="token">Processing cancellation.</param>
    /// <returns>Exact paired moments and products.</returns>
    internal static IntegerRegression Regress(in VectorBatch<long> x, in VectorBatch<long> y, CancellationToken token)
    {
        token.ThrowIfCancellationRequested();
        long count = 0;
        Int128 sumX = 0;
        Int128 sumY = 0;
        Int128 squaresX = 0;
        Int128 squaresY = 0;
        Int128 products = 0;
        for (var lane = 0; lane < x.Count; lane++)
        {
            token.ThrowIfCancellationRequested();
            var validX = x.TryRead(lane, out var valueX);
            var validY = y.TryRead(lane, out var valueY);
            if (!validX || !validY)
            {
                continue;
            }

            count++;
            sumX += valueX;
            sumY += valueY;
            squaresX += Math.BigMul(valueX, valueX);
            squaresY += Math.BigMul(valueY, valueY);
            products += Math.BigMul(valueX, valueY);
        }

        token.ThrowIfCancellationRequested();
        return new(new(count, sumX, squaresX), new(count, sumY, squaresY), products);
    }
}
