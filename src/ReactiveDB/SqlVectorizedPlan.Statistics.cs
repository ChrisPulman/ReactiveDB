// Copyright (c) 2019-2026 Chris Pulman and contributors. All rights reserved.
// Chris Pulman and contributors licenses this file to you under the MIT license.
// See the LICENSE file in the project root for full license information.

using System.Buffers;

namespace ReactiveDB;

/// <summary>Lowers integer dispersion and paired statistics over a shared selection.</summary>
internal sealed partial class SqlVectorizedPlan
{
    /// <summary>Identifies COUNT(*). Lower slot numbers index the statistic descriptors.</summary>
    private const int RowSlot = -1;

    /// <summary>Input slots in SQL argument order. A missing second slot denotes dispersion.</summary>
    private List<(int First, int Second)>? _statistics;

    /// <summary>Shares moments across compatible outputs, including aliases.</summary>
    /// <param name="operation">Normalized operation.</param>
    /// <param name="reader">Bound argument selectors.</param>
    /// <param name="filter">Optional predicate applied to each argument.</param>
    /// <returns>Whether both arguments have supported batch representations.</returns>
    private bool Statistic(string operation, (object First, object? Second) reader, LocalFilter? filter)
    {
        var weighted = SqlPairedStats.IsWeighted(operation);
        var first = StatisticSlot(reader.First, filter, weighted);
        var second = reader.Second is null ? -1 : StatisticSlot(reader.Second, filter, weighted);
        if (first < 0 || (reader.Second is not null && second < 0))
        {
            return false;
        }

        if (_key >= 0)
        {
            _tupleSlots ??= [_key];
        }

        var descriptors = weighted ? _weighted ??= [] : _statistics ??= [];
        AddStatistic(operation, descriptors, (first, second));
        return true;
    }

    /// <summary>Shares one accumulator across statistics with the same input lanes.</summary>
    /// <param name="operation">Requested output.</param>
    /// <param name="descriptors">Descriptors for this reducer.</param>
    /// <param name="inputs">Bound argument slots.</param>
    private void AddStatistic(string operation, List<(int First, int Second)> descriptors, (int First, int Second) inputs)
    {
        var index = descriptors.IndexOf(inputs);
        if (index < 0)
        {
            index = descriptors.Count;
            descriptors.Add(inputs);
        }

        _items.Add((operation, RowSlot - 1 - index));
    }

    /// <summary>Accepts numeric lanes for weighted averages and 32-bit or smaller integers for exact products.</summary>
    /// <param name="reader">Direct column or computed aggregate argument.</param>
    /// <param name="filter">Optional local mask.</param>
    /// <param name="weighted">Whether the reducer uses floating-point products.</param>
    /// <returns>Physical or masked input slot, or a negative value for row execution.</returns>
    private int StatisticSlot(object reader, LocalFilter? filter, bool weighted)
    {
        var slot = ReductionSlot(reader, false, filter);
        if (slot < 0)
        {
            return -1;
        }

        var kind = _columns[slot].Kind;
        return kind != SqlVectorizedKind.Boolean && (weighted || kind is not (SqlVectorizedKind.Int64 or SqlVectorizedKind.Double))
            ? slot
            : -1;
    }

    /// <summary>Accumulates the current batch without retaining borrowed lanes.</summary>
    /// <param name="scan">Current scan.</param>
    /// <param name="run">Execution state.</param>
    /// <param name="selection">Outer selection.</param>
    /// <param name="token">Cancellation token.</param>
    private void ReduceStatistics(SqlVectorizedScan scan, Run run, ReadOnlyMemory<int>? selection, CancellationToken token)
    {
        if (_statistics is null)
        {
            return;
        }

        var states = run.StatisticBuffer(_statistics.Count);
        for (var index = 0; index < _statistics.Count; index++)
        {
            var (first, second) = _statistics[index];
            var input = new VectorBatch<long>(scan.Integers(first), selection);
            ref var state = ref states[index];
            if (second < 0)
            {
                var moments = SqlIntegerStatistics.Measure(input, token);
                state = new(state.X.Merge(moments), default, 0);
                continue;
            }

            var predictor = new VectorBatch<long>(scan.Integers(second), selection);
            state = state.Merge(SqlIntegerStatistics.Regress(predictor, input, token));
        }
    }

    /// <summary>Publishes a scalar dispersion result or a shared pair accumulator.</summary>
    /// <param name="run">Execution state.</param>
    /// <param name="operation">Output statistic.</param>
    /// <param name="slot">Encoded statistic index.</param>
    /// <param name="group">Group ordinal, zero for global reductions.</param>
    /// <returns>Projection input for SELECT and HAVING.</returns>
    private object? FinishStatistic(Run run, string operation, int slot, int group)
    {
        var index = RowSlot - 1 - slot;
        if (SqlPairedStats.IsWeighted(operation))
        {
            return run.Weighted![(group * _weighted!.Count) + index];
        }

        ref readonly var state = ref run.Statistics[(group * _statistics!.Count) + index];
        if (_statistics![index].Second >= 0)
        {
            return state;
        }

        return state.Count == 0 ? null : SqlDispersion.Finish(operation, state.Count, state.X.CenteredSquares);
    }

    /// <summary>Holds per-execution totals independently of the cached plan.</summary>
    private sealed partial class Run
    {
        /// <summary>Gets the current batch accumulators.</summary>
        internal IntegerRegression[] Statistics { get; private set; } = [];

        /// <summary>Ensures new group slots start empty and retains preceding batches.</summary>
        /// <param name="required">Number of live group and statistic pairs.</param>
        /// <returns>The rented accumulator storage.</returns>
        internal IntegerRegression[] StatisticBuffer(int required)
        {
            if (required <= Statistics.Length)
            {
                return Statistics;
            }

            var next = ArrayPool<IntegerRegression>.Shared.Rent(required);
            Statistics.AsSpan().CopyTo(next);
            next.AsSpan(Statistics.Length).Clear();
            if (Statistics.Length != 0)
            {
                ArrayPool<IntegerRegression>.Shared.Return(Statistics, clearArray: true);
            }

            Statistics = next;
            return next;
        }
    }
}
