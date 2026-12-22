// Copyright (c) 2019-2026 Chris Pulman and contributors. All rights reserved.
// Chris Pulman and contributors licenses this file to you under the MIT license.
// See the LICENSE file in the project root for full license information.

using System.Globalization;

namespace ReactiveDB;

/// <summary>Vector DOUBLE comparisons with SQL decimal normalization near the comparison boundary.</summary>
internal sealed class SqlDoublePredicateFilter
{
    /// <summary>Relative interval wider than DOUBLE to decimal rounding.</summary>
    private const double RelativeBoundary = 1e-13;

    /// <summary>Absolute interval wider than decimal underflow rounding.</summary>
    private const double AbsoluteBoundary = 1e-27;

    /// <summary>Literal in the finite SQL comparison domain.</summary>
    private readonly decimal _decimal;

    /// <summary>Whether the original literal is a decimal at a floating boundary.</summary>
    private readonly bool _exact;

    /// <summary>Whether the floating literal requires comparison outside the decimal domain.</summary>
    private readonly bool _outside;

    /// <summary>Binary approximation used by the vector comparison.</summary>
    private readonly double _target;

    /// <summary>Conservative boundary covering decimal conversion rounding and decimal underflow.</summary>
    private readonly double _boundary;

    /// <summary>Initializes a new instance of the <see cref="SqlDoublePredicateFilter"/> class.</summary>
    /// <param name="constant">SQL numeric literal.</param>
    internal SqlDoublePredicateFilter(object constant)
    {
        _target = Convert.ToDouble(constant, CultureInfo.InvariantCulture);
        _exact = constant is decimal;
        _outside = constant is double && (Outside(_target) || SqlNumericKeys.Tiny(_target));
        _decimal = _outside || double.IsNaN(_target) ? 0 : Convert.ToDecimal(constant, CultureInfo.InvariantCulture);

        // Cover the coarser .NET 10 conversion and underflow at the smallest decimal scale on both runtimes.
        _boundary = Math.Max(Math.Abs(_target) * RelativeBoundary, AbsoluteBoundary);
    }

    /// <summary>Filters a batch, preserving physical order and SQL null semantics.</summary>
    /// <param name="batch">Candidate rows.</param>
    /// <param name="comparison">Requested comparison.</param>
    /// <param name="mode">Scalar reference or vector execution.</param>
    /// <param name="destination">Selected physical rows.</param>
    /// <param name="token">Cancellation token.</param>
    /// <returns>Number of selected rows.</returns>
    internal int Filter(in VectorBatch<double> batch, VectorComparison comparison, VectorExecution mode, Span<int> destination, CancellationToken token)
    {
        var count = 0;
        Span<double> values = stackalloc double[VectorKernels.ChunkLength];
        Span<ulong> validity = stackalloc ulong[VectorKernels.ChunkWords];
        Span<ulong> matches = stackalloc ulong[VectorKernels.ChunkWords];
        for (var start = 0; start < batch.Count; start += VectorKernels.ChunkLength)
        {
            token.ThrowIfCancellationRequested();
            var length = VectorKernels.Gather(batch, start, values, validity);
            if (mode == VectorExecution.Vector)
            {
                DoubleVectorKernel.Compare(values[..length], validity, comparison, _target, matches);
            }
            else
            {
                matches.Clear();
            }

            Correct(values[..length], validity, matches, comparison, mode);
            count = VectorKernels.Emit(batch, start, matches[..((length + VectorColumns.BitsPerWord - 1) / VectorColumns.BitsPerWord)], destination, count);
        }

        return count;
    }

    /// <summary>Detects values outside the safe decimal conversion range.</summary>
    /// <param name="value">Floating operand.</param>
    /// <returns>Whether comparison needs the floating domain.</returns>
    private static bool Outside(double value) => value <= (double)decimal.MinValue || value >= (double)decimal.MaxValue;

    /// <summary>Corrects close binary values using the row engine's numeric comparison.</summary>
    /// <param name="values">Contiguous candidate values.</param>
    /// <param name="validity">Non-null lane bits.</param>
    /// <param name="matches">Vector comparison result.</param>
    /// <param name="comparison">Requested comparison.</param>
    /// <param name="mode">Scalar reference or vector execution.</param>
    private void Correct(ReadOnlySpan<double> values, ReadOnlySpan<ulong> validity, Span<ulong> matches, VectorComparison comparison, VectorExecution mode)
    {
        for (var lane = 0; lane < values.Length; lane++)
        {
            if (!VectorKernels.IsValid(validity, lane) || (mode == VectorExecution.Vector && !(Math.Abs(values[lane] - _target) <= _boundary)))
            {
                continue;
            }

            var word = lane / VectorColumns.BitsPerWord;
            var bit = 1UL << (lane % VectorColumns.BitsPerWord);
            if (VectorKernels.Matches(Order(values[lane]), comparison))
            {
                matches[word] |= bit;
            }
            else
            {
                matches[word] &= ~bit;
            }
        }
    }

    /// <summary>Compares a typed lane without boxing using the row engine's numeric domains.</summary>
    /// <param name="value">Non-null lane.</param>
    /// <returns>SQL numeric order relative to the literal.</returns>
    private int Order(double value)
    {
        var order = DoubleVectorKernel.Order(value, _target);
        if (double.IsNaN(value) || double.IsNaN(_target))
        {
            return order;
        }

        if (Outside(value) || _outside || SqlNumericKeys.Tiny(value))
        {
            return order == 0 && _exact ? Math.Sign(value) : order;
        }

        return ((decimal)value).CompareTo(_decimal);
    }
}
