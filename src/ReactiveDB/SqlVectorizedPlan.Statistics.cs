// Copyright (c) 2019-2026 Chris Pulman and contributors. All rights reserved.
// Chris Pulman and contributors licenses this file to you under the MIT license.
// See the LICENSE file in the project root for full license information.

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
    /// <returns>Whether the reduction can use exact integer totals.</returns>
    private bool Statistic(string operation, (object First, object? Second) reader, LocalFilter? filter)
    {
        if (_key >= 0 || SqlPairedStats.IsWeighted(operation))
        {
            return false;
        }

        var first = StatisticSlot(reader.First, filter);
        var second = reader.Second is null ? -1 : StatisticSlot(reader.Second, filter);
        if (first < 0 || (reader.Second is not null && second < 0))
        {
            return false;
        }

        _statistics ??= [];
        var index = _statistics.IndexOf((first, second));
        if (index < 0)
        {
            index = _statistics.Count;
            _statistics.Add((first, second));
        }

        _items.Add((operation, RowSlot - 1 - index));
        return true;
    }

    /// <summary>Restricts products to the signed 32-bit input domain before multiplication.</summary>
    /// <param name="reader">Direct table selector.</param>
    /// <param name="filter">Optional local mask.</param>
    /// <returns>Physical or masked input slot, or a negative value for row execution.</returns>
    private int StatisticSlot(object reader, LocalFilter? filter)
    {
        var slot = Slot(reader, true);
        if (slot < 0 || _columns[slot].Kind is not (SqlVectorizedKind.Int32 or SqlVectorizedKind.Int16 or SqlVectorizedKind.Int8 or SqlVectorizedKind.UInt16 or SqlVectorizedKind.UInt8))
        {
            return -1;
        }

        return filter is null ? slot : MaskSlot(filter, slot);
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

        var states = run.Statistics ??= new IntegerRegression[_statistics.Count];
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
    /// <returns>Projection input for SELECT and HAVING.</returns>
    private object? FinishStatistic(Run run, string operation, int slot)
    {
        var index = RowSlot - 1 - slot;
        ref readonly var state = ref run.Statistics![index];
        if (_statistics![index].Second >= 0)
        {
            return state;
        }

        return state.Count == 0 ? null : SqlDispersion.Finish(operation, state.Count, state.X.CenteredSquares);
    }

    /// <summary>Holds per-execution totals independently of the cached plan.</summary>
    private sealed partial class Run
    {
        /// <summary>Gets or sets the batch accumulators.</summary>
        internal IntegerRegression[]? Statistics { get; set; }
    }
}
