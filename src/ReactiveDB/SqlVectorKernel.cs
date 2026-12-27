// Copyright (c) 2019-2026 Chris Pulman and contributors. All rights reserved.
// Chris Pulman and contributors licenses this file to you under the MIT license.
// See the LICENSE file in the project root for full license information.

using System.Runtime.Intrinsics;

namespace ReactiveDB;

/// <summary>Measures vectors with one fixed operation order, so that every platform returns the same bits.</summary>
internal static class SqlVectorKernel
{
    /// <summary>Doubles in one accumulator.</summary>
    private const int Lanes = 4;

    /// <summary>Computes a rank where a lower value is nearer. Euclidean ranks are squared distances.</summary>
    /// <param name="left">First vector.</param>
    /// <param name="right">Second vector of the same length.</param>
    /// <param name="metric">Ranking metric.</param>
    /// <returns>Finite rank.</returns>
    internal static double Rank(float[] left, float[] right, VectorSearchMetric metric) => metric switch
    {
        VectorSearchMetric.Euclidean => Squared(left, right),
        VectorSearchMetric.InnerProduct => -Dot(left, right),
        _ => Cosine(left, Norm(left), right, Norm(right)),
    };

    /// <summary>Gets the length of a vector.</summary>
    /// <param name="vector">Vector.</param>
    /// <returns>Euclidean length.</returns>
    [System.Runtime.CompilerServices.MethodImpl(System.Runtime.CompilerServices.MethodImplOptions.AggressiveInlining)]
    internal static double Norm(float[] vector) => Math.Sqrt(Dot(vector, vector));

    /// <summary>Gets the cosine distance of vectors with known lengths.</summary>
    /// <param name="left">First vector.</param>
    /// <param name="leftNorm">Length of the first vector.</param>
    /// <param name="right">Second vector.</param>
    /// <param name="rightNorm">Length of the second vector.</param>
    /// <returns>Distance.</returns>
    internal static double Cosine(float[] left, double leftNorm, float[] right, double rightNorm) => 1 - (Dot(left, right) / (leftNorm * rightNorm));

    /// <summary>Sums products.</summary>
    /// <param name="left">First vector.</param>
    /// <param name="right">Second vector.</param>
    /// <returns>Inner product.</returns>
    internal static double Dot(float[] left, float[] right)
    {
        var sum = Vector256<double>.Zero;
        var index = 0;
        for (; index <= left.Length - Lanes; index += Lanes)
        {
            sum += Load(left, index) * Load(right, index);
        }

        var total = Total(sum);
        for (; index < left.Length; index++)
        {
            total += (double)left[index] * right[index];
        }

        return total;
    }

    /// <summary>Sums squared differences.</summary>
    /// <param name="left">First vector.</param>
    /// <param name="right">Second vector.</param>
    /// <returns>Squared Euclidean distance.</returns>
    private static double Squared(float[] left, float[] right)
    {
        var sum = Vector256<double>.Zero;
        var index = 0;
        for (; index <= left.Length - Lanes; index += Lanes)
        {
            var delta = Load(left, index) - Load(right, index);
            sum += delta * delta;
        }

        var total = Total(sum);
        for (; index < left.Length; index++)
        {
            var delta = (double)left[index] - right[index];
            total += delta * delta;
        }

        return total;
    }

    /// <summary>Widens four components.</summary>
    /// <param name="vector">Source vector.</param>
    /// <param name="index">First component.</param>
    /// <returns>Exact doubles.</returns>
    [System.Runtime.CompilerServices.MethodImpl(System.Runtime.CompilerServices.MethodImplOptions.AggressiveInlining)]
    private static Vector256<double> Load(float[] vector, int index)
    {
        var (lower, upper) = Vector128.Widen(Vector128.Create(vector.AsSpan(index, Lanes)));
        return Vector256.Create(lower, upper);
    }

    /// <summary>Adds the lanes from first to last.</summary>
    /// <param name="sum">Accumulator.</param>
    /// <returns>Total.</returns>
    [System.Runtime.CompilerServices.MethodImpl(System.Runtime.CompilerServices.MethodImplOptions.AggressiveInlining)]
    private static double Total(Vector256<double> sum) => sum[0] + sum[1] + sum[2] + sum[Lanes - 1];
}
