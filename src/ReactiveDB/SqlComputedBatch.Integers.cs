// Copyright (c) 2019-2026 Chris Pulman and contributors. All rights reserved.
// Chris Pulman and contributors licenses this file to you under the MIT license.
// See the LICENSE file in the project root for full license information.

using System.Buffers;
using System.Runtime.InteropServices;

namespace ReactiveDB;

/// <summary>Computes integer expressions without rounding before a floating point operation.</summary>
internal sealed partial class SqlComputedBatch
{
    /// <summary>Checks sign changes for sums and differences and the full product for multiplication.</summary>
    /// <param name="left">First signed input.</param>
    /// <param name="right">Second signed input.</param>
    /// <param name="result">Wrapping integer result.</param>
    /// <param name="operation">Arithmetic operator.</param>
    /// <returns>Whether the mathematical result exceeds signed 64-bit bounds.</returns>
    private static bool Overflow(long left, long right, long result, string operation) => operation switch
    {
        "+" => ((left ^ result) & (right ^ result)) < 0,
        "-" => ((left ^ right) & (left ^ result)) < 0,
        _ => (Int128)left * right != result,
    };

    /// <summary>Preserves errors in evaluated subexpressions even if the other operand is null.</summary>
    /// <param name="errors">Current error bitmap.</param>
    /// <param name="index">Parent instruction.</param>
    /// <param name="step">Operation with two inputs.</param>
    private static void Propagate(ulong[] errors, int index, in SqlVectorizedPlan.Calculation step)
    {
        for (var word = 0; word < Words; word++)
        {
            errors[(index * Words) + word] |= errors[(step.Left * Words) + word] | errors[(step.Right * Words) + word];
        }
    }

    /// <summary>Widens integer lanes without overwriting inputs shared by other expressions.</summary>
    /// <param name="index">Child instruction.</param>
    /// <param name="output">Current result buffer, reusable until the kernel writes each lane.</param>
    /// <param name="occupied">Whether the other operand already uses the output buffer.</param>
    /// <returns>Floating point operand.</returns>
    private ReadOnlySpan<double> Promote(int index, Span<double> output, bool occupied)
    {
        var values = _values.AsSpan(index * Capacity, output.Length);
        if (_steps[index].Kind is null && _steps[index].Operation is not null)
        {
            var source = _decimals.AsSpan(_steps[index].Fixed!.Slot * Capacity, output.Length);
            for (var lane = 0; lane < values.Length; lane++)
            {
                values[lane] = (double)source[lane];
            }
        }

        if (_steps[index].Kind is null or SqlVectorizedKind.Double)
        {
            return values;
        }

        var target = occupied ? (_widened ??= ArrayPool<double>.Shared.Rent(Capacity)).AsSpan(0, output.Length) : output;
        var integers = MemoryMarshal.Cast<double, long>(values);
        for (var lane = 0; lane < integers.Length; lane++)
        {
            target[lane] = integers[lane];
        }

        return target;
    }

    /// <summary>Records failures without throwing for filtered rows or skipped output positions.</summary>
    /// <param name="index">Result instruction.</param>
    /// <param name="step">Integer calculation.</param>
    /// <param name="values">Destination lanes shared with the floating point evaluator.</param>
    /// <param name="mask">Non-null lanes.</param>
    private void Integers(int index, in SqlVectorizedPlan.Calculation step, Span<double> values, ReadOnlySpan<ulong> mask)
    {
        var left = MemoryMarshal.Cast<double, long>(_values.AsSpan(step.Left * Capacity, values.Length));
        var right = MemoryMarshal.Cast<double, long>(_values.AsSpan(step.Right * Capacity, values.Length));
        var result = MemoryMarshal.Cast<double, long>(values);
        SqlIntegerKernel.Evaluate(left, right, result, step.Operation!, _mode);
        for (var lane = 0; lane < result.Length; lane++)
        {
            var overflow = step.Kind == SqlVectorizedKind.Int32
                ? result[lane] != (int)result[lane]
                : Overflow(left[lane], right[lane], result[lane], step.Operation!);
            if (!overflow)
            {
                continue;
            }

            var word = lane / VectorColumns.BitsPerWord;
            var bit = 1UL << (lane % VectorColumns.BitsPerWord);
            if ((mask[word] & bit) == 0)
            {
                continue;
            }

            _errors ??= new ulong[_steps.Count * Words];
            _errors[(index * Words) + word] |= bit;
        }
    }
}
