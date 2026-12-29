// Copyright (c) 2019-2026 Chris Pulman and contributors. All rights reserved.
// Chris Pulman and contributors licenses this file to you under the MIT license.
// See the LICENSE file in the project root for full license information.

namespace ReactiveDB;

/// <summary>Vector DOUBLE comparisons with an exact SQL constant.</summary>
internal sealed class SqlDoublePredicateFilter
{
    /// <summary>The double next to the constant.</summary>
    private readonly double _target;

    /// <summary>Order of the target relative to the constant, which is zero when they are equal.</summary>
    private readonly int _order;

    /// <summary>Initializes a new instance of the <see cref="SqlDoublePredicateFilter"/> class.</summary>
    /// <param name="constant">SQL numeric literal.</param>
    internal SqlDoublePredicateFilter(object constant) => (_target, _order) = SqlRealNumber.Locate(constant);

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
                Compare(values[..length], validity, comparison, matches);
            }
            else
            {
                CompareLanes(values[..length], validity, comparison, matches);
            }

            count = VectorKernels.Emit(batch, start, matches[..((length + VectorColumns.BitsPerWord - 1) / VectorColumns.BitsPerWord)], destination, count);
        }

        return count;
    }

    /// <summary>Compares vector lanes with the target after moving the boundary off a constant that no double equals.</summary>
    /// <param name="values">Contiguous candidate values.</param>
    /// <param name="validity">Non-null lane bits.</param>
    /// <param name="comparison">Requested comparison.</param>
    /// <param name="matches">Cleared and filled comparison result.</param>
    private void Compare(ReadOnlySpan<double> values, ReadOnlySpan<ulong> validity, VectorComparison comparison, Span<ulong> matches)
    {
        if (_order != 0 && comparison is (VectorComparison.Equal or VectorComparison.NotEqual))
        {
            CompareLanes(values, validity, comparison, matches);
            return;
        }

        DoubleVectorKernel.Compare(values, validity, Bound(comparison), _target, matches);
    }

    /// <summary>Includes or excludes the target in a range comparison when it only borders the constant.</summary>
    /// <param name="comparison">Requested comparison.</param>
    /// <returns>Equivalent comparison with the target.</returns>
    private VectorComparison Bound(VectorComparison comparison) => (_order, comparison) switch
    {
        (< 0, VectorComparison.Less) => VectorComparison.LessOrEqual,
        (< 0, VectorComparison.GreaterOrEqual) => VectorComparison.Greater,
        (> 0, VectorComparison.LessOrEqual) => VectorComparison.Less,
        (> 0, VectorComparison.Greater) => VectorComparison.GreaterOrEqual,
        _ => comparison,
    };

    /// <summary>Compares each lane with the row engine's numeric order.</summary>
    /// <param name="values">Contiguous candidate values.</param>
    /// <param name="validity">Non-null lane bits.</param>
    /// <param name="comparison">Requested comparison.</param>
    /// <param name="matches">Cleared and filled comparison result.</param>
    private void CompareLanes(ReadOnlySpan<double> values, ReadOnlySpan<ulong> validity, VectorComparison comparison, Span<ulong> matches)
    {
        matches.Clear();
        for (var lane = 0; lane < values.Length; lane++)
        {
            if (VectorKernels.IsValid(validity, lane) && VectorKernels.Matches(Order(values[lane]), comparison))
            {
                VectorKernels.Set(matches, lane);
            }
        }
    }

    /// <summary>Compares a typed lane without boxing.</summary>
    /// <param name="value">Non-null lane.</param>
    /// <returns>SQL numeric order relative to the constant.</returns>
    private int Order(double value)
    {
        var order = DoubleVectorKernel.Order(value, _target);
        return order == 0 ? _order : order;
    }
}
