// Copyright (c) 2019-2026 Chris Pulman and contributors. All rights reserved.
// Chris Pulman and contributors licenses this file to you under the MIT license.
// See the LICENSE file in the project root for full license information.

namespace ReactiveDB;

/// <summary>Accumulates exact statistics by the group ordinals shared by each selected batch.</summary>
internal sealed partial class SqlVectorizedPlan
{
    /// <summary>Adds one valid signed or unsigned 32-bit lane to the exact totals.</summary>
    /// <param name="prior">Prior group moments.</param>
    /// <param name="value">Non-null lane.</param>
    /// <returns>Updated totals.</returns>
    private static IntegerMoments AppendMoment(in IntegerMoments prior, long value) =>
        new(prior.Count + 1, prior.Sum + value, prior.SumSquares + Math.BigMul(value, value));

    /// <summary>Extends the group-major state only when new keys require more space.</summary>
    /// <param name="scan">Current typed columns.</param>
    /// <param name="run">Per-execution state.</param>
    /// <param name="selection">Qualifying physical rows.</param>
    /// <param name="token">Processing cancellation.</param>
    private void ReduceGroupedStatistics(SqlVectorizedScan scan, Run run, ReadOnlyMemory<int>? selection, CancellationToken token)
    {
        var tuples = run.Tuples!;
        var width = _statistics!.Count;
        var required = checked(tuples.Keys.Count * width);
        var states = run.StatisticBuffer(required);

        var groups = new VectorBatch<long>(GroupKeys(scan, run), selection);
        for (var index = 0; index < width; index++)
        {
            var (first, second) = _statistics[index];
            var input = new VectorBatch<long>(scan.Integers(first), selection);
            var predictor = second < 0 ? default : new VectorBatch<long>(scan.Integers(second), selection);
            for (var lane = 0; lane < input.Count; lane++)
            {
                VectorOperators.CheckChunk(lane, token);
                if (!input.TryRead(lane, out var value))
                {
                    continue;
                }

                _ = groups.TryRead(lane, out var group);
                ref var state = ref states[((int)group * width) + index];
                if (second < 0)
                {
                    state = new(AppendMoment(state.X, value), default, 0);
                }
                else if (predictor.TryRead(lane, out var x))
                {
                    state = new(AppendMoment(state.X, x), AppendMoment(state.Y, value), state.SumProducts + Math.BigMul(x, value));
                }
            }
        }
    }
}
