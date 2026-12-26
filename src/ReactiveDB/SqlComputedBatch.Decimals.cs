// Copyright (c) 2019-2026 Chris Pulman and contributors. All rights reserved.
// Chris Pulman and contributors licenses this file to you under the MIT license.
// See the LICENSE file in the project root for full license information.

namespace ReactiveDB;

/// <summary>Evaluates bounded decimal projections without boxing intermediate values.</summary>
internal sealed partial class SqlComputedBatch
{
    /// <summary>Rented only for batches containing fixed-point results.</summary>
    private readonly decimal[]? _decimals;

    /// <summary>Chooses the zero rule for a floating result, including exact decimal quotients.</summary>
    /// <param name="step">Bound division or remainder.</param>
    /// <param name="exactQuotient">Whether both quotient inputs are exact.</param>
    /// <returns>Whether an observed zero divisor raises an error.</returns>
    private static bool RejectZero(in SqlVectorizedPlan.Calculation step, bool exactQuotient) =>
        (step.Operation == "//" && step.StrictArithmetic) || (!exactQuotient && !step.IeeeFloatingPointOps);

    /// <summary>Reads an integer, literal or prior exact result.</summary>
    /// <param name="index">Operand instruction.</param>
    /// <param name="lane">Physical row.</param>
    /// <returns>Exact operand.</returns>
    private decimal Exact(int index, int lane)
    {
        var step = _steps[index];
        if (step.Fixed is not { } shape)
        {
            return BitConverter.DoubleToInt64Bits(_values[(index * Capacity) + lane]);
        }

        return step.Operation is null ? shape.Value : _decimals![(shape.Slot * Capacity) + lane];
    }

    /// <summary>Computes fixed-point fields at their proven scale.</summary>
    /// <param name="index">Result instruction.</param>
    /// <param name="step">Bound decimal instruction.</param>
    /// <param name="count">Number of physical input rows.</param>
    /// <param name="mask">Result validity.</param>
    private void Decimals(int index, in SqlVectorizedPlan.Calculation step, int count, Span<ulong> mask)
    {
        var result = _decimals.AsSpan(step.Fixed!.Slot * Capacity, count);
        var zero = step.Fixed!.Value;
        for (var lane = 0; lane < count; lane++)
        {
            var word = lane / VectorColumns.BitsPerWord;
            var bit = 1UL << (lane % VectorColumns.BitsPerWord);
            if ((mask[word] & bit) == 0)
            {
                continue;
            }

            var left = Exact(step.Left, lane);
            var right = Exact(step.Right, lane);
            if (step.Operation == "%" && right == 0)
            {
                ExactZero(index, step.StrictArithmetic, mask, word, bit);
                continue;
            }

            var value = step.Operation switch
            {
                "+" => left + right,
                "-" => left - right,
                "*" => left * right,
                _ => (left % right) + zero,
            };
            result[lane] = value == 0 ? zero : value;
        }
    }

    /// <summary>Promotes mixed numeric operands and handles exact zero divisors for decimal integer division.</summary>
    /// <param name="index">Result instruction.</param>
    /// <param name="step">Floating result instruction.</param>
    /// <param name="values">Destination lanes.</param>
    /// <param name="mask">Result validity.</param>
    private void Floating(int index, in SqlVectorizedPlan.Calculation step, Span<double> values, Span<ulong> mask)
    {
        var left = Promote(step.Left, values, false);
        var right = Promote(step.Right, values, left.Overlaps(values));
        if (step.Operation is "/" or "//" or "%")
        {
            var exactQuotient = step.Operation == "//" && _steps[step.Left].Kind != SqlVectorizedKind.Double && _steps[step.Right].Kind != SqlVectorizedKind.Double;
            var fail = RejectZero(step, exactQuotient);
            if (fail || exactQuotient)
            {
                FloatingZeros(index, right, mask, fail);
            }
        }

        SqlComputedKernel.Evaluate(left, right, values, step.Operation!, _mode);
    }

    /// <summary>Defers zero division errors or clears exact quotient validity.</summary>
    /// <param name="index">Result instruction.</param>
    /// <param name="right">Divisor lanes.</param>
    /// <param name="mask">Non-null result lanes.</param>
    /// <param name="fail">Whether zero raises an error.</param>
    private void FloatingZeros(int index, ReadOnlySpan<double> right, Span<ulong> mask, bool fail)
    {
        for (var lane = 0; lane < right.Length; lane++)
        {
            var word = lane / VectorColumns.BitsPerWord;
            var bit = 1UL << (lane % VectorColumns.BitsPerWord);
            if (right[lane] != 0 || (mask[word] & bit) == 0)
            {
                continue;
            }

            ExactZero(index, fail, mask, word, bit);
        }
    }
}
