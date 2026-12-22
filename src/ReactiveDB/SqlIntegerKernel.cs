// Copyright (c) 2019-2026 Chris Pulman and contributors. All rights reserved.
// Chris Pulman and contributors licenses this file to you under the MIT license.
// See the LICENSE file in the project root for full license information.

using System.Numerics;

namespace ReactiveDB;

/// <summary>Evaluates materialized wrapping integer arithmetic with independent SIMD lanes.</summary>
internal static class SqlIntegerKernel
{
    /// <summary>Evaluates one bound binary operator over equally sized contiguous operands.</summary>
    /// <param name="left">Left operands.</param>
    /// <param name="right">Right operands.</param>
    /// <param name="result">Destination lanes.</param>
    /// <param name="operation">Arithmetic operator.</param>
    /// <param name="mode">Execution implementation.</param>
    internal static void Evaluate(ReadOnlySpan<long> left, ReadOnlySpan<long> right, Span<long> result, string operation, VectorExecution mode)
    {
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

            default:
            {
                Multiply(left, right, result, vectorized);
                break;
            }
        }
    }

    /// <summary>Add corresponding lanes with a scalar tail.</summary>
    /// <param name="left">First operand.</param>
    /// <param name="right">Second operand.</param>
    /// <param name="result">Destination.</param>
    /// <param name="vectorized">Whether to process full vectors.</param>
    private static void Add(ReadOnlySpan<long> left, ReadOnlySpan<long> right, Span<long> result, bool vectorized)
    {
        var lane = 0;
        if (vectorized)
        {
            for (; lane <= left.Length - Vector<long>.Count; lane += Vector<long>.Count)
            {
                (new Vector<long>(left[lane..]) + new Vector<long>(right[lane..])).CopyTo(result[lane..]);
            }
        }

        for (; lane < left.Length; lane++)
        {
            result[lane] = unchecked(left[lane] + right[lane]);
        }
    }

    /// <summary>Subtract corresponding lanes with a scalar tail.</summary>
    /// <param name="left">First operand.</param>
    /// <param name="right">Second operand.</param>
    /// <param name="result">Destination.</param>
    /// <param name="vectorized">Whether to process full vectors.</param>
    private static void Subtract(ReadOnlySpan<long> left, ReadOnlySpan<long> right, Span<long> result, bool vectorized)
    {
        var lane = 0;
        if (vectorized)
        {
            for (; lane <= left.Length - Vector<long>.Count; lane += Vector<long>.Count)
            {
                (new Vector<long>(left[lane..]) - new Vector<long>(right[lane..])).CopyTo(result[lane..]);
            }
        }

        for (; lane < left.Length; lane++)
        {
            result[lane] = unchecked(left[lane] - right[lane]);
        }
    }

    /// <summary>Multiply corresponding lanes with a scalar tail.</summary>
    /// <param name="left">First operand.</param>
    /// <param name="right">Second operand.</param>
    /// <param name="result">Destination.</param>
    /// <param name="vectorized">Whether to process full vectors.</param>
    private static void Multiply(ReadOnlySpan<long> left, ReadOnlySpan<long> right, Span<long> result, bool vectorized)
    {
        var lane = 0;
        if (vectorized)
        {
            for (; lane <= left.Length - Vector<long>.Count; lane += Vector<long>.Count)
            {
                (new Vector<long>(left[lane..]) * new Vector<long>(right[lane..])).CopyTo(result[lane..]);
            }
        }

        for (; lane < left.Length; lane++)
        {
            result[lane] = unchecked(left[lane] * right[lane]);
        }
    }
}
