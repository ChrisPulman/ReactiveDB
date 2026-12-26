// Copyright (c) 2019-2026 Chris Pulman and contributors. All rights reserved.
// Chris Pulman and contributors licenses this file to you under the MIT license.
// See the LICENSE file in the project root for full license information.

using System.Runtime.InteropServices;

namespace ReactiveDB;

/// <summary>Computes integer quotients and remainders on nullable lanes.</summary>
internal sealed partial class SqlComputedBatch
{
    /// <summary>Records a zero divisor without evaluating a filtered result.</summary>
    /// <param name="index">Result instruction.</param>
    /// <param name="word">Validity word.</param>
    /// <param name="bit">Physical lane bit.</param>
    private void DivisionError(int index, int word, ulong bit)
    {
        _divisionErrors ??= new ulong[_steps.Count * Words];
        _divisionErrors[(index * Words) + word] |= bit;
    }

    /// <summary>Applies the exact divisor policy to one zero lane.</summary>
    /// <param name="index">Result instruction.</param>
    /// <param name="strict">Whether zero raises an error.</param>
    /// <param name="mask">Result validity.</param>
    /// <param name="word">Validity word.</param>
    /// <param name="bit">Physical lane bit.</param>
    private void ExactZero(int index, bool strict, Span<ulong> mask, int word, ulong bit)
    {
        if (strict)
        {
            DivisionError(index, word, bit);
            return;
        }

        mask[word] &= ~bit;
    }

    /// <summary>Evaluates valid integer lanes and defers quotient overflow until the result is observed.</summary>
    /// <param name="index">Result instruction.</param>
    /// <param name="step">Integer quotient or remainder calculation.</param>
    /// <param name="values">Destination lanes shared with the floating point evaluator.</param>
    /// <param name="mask">Non-null lanes, cleared for zero divisors.</param>
    private void Quotients(int index, in SqlVectorizedPlan.Calculation step, Span<double> values, Span<ulong> mask)
    {
        var left = MemoryMarshal.Cast<double, long>(_values.AsSpan(step.Left * Capacity, values.Length));
        var right = MemoryMarshal.Cast<double, long>(_values.AsSpan(step.Right * Capacity, values.Length));
        var result = MemoryMarshal.Cast<double, long>(values);
        var remainder = step.Operation == "%";
        var minimum = step.Kind switch
        {
            SqlVectorizedKind.Int8 => sbyte.MinValue,
            SqlVectorizedKind.Int16 => short.MinValue,
            SqlVectorizedKind.Int32 => int.MinValue,
            _ => long.MinValue,
        };

        for (var lane = 0; lane < result.Length; lane++)
        {
            var word = lane / VectorColumns.BitsPerWord;
            var bit = 1UL << (lane % VectorColumns.BitsPerWord);
            if ((mask[word] & bit) == 0)
            {
                continue;
            }

            if (right[lane] == 0)
            {
                ExactZero(index, step.StrictArithmetic, mask, word, bit);
                continue;
            }

            if (right[lane] == -1)
            {
                if (remainder)
                {
                    result[lane] = 0;
                    continue;
                }

                if (left[lane] == minimum)
                {
                    _errors ??= new ulong[_steps.Count * Words];
                    _errors[(index * Words) + word] |= bit;
                    continue;
                }
            }

            result[lane] = remainder ? left[lane] % right[lane] : left[lane] / right[lane];
        }
    }
}
