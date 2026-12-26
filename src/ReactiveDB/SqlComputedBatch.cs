// Copyright (c) 2019-2026 Chris Pulman and contributors. All rights reserved.
// Chris Pulman and contributors licenses this file to you under the MIT license.
// See the LICENSE file in the project root for full license information.

using System.Buffers;
using System.Runtime.InteropServices;

namespace ReactiveDB;

/// <summary>Owns arithmetic lanes for one scan enumeration. Results are boxed only on output.</summary>
internal sealed partial class SqlComputedBatch : IDisposable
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

    /// <summary>Second widening buffer for operations with two integral operands.</summary>
    private double[]? _widened;

    /// <summary>Deferred arithmetic failures, allocated only if an active lane overflows.</summary>
    private ulong[]? _errors;

    /// <summary>Deferred division failures for observed result lanes.</summary>
    private ulong[]? _divisionErrors;

    /// <summary>Initializes a new instance of the <see cref="SqlComputedBatch"/> class.</summary>
    /// <param name="steps">Operand and operator descriptors.</param>
    /// <param name="outputs">Result indices.</param>
    /// <param name="mode">Kernel mode.</param>
    /// <param name="fixedSlots">Number of decimal result buffers.</param>
    internal SqlComputedBatch(List<SqlVectorizedPlan.Calculation> steps, int[] outputs, VectorExecution mode, int fixedSlots)
    {
        _steps = steps;
        _outputs = outputs;
        _mode = mode;
        if (fixedSlots != 0)
        {
            _decimals = ArrayPool<decimal>.Shared.Rent(fixedSlots * Capacity);
        }

        _values = ArrayPool<double>.Shared.Rent(steps.Count * Capacity);
        _valid = ArrayPool<ulong>.Shared.Rent(steps.Count * Words);
    }

    /// <summary>Clears all query-local data before returning the rented buffers.</summary>
    public void Dispose()
    {
        if (_decimals is not null)
        {
            ArrayPool<decimal>.Shared.Return(_decimals, clearArray: true);
        }

        if (_widened is not null)
        {
            ArrayPool<double>.Shared.Return(_widened, clearArray: true);
        }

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
    /// <returns>The computed number or SQL null.</returns>
    internal object? Value(int output, int physical)
    {
        var step = _outputs[output] - 1;
        if (!IsValid(step, physical))
        {
            return null;
        }

        if (_steps[step].Fixed is { } shape)
        {
            return _decimals![(shape.Slot * Capacity) + physical];
        }

        var bits = BitConverter.DoubleToInt64Bits(_values[(step * Capacity) + physical]);
        return SqlVectorizedPlan.Box(bits, _steps[step].Kind!.Value);
    }

    /// <summary>Reads an unboxed computed ordering key from the current batch.</summary>
    /// <param name="step">Instruction index, complemented for the low word of a wide decimal.</param>
    /// <param name="physical">Physical source row position.</param>
    /// <returns>Validity and comparison bits, with zero bits for SQL null.</returns>
    internal (bool Valid, long Bits) OrderKey(int step, int physical)
    {
        var index = step < 0 ? ~step : step;
        if (!IsValid(index, physical))
        {
            return (false, 0L);
        }

        return _steps[index].Fixed is { } shape
            ? (true, shape.Key(_decimals![(shape.Slot * Capacity) + physical], step < 0))
            : (true, BitConverter.DoubleToInt64Bits(_values[(index * Capacity) + physical]));
    }

    /// <summary>Evaluates non-throwing arithmetic in physical order and intersects operand validity.</summary>
    /// <param name="scan">Filled scan inputs.</param>
    /// <param name="token">Cancellation between instructions.</param>
    internal void Evaluate(SqlVectorizedScan scan, CancellationToken token)
    {
        _errors.AsSpan().Clear();
        _divisionErrors.AsSpan().Clear();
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

            for (var word = 0; word < Words; word++)
            {
                mask[word] = _valid[(step.Left * Words) + word] & _valid[(step.Right * Words) + word];
            }

            if (step.Kind == SqlVectorizedKind.Double)
            {
                Floating(index, step, values, mask);
            }
            else if (step.Kind is null)
            {
                Decimals(index, step, count, mask);
            }
            else if (step.Operation is "//" or "%")
            {
                Quotients(index, step, values, mask);
            }
            else
            {
                Integers(index, step, values, mask);
            }

            if (_divisionErrors is not null)
            {
                Propagate(_divisionErrors, index, step);
            }

            if (_errors is not null)
            {
                Propagate(_errors, index, step);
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
            values.Fill(step.Kind is not null and not SqlVectorizedKind.Double ? BitConverter.Int64BitsToDouble(step.Integer) : step.Literal);
            mask.Fill(ulong.MaxValue);
            return;
        }

        if (step.Kind == SqlVectorizedKind.Double)
        {
            var column = scan.Doubles(step.Left);
            column.Values.Span.CopyTo(values);
            column.Validity!.Value.Span[..Words].CopyTo(mask);
            return;
        }

        var integers = scan.Integers(step.Left);
        integers.Validity!.Value.Span[..Words].CopyTo(mask);
        integers.Values.Span.CopyTo(MemoryMarshal.Cast<double, long>(values));
    }

    /// <summary>Checks the instruction validity bitmap at a physical row.</summary>
    /// <param name="step">Zero-based calculation index.</param>
    /// <param name="physical">Physical source row position.</param>
    /// <returns>Whether the computed value is non-null.</returns>
    /// <exception cref="OverflowException">The requested expression exceeded its signed range.</exception>
    /// <exception cref="DivideByZeroException">The requested expression divided by zero under its arithmetic settings.</exception>
    private bool IsValid(int step, int physical)
    {
        var word = (step * Words) + (physical / VectorColumns.BitsPerWord);
        var bit = 1UL << (physical % VectorColumns.BitsPerWord);
        if (_divisionErrors is not null && (_divisionErrors[word] & bit) != 0)
        {
            throw new DivideByZeroException();
        }

        if (_errors is not null && (_errors[word] & bit) != 0)
        {
            throw new OverflowException();
        }

        return (_valid[word] & bit) != 0;
    }
}
