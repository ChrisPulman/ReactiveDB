// Copyright (c) 2019-2026 Chris Pulman and contributors. All rights reserved.
// Chris Pulman and contributors licenses this file to you under the MIT license.
// See the LICENSE file in the project root for full license information.

using System.Numerics;

namespace ReactiveDB;

/// <summary>Signed 64-bit integer kernels.</summary>
internal readonly record struct Int64VectorKernel : IVectorKernel<long>
{
    /// <summary>Mask selecting the low 32 bits of each lane.</summary>
    private const long LowMask = uint.MaxValue;

    /// <summary>Bits in the low half of a lane.</summary>
    private const int HalfBits = 32;

    /// <inheritdoc/>
    [System.Runtime.CompilerServices.MethodImpl(System.Runtime.CompilerServices.MethodImplOptions.AggressiveInlining)]
    public static int Order(long left, long right) => left.CompareTo(right);

    /// <inheritdoc/>
    public static void Compare(ReadOnlySpan<long> values, ReadOnlySpan<ulong> validity, VectorComparison comparison, long constant, Span<ulong> matches)
    {
        matches.Clear();
        var target = new Vector<long>(constant);
        var lane = 0;
        for (; lane <= values.Length - Vector<long>.Count; lane += Vector<long>.Count)
        {
            var vector = new Vector<long>(values[lane..]);
            var bits = VectorKernels.Select(Vector.LessThan(vector, target), Vector.Equals(vector, target), comparison);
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

    /// <summary>Reduces contiguous lanes with exact 128-bit sums.</summary>
    /// <param name="values">Contiguous values.</param>
    /// <param name="validity">Lane validity bits, or empty when every lane is valid.</param>
    /// <param name="state">Running aggregate.</param>
    /// <remarks>Each lane is split into a signed high and unsigned low half so vector accumulators cannot overflow within a chunk.</remarks>
    internal static void Reduce(ReadOnlySpan<long> values, ReadOnlySpan<ulong> validity, ref Int64Aggregate state)
    {
        var high = Vector<long>.Zero;
        var low = Vector<long>.Zero;
        var low32 = new Vector<long>(LowMask);
        var largest = new Vector<long>(long.MaxValue);
        var smallest = new Vector<long>(long.MinValue);
        var minima = largest;
        var maxima = smallest;
        long count = 0;
        var lane = 0;
        for (; lane <= values.Length - Vector<long>.Count; lane += Vector<long>.Count)
        {
            var bits = VectorKernels.LaneValidity(validity, lane);
            var mask = VectorKernels.Mask(bits);
            var vector = new Vector<long>(values[lane..]);
            var kept = vector & mask;
            count += BitOperations.PopCount(bits);
            high += Vector.ShiftRightArithmetic(kept, HalfBits);
            low += kept & low32;
            minima = Vector.Min(minima, Vector.ConditionalSelect(mask, vector, largest));
            maxima = Vector.Max(maxima, Vector.ConditionalSelect(mask, vector, smallest));
        }

        var sum = ((Int128)Vector.Sum(high) << HalfBits) + Vector.Sum(low);
        var minimum = long.MaxValue;
        var maximum = long.MinValue;
        for (var index = 0; index < Vector<long>.Count; index++)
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
            minimum = Math.Min(minimum, value);
            maximum = Math.Max(maximum, value);
        }

        state.Merge(sum, count, minimum, maximum);
    }
}
