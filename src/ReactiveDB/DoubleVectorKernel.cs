// Copyright (c) 2019-2026 Chris Pulman and contributors. All rights reserved.
// Chris Pulman and contributors licenses this file to you under the MIT license.
// See the LICENSE file in the project root for full license information.

using System.Numerics;

namespace ReactiveDB;

/// <summary>Double precision kernels using SQL ordering: NaN sorts last and equals NaN, and signed zeros are equal.</summary>
internal readonly record struct DoubleVectorKernel : IVectorKernel<double>
{
    /// <inheritdoc/>
    public static int Order(double left, double right)
    {
        var leftNaN = double.IsNaN(left);
        var rightNaN = double.IsNaN(right);
        if (leftNaN || rightNaN)
        {
            return leftNaN.CompareTo(rightNaN);
        }

        if (left < right)
        {
            return -1;
        }

        return left > right ? 1 : 0;
    }

    /// <inheritdoc/>
    public static void Compare(ReadOnlySpan<double> values, ReadOnlySpan<ulong> validity, VectorComparison comparison, double constant, Span<ulong> matches)
    {
        matches.Clear();
        var target = new Vector<double>(constant);
        var nanTarget = double.IsNaN(constant);
        var lane = 0;
        for (; lane <= values.Length - Vector<double>.Count; lane += Vector<double>.Count)
        {
            var vector = new Vector<double>(values[lane..]);
            var number = Vector.Equals(vector, vector);
            var bits = nanTarget
                ? VectorKernels.Select(number, ~number, comparison)
                : VectorKernels.Select(Vector.LessThan(vector, target), Vector.Equals(vector, target), comparison);
            matches[lane / VectorColumns.BitsPerWord] |= (bits & VectorKernels.LaneValidity(validity, lane)) << (lane % VectorColumns.BitsPerWord);
        }

        for (; lane < values.Length; lane++)
        {
            if (VectorKernels.IsValid(validity, lane) && VectorKernels.Matches(Order(values[lane], constant), comparison))
            {
                VectorKernels.Set(matches, lane);
            }
        }
    }

    /// <summary>Reduces contiguous lanes, summing in logical order and finding extrema with vector lanes.</summary>
    /// <param name="values">Contiguous values.</param>
    /// <param name="validity">Lane validity bits, or empty when every lane is valid.</param>
    /// <param name="state">Running aggregate.</param>
    /// <remarks>Floating addition is not associative, so the sum follows logical order exactly as the scalar path does.</remarks>
    internal static void Reduce(ReadOnlySpan<double> values, ReadOnlySpan<ulong> validity, ref DoubleAggregate state)
    {
        var sum = state.Sum;
        var positive = new Vector<double>(double.PositiveInfinity);
        var negative = new Vector<double>(double.NegativeInfinity);
        var minima = positive;
        var maxima = negative;
        long count = 0;
        long nanCount = 0;
        var lane = 0;
        for (; lane <= values.Length - Vector<double>.Count; lane += Vector<double>.Count)
        {
            var bits = VectorKernels.LaneValidity(validity, lane);
            var vector = new Vector<double>(values[lane..]);
            var number = Vector.Equals(vector, vector);
            var real = VectorKernels.Mask(bits) & number;
            count += BitOperations.PopCount(bits);
            nanCount += BitOperations.PopCount(bits & ~VectorKernels.Bits(number));
            minima = Vector.Min(minima, Vector.ConditionalSelect(real, vector, positive));
            maxima = Vector.Max(maxima, Vector.ConditionalSelect(real, vector, negative));
            for (; bits != 0; bits &= bits - 1)
            {
                sum += values[lane + BitOperations.TrailingZeroCount(bits)];
            }
        }

        var minimum = double.PositiveInfinity;
        var maximum = double.NegativeInfinity;
        for (var index = 0; index < Vector<double>.Count; index++)
        {
            minimum = Math.Min(minimum, minima[index]);
            maximum = Math.Max(maximum, maxima[index]);
        }

        for (; lane < values.Length; lane++)
        {
            if (!VectorKernels.IsValid(validity, lane))
            {
                continue;
            }

            var value = values[lane];
            sum += value;
            count++;
            if (double.IsNaN(value))
            {
                nanCount++;
                continue;
            }

            minimum = Math.Min(minimum, value);
            maximum = Math.Max(maximum, value);
        }

        if (count == 0)
        {
            return;
        }

        minimum = count > nanCount ? minimum : double.NaN;
        maximum = nanCount > 0 ? double.NaN : maximum;
        state.Advance(sum, count, First(values, validity, minimum), First(values, validity, maximum));
    }

    /// <summary>Finds the first valid lane equal to an extreme so ties keep the scalar path's first value.</summary>
    /// <param name="values">Contiguous values.</param>
    /// <param name="validity">Lane validity bits, or empty when every lane is valid.</param>
    /// <param name="extreme">Extreme under SQL ordering.</param>
    /// <returns>The first equal value, which differs only for signed zeros and NaN payloads.</returns>
    private static double First(ReadOnlySpan<double> values, ReadOnlySpan<ulong> validity, double extreme)
    {
        if (extreme != 0 && !double.IsNaN(extreme))
        {
            return extreme;
        }

        var lane = 0;
        while (!VectorKernels.IsValid(validity, lane) || Order(values[lane], extreme) != 0)
        {
            lane++;
        }

        return values[lane];
    }
}
