// Copyright (c) 2019-2026 Chris Pulman and contributors. All rights reserved.
// Chris Pulman and contributors licenses this file to you under the MIT license.
// See the LICENSE file in the project root for full license information.

using System.Buffers;

namespace ReactiveDB;

/// <summary>Owns arithmetic lanes for one scan enumeration. Results are boxed only on output.</summary>
internal sealed class SqlComputedBatch : IDisposable
{
    /// <summary>Number of physical lanes reserved for each value.</summary>
    private const int Capacity = SqlVectorizedScan.Capacity;

    /// <summary>Validity words in a lane buffer.</summary>
    private const int Words = Capacity / VectorColumns.BitsPerWord;

    /// <summary>Bound operations in evaluation order.</summary>
    private readonly List<SqlVectorizedPlan.Calculation> _steps;

    /// <summary>One-based instruction numbers for computed outputs.</summary>
    private readonly int[] _outputs;

    /// <summary>Kernel selection for this query.</summary>
    private readonly VectorExecution _mode;

    /// <summary>Per-instruction numeric scratch space.</summary>
    private readonly double[] _values;

    /// <summary>Non-null bits indexed by instruction and physical source position.</summary>
    private readonly ulong[] _valid;

    /// <summary>Initializes a new instance of the <see cref="SqlComputedBatch"/> class.</summary>
    /// <param name="steps">Operand and operator descriptors.</param>
    /// <param name="outputs">Result indices.</param>
    /// <param name="mode">Kernel mode.</param>
    internal SqlComputedBatch(List<SqlVectorizedPlan.Calculation> steps, int[] outputs, VectorExecution mode)
    {
        _steps = steps;
        _outputs = outputs;
        _mode = mode;
        _values = ArrayPool<double>.Shared.Rent(steps.Count * Capacity);
        _valid = ArrayPool<ulong>.Shared.Rent(steps.Count * Words);
    }

    /// <summary>Clears all query-local data before returning the rented buffers.</summary>
    public void Dispose()
    {
        ArrayPool<double>.Shared.Return(_values, clearArray: true);
        ArrayPool<ulong>.Shared.Return(_valid, clearArray: true);
    }

    /// <summary>Checks whether an output uses a calculated result.</summary>
    /// <param name="output">Projected column index.</param>
    /// <returns>Whether an instruction supplies this output.</returns>
    internal bool IsComputed(int output) => _outputs[output] != 0;

    /// <summary>Returns an independently owned scalar from the current batch.</summary>
    /// <param name="output">Output column.</param>
    /// <param name="physical">Physical row.</param>
    /// <returns>The computed double or SQL null.</returns>
    internal object? Value(int output, int physical)
    {
        var step = _outputs[output] - 1;
        return IsValid(step, physical) ? _values[(step * Capacity) + physical] : null;
    }

    /// <summary>Reads an unboxed computed ordering key from the current batch.</summary>
    /// <param name="step">Zero-based calculation index.</param>
    /// <param name="physical">Physical source row position.</param>
    /// <returns>Validity and raw IEEE double bits, with zero bits for SQL null.</returns>
    internal (bool Valid, long Bits) OrderKey(int step, int physical)
    {
        var valid = IsValid(step, physical);
        return (valid, valid ? BitConverter.DoubleToInt64Bits(_values[(step * Capacity) + physical]) : 0L);
    }

    /// <summary>Evaluates non-throwing arithmetic in physical order and intersects operand validity.</summary>
    /// <param name="scan">Filled scan inputs.</param>
    /// <param name="token">Cancellation between instructions.</param>
    internal void Evaluate(SqlVectorizedScan scan, CancellationToken token)
    {
        var count = scan.Count;
        for (var index = 0; index < _steps.Count; index++)
        {
            token.ThrowIfCancellationRequested();
            var step = _steps[index];
            var values = _values.AsSpan(index * Capacity, count);
            var mask = _valid.AsSpan(index * Words, Words);
            if (step.Operation is null)
            {
                Load(scan, step, values, mask);
                continue;
            }

            var left = _values.AsSpan(step.Left * Capacity, count);
            var right = _values.AsSpan(step.Right * Capacity, count);
            SqlComputedKernel.Evaluate(left, right, values, step.Operation, _mode);
            for (var word = 0; word < Words; word++)
            {
                mask[word] = _valid[(step.Left * Words) + word] & _valid[(step.Right * Words) + word];
            }
        }
    }

    /// <summary>Loads a constant or stored numeric input without boxing individual cells.</summary>
    /// <param name="scan">Current typed input.</param>
    /// <param name="step">Source descriptor.</param>
    /// <param name="values">Numeric destination.</param>
    /// <param name="mask">Non-null bitmap.</param>
    private static void Load(SqlVectorizedScan scan, in SqlVectorizedPlan.Calculation step, Span<double> values, Span<ulong> mask)
    {
        if (step.Left < 0)
        {
            values.Fill(step.Literal);
            mask.Fill(ulong.MaxValue);
            return;
        }

        if (step.Floating)
        {
            var column = scan.Doubles(step.Left);
            column.Values.Span.CopyTo(values);
            column.Validity!.Value.Span[..Words].CopyTo(mask);
            return;
        }

        var integers = scan.Integers(step.Left);
        integers.Validity!.Value.Span[..Words].CopyTo(mask);
        var source = integers.Values.Span;
        for (var lane = 0; lane < source.Length; lane++)
        {
            values[lane] = source[lane];
        }
    }

    /// <summary>Checks the instruction validity bitmap at a physical row.</summary>
    /// <param name="step">Zero-based calculation index.</param>
    /// <param name="physical">Physical source row position.</param>
    /// <returns>Whether the computed value is non-null.</returns>
    private bool IsValid(int step, int physical)
    {
        var word = _valid[(step * Words) + (physical / VectorColumns.BitsPerWord)];
        return (word & (1UL << (physical % VectorColumns.BitsPerWord))) != 0;
    }
}
