// Copyright (c) 2019-2026 Chris Pulman and contributors. All rights reserved.
// Chris Pulman and contributors licenses this file to you under the MIT license.
// See the LICENSE file in the project root for full license information.

using System.Numerics;

namespace ReactiveDB;

/// <summary>Evaluates materialized double arithmetic with independent SIMD lanes.</summary>
internal static class SqlComputedKernel
{
    /// <summary>Promotes valid decimals only. Pooled storage for null lanes can contain arbitrary bits.</summary>
    /// <param name="source">Fixed-point result lanes.</param>
    /// <param name="validity">One bit for each initialized result.</param>
    /// <param name="destination">Floating-point operands, with zero placeholders for nulls.</param>
    internal static void WidenDecimals(ReadOnlySpan<decimal> source, ReadOnlySpan<ulong> validity, Span<double> destination)
    {
        for (var lane = 0; lane < source.Length; lane++)
        {
            var word = validity[lane / VectorColumns.BitsPerWord];
            var bit = 1UL << (lane % VectorColumns.BitsPerWord);
            destination[lane] = (word & bit) == 0 ? 0D : SqlRealNumber.FromDecimal(source[lane]);
        }
    }

    /// <summary>Evaluates one bound binary operator over equally sized contiguous operands.</summary>
    /// <param name="left">Left operands.</param>
    /// <param name="right">Right operands.</param>
    /// <param name="result">Destination lanes.</param>
    /// <param name="operation">Arithmetic operator.</param>
    /// <param name="mode">Execution implementation.</param>
    /// <exception cref="ArgumentException">Inconsistent lengths or unsupported operation.</exception>
    internal static void Evaluate(ReadOnlySpan<double> left, ReadOnlySpan<double> right, Span<double> result, string operation, VectorExecution mode)
    {
        if (left.Length != right.Length || left.Length != result.Length)
        {
            throw new ArgumentException("Computed operands and destination must have equal lengths.");
        }

        var vectorized = mode == VectorExecution.Vector && Vector.IsHardwareAccelerated;
        switch (operation)
        {
            case "+":
            {
                Add(left, right, result, vectorized);
                break;
            }

            case "-":
            {
                Subtract(left, right, result, vectorized);
                break;
            }

            case "*":
            {
                Multiply(left, right, result, vectorized);
                break;
            }

            case "/" or "//":
            {
                Divide(left, right, result, vectorized);
                break;
            }

            case "%":
            {
                Remainder(left, right, result);
                break;
            }

            default:
                throw new ArgumentException("Unsupported computed arithmetic operator.", nameof(operation));
        }
    }

    /// <summary>Add corresponding lanes with a scalar tail.</summary>
    /// <param name="left">First operand.</param>
    /// <param name="right">Second operand.</param>
    /// <param name="result">Destination.</param>
    /// <param name="vectorized">Whether to process full vectors.</param>
    private static void Add(ReadOnlySpan<double> left, ReadOnlySpan<double> right, Span<double> result, bool vectorized)
    {
        var lane = 0;
        if (vectorized)
        {
            for (; lane <= left.Length - Vector<double>.Count; lane += Vector<double>.Count)
            {
                (new Vector<double>(left[lane..]) + new Vector<double>(right[lane..])).CopyTo(result[lane..]);
            }
        }

        for (; lane < left.Length; lane++)
        {
            result[lane] = left[lane] + right[lane];
        }
    }

    /// <summary>Subtract corresponding lanes with a scalar tail.</summary>
    /// <param name="left">First operand.</param>
    /// <param name="right">Second operand.</param>
    /// <param name="result">Destination.</param>
    /// <param name="vectorized">Whether to process full vectors.</param>
    private static void Subtract(ReadOnlySpan<double> left, ReadOnlySpan<double> right, Span<double> result, bool vectorized)
    {
        var lane = 0;
        if (vectorized)
        {
            for (; lane <= left.Length - Vector<double>.Count; lane += Vector<double>.Count)
            {
                (new Vector<double>(left[lane..]) - new Vector<double>(right[lane..])).CopyTo(result[lane..]);
            }
        }

        for (; lane < left.Length; lane++)
        {
            result[lane] = left[lane] - right[lane];
        }
    }

    /// <summary>Multiply corresponding lanes with a scalar tail.</summary>
    /// <param name="left">First operand.</param>
    /// <param name="right">Second operand.</param>
    /// <param name="result">Destination.</param>
    /// <param name="vectorized">Whether to process full vectors.</param>
    private static void Multiply(ReadOnlySpan<double> left, ReadOnlySpan<double> right, Span<double> result, bool vectorized)
    {
        var lane = 0;
        if (vectorized)
        {
            for (; lane <= left.Length - Vector<double>.Count; lane += Vector<double>.Count)
            {
                (new Vector<double>(left[lane..]) * new Vector<double>(right[lane..])).CopyTo(result[lane..]);
            }
        }

        for (; lane < left.Length; lane++)
        {
            result[lane] = left[lane] * right[lane];
        }
    }

    /// <summary>Computes the C# double remainder for corresponding lanes.</summary>
    /// <param name="left">First operand.</param>
    /// <param name="right">Second operand.</param>
    /// <param name="result">Destination.</param>
    private static void Remainder(ReadOnlySpan<double> left, ReadOnlySpan<double> right, Span<double> result)
    {
        for (var lane = 0; lane < left.Length; lane++)
        {
            result[lane] = left[lane] % right[lane];
        }
    }

    /// <summary>Divide corresponding lanes with a scalar tail.</summary>
    /// <param name="left">First operand.</param>
    /// <param name="right">Second operand.</param>
    /// <param name="result">Destination.</param>
    /// <param name="vectorized">Whether to process full vectors.</param>
    private static void Divide(ReadOnlySpan<double> left, ReadOnlySpan<double> right, Span<double> result, bool vectorized)
    {
        var lane = 0;
        if (vectorized)
        {
            for (; lane <= left.Length - Vector<double>.Count; lane += Vector<double>.Count)
            {
                (new Vector<double>(left[lane..]) / new Vector<double>(right[lane..])).CopyTo(result[lane..]);
            }
        }

        for (; lane < left.Length; lane++)
        {
            result[lane] = left[lane] / right[lane];
        }
    }
}
