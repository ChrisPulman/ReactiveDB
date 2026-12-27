// Copyright (c) 2019-2026 Chris Pulman and contributors. All rights reserved.
// Chris Pulman and contributors licenses this file to you under the MIT license.
// See the LICENSE file in the project root for full license information.

using System.Buffers;

namespace ReactiveDB;

/// <summary>Reduces disjoint morsels of one table on several workers and merges their states.</summary>
internal sealed partial class SqlVectorizedPlan
{
    /// <summary>Records that one worker claims at a time. The array of references stays below the large object threshold.</summary>
    private const int MorselRows = 4 * SqlVectorizedScan.Capacity;

    /// <summary>Gets the workers of a global reduction, or one for the serial path.</summary>
    internal int Workers { get; private set; } = 1;

    /// <summary>Gets the worker states merged into the result, for EXPLAIN ANALYZE.</summary>
    internal SqlExplainCounter MergedStates { get; } = new();

    /// <summary>Selects the parallel path when every state can merge without changing a result or an error.</summary>
    /// <param name="limits">Statement settings.</param>
    /// <remarks>Integer sums are exact and extrema do not depend on the order, so any partition gives the serial result.
    /// DOUBLE sums depend on the order, and a finite byte budget does not cover the buffers of several workers.</remarks>
    internal void Parallelize(SqlStatementLimits limits)
    {
        if (limits.QueryMemoryBytes == long.MaxValue && _key < 0 && _steps is null && _localFilters is null && _distinct is null && _items.TrueForAll(Merges))
        {
            Workers = limits.AggregateWorkers;
        }
    }

    /// <summary>Reads morsels in order, reduces them on the workers and merges every worker state.</summary>
    /// <param name="source">Table records.</param>
    /// <param name="token">Cancels between records and kernel chunks.</param>
    /// <returns>The single result row.</returns>
    internal async ValueTask<List<object?[]>> ExecuteParallelAsync(IAsyncEnumerable<SqlRecord> source, CancellationToken token)
    {
        token.ThrowIfCancellationRequested();
        var workers = new Worker[Workers];
        for (var index = 0; index < workers.Length; index++)
        {
            workers[index] = new(this);
        }

        try
        {
            await ReduceAsync(source, workers, token).ConfigureAwait(false);
            var merged = Merge(workers);
            return [Finish(merged, merged.Rows, null, 0)];
        }
        finally
        {
            Array.ForEach(workers, static worker => worker.Dispose());
        }
    }

    /// <summary>Gives the records to the workers in morsels until the source ends.</summary>
    /// <param name="source">Table records.</param>
    /// <param name="workers">Workers that own the partial states.</param>
    /// <param name="token">Cancels between records and kernel chunks.</param>
    /// <returns>Completion of all morsels.</returns>
    private static async ValueTask ReduceAsync(IAsyncEnumerable<SqlRecord> source, Worker[] workers, CancellationToken token)
    {
        await using var cursor = source.GetAsyncEnumerator(token);
        var options = new ParallelOptions { MaxDegreeOfParallelism = workers.Length, CancellationToken = token };
        Action<int> reduce = index => workers[index].Reduce(token);
        bool more;
        do
        {
            var filled = 0;
            do
            {
                more = await workers[filled].FillAsync(cursor, token).ConfigureAwait(false);
                filled++;
            }
            while (more && filled < workers.Length);

            _ = Parallel.For(0, filled, options, reduce);
        }
        while (more);
    }

    /// <summary>Checks that partial states of one output combine exactly.</summary>
    /// <param name="item">Aggregate and its input slot.</param>
    /// <returns>Whether the output is a row count or a numeric reduction over integer lanes.</returns>
    private bool Merges((string Operation, int Slot) item) =>
        item.Slot == RowSlot || (item.Slot >= 0 && _reduced[item.Slot] && _columns[item.Slot].Kind != SqlVectorizedKind.Double);

    /// <summary>Merges all worker states, including the empty states of workers without input.</summary>
    /// <param name="workers">Completed workers.</param>
    /// <returns>The state of the first worker, extended by the others.</returns>
    private Run Merge(Worker[] workers)
    {
        var target = workers[0].Run;
        MergedStates.Add(1);
        foreach (var worker in workers.AsSpan(1))
        {
            target.Rows += worker.Run.Rows;
            for (var slot = 0; slot < target.Integers.Length; slot++)
            {
                target.Integers[slot].Merge(worker.Run.Integers[slot]);
            }

            MergedStates.Add(1);
        }

        return target;
    }

    /// <summary>Owns the records, column buffers and aggregate state of one worker.</summary>
    private sealed class Worker : IDisposable
    {
        /// <summary>Plan that filters and reduces the records.</summary>
        private readonly SqlVectorizedPlan _plan;

        /// <summary>Initializes a new instance of the <see cref="Worker"/> class.</summary>
        /// <param name="plan">Eligible plan.</param>
        internal Worker(SqlVectorizedPlan plan)
        {
            _plan = plan;
            Scan = new([.. plan._columns]);
            Run = new(plan._columns.Count, plan._buffers, false, plan._filter is not null, false);
            Records = ArrayPool<SqlRecord>.Shared.Rent(MorselRows);
        }

        /// <summary>Gets the reusable column batch.</summary>
        internal SqlVectorizedScan Scan { get; }

        /// <summary>Gets the partial aggregate state.</summary>
        internal Run Run { get; }

        /// <summary>Gets the claimed records.</summary>
        internal SqlRecord[] Records { get; }

        /// <summary>Gets the number of claimed records.</summary>
        internal int Count { get; private set; }

        /// <inheritdoc/>
        public void Dispose()
        {
            ArrayPool<SqlRecord>.Shared.Return(Records, clearArray: true);
            Run.Dispose();
            Scan.Dispose();
        }

        /// <summary>Filters and reduces the claimed records.</summary>
        /// <param name="token">Cancels between chunks.</param>
        internal void Reduce(CancellationToken token)
        {
            for (var start = 0; start < Count; start += SqlVectorizedScan.Capacity)
            {
                Scan.Load(Records.AsSpan(start, Math.Min(SqlVectorizedScan.Capacity, Count - start)));
                _plan.Accumulate(Scan, Run, null, token);
            }
        }

        /// <summary>Claims the next morsel.</summary>
        /// <param name="cursor">Record source, read by one worker at a time.</param>
        /// <param name="token">Cancels between records.</param>
        /// <returns>Whether the morsel is full, so more records may follow.</returns>
        internal async ValueTask<bool> FillAsync(IAsyncEnumerator<SqlRecord> cursor, CancellationToken token)
        {
            Count = 0;
            while (Count < MorselRows && await cursor.MoveNextAsync().ConfigureAwait(false))
            {
                token.ThrowIfCancellationRequested();
                Records[Count] = cursor.Current;
                Count++;
            }

            return Count == MorselRows;
        }
    }
}
