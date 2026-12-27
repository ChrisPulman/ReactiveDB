// Copyright (c) 2019-2026 Chris Pulman and contributors. All rights reserved.
// Chris Pulman and contributors licenses this file to you under the MIT license.
// See the LICENSE file in the project root for full license information.

namespace ReactiveDB;

/// <summary>Partitions grouped inputs into packed spill blocks under a finite byte budget.</summary>
internal sealed partial class SqlAggregate<T>
{
    /// <summary>Reductions whose replay state has bounded storage.</summary>
    private static readonly HashSet<string> SpillOperations = new(
        [CountOperation, "SUM", AverageOperation, "MIN", "MAX", FirstOperation, LastOperation, "ANY_VALUE", AllOperation, "BOOL_OR"],
        StringComparer.Ordinal);

    /// <summary>Spills a single complete grouping set, including normalized GROUP BY ALL.</summary>
    /// <param name="source">Original rows.</param>
    /// <param name="filter">Optional row predicate.</param>
    /// <param name="compare">Bound SQL comparison.</param>
    /// <param name="sink">Optional output consumer.</param>
    /// <param name="token">Statement cancellation.</param>
    /// <returns>Completed group outputs.</returns>
    /// <exception cref="InvalidOperationException">The grouping sets cannot use grouped replay.</exception>
    private ValueTask<List<Dictionary<string, object?>>> ReduceSetsAsync(
        IAsyncEnumerable<T> source,
        Func<T, bool?>? filter,
        Comparison<object?> compare,
        Action<Dictionary<string, object?>>? sink,
        CancellationToken token)
    {
        if (SqlStatementLimits.Resources is not { } resources)
        {
            return ScanSetsAsync(source, filter, compare, sink, token);
        }

        if (_sets!.Length != 1 || _keys.Count == 0)
        {
            throw new InvalidOperationException("Grouping sets cannot spill under query_memory_bytes.");
        }

        return SpillGroupsAsync(source, filter, compare, sink, resources, token);
    }

    /// <summary>Accumulates bounded groups without changing input order within any group.</summary>
    /// <param name="source">Original rows.</param>
    /// <param name="filter">Outer predicate, evaluated once.</param>
    /// <param name="compare">Bound value comparison.</param>
    /// <param name="sink">Optional completed output consumer.</param>
    /// <param name="resources">Statement resource account.</param>
    /// <param name="token">Statement cancellation.</param>
    /// <returns>Completed outputs in first-appearance order.</returns>
    private async ValueTask<List<Dictionary<string, object?>>> SpillGroupsAsync(
        IAsyncEnumerable<T> source,
        Func<T, bool?>? filter,
        Comparison<object?> compare,
        Action<Dictionary<string, object?>>? sink,
        SqlQueryResources resources,
        CancellationToken token)
    {
        ValidateSpillAggregates();
        using var execution = new GroupSpillExecution(this, resources, compare, token);
        execution.ReserveWorkspace();
        await execution.PartitionAsync(source, filter).ConfigureAwait(false);
        execution.Reduce();
        return await execution.PublishAsync(sink).ConfigureAwait(false);
    }

    /// <summary>Rejects reductions whose retained inputs cannot be bounded by the replay account.</summary>
    /// <exception cref="InvalidOperationException">An aggregate has no supported spill representation.</exception>
    private void ValidateSpillAggregates()
    {
        if (VolatileProjection)
        {
            throw new InvalidOperationException("Grouped aggregate with volatile expressions cannot spill under query_memory_bytes.");
        }

        foreach (var item in _items)
        {
            var supported = SpillOperations.Contains(item.Operation) || SqlDispersion.Supports(item.Operation) || SqlPairedStats.Supports(item.Operation);
            if (item.BuffersInputs || item.Terms is not null || !supported)
            {
                throw new InvalidOperationException($"Grouped aggregate {item.Operation} cannot spill under query_memory_bytes.");
            }
        }
    }

    /// <summary>Owns one finite-budget grouped replay, including every failure path.</summary>
    /// <param name="aggregate">Bound ordinary reductions.</param>
    /// <param name="resources">Statement resource account.</param>
    /// <param name="compare">Bound aggregate comparison.</param>
    /// <param name="token">Cancellation for input, replay and output.</param>
    private sealed class GroupSpillExecution(SqlAggregate<T> aggregate, SqlQueryResources resources, Comparison<object?> compare, CancellationToken token) : IDisposable
    {
        /// <summary>Hash stream count; deferred passes also handle completely skewed input.</summary>
        private const int PartitionCount = 4;

        /// <summary>Maximum packed block size.</summary>
        private const int MaximumBlockBytes = 65_536;

        /// <summary>Share of the memory allowance used by one block.</summary>
        private const int BlockBudgetDivisor = 128;

        /// <summary>Smallest supported row frame.</summary>
        private const int MinimumBlockBytes = 64;

        /// <summary>Block workspaces for read, encode and output.</summary>
        private const int ExtraBlocks = 3;

        /// <summary>Decoded input and pending output workspaces.</summary>
        private const int DecodedRows = 2;

        /// <summary>Group dictionary, key array and state array overhead.</summary>
        private const int GroupOverhead = 256;

        /// <summary>Conservative fixed storage per ordinary aggregate state.</summary>
        private const int StateBytes = 512;

        /// <summary>Shared grouping equality, including explicit collations.</summary>
        private readonly SqlKeyComparer _equality = SqlKeyComparer.WithCollations(aggregate._keys.ConvertAll(SqlCollatedReader<T>.Policy).ToArray());

        /// <summary>Maximum packed payload size.</summary>
        private readonly int _blockBytes = (int)Math.Min(MaximumBlockBytes, resources.MemoryBudgetBytes / BlockBudgetDivisor);

        /// <summary>Streams still owned by this execution.</summary>
        private readonly List<SqlPackedSpill> _files = [];

        /// <summary>Original hash partitions.</summary>
        private readonly SqlPackedSpill?[] _partitions = new SqlPackedSpill?[PartitionCount];

        /// <summary>Groups resident in the current pass.</summary>
        private Dictionary<object?[], (State[] States, long Position, long Charge)> _groups = null!;

        /// <summary>Group count shared across all partitions and deferred passes.</summary>
        private GroupBudget _budget = new(aggregate._items);

        /// <summary>Unordered output replay.</summary>
        private SqlPackedSpill? _completed;

        /// <summary>Keys deferred intact until the following pass.</summary>
        private SqlPackedSpill? _deferred;

        /// <summary>Current workspace reservation.</summary>
        private long _workspace;

        /// <summary>Current retained group reservation.</summary>
        private long _reserved;

        /// <summary>Whether new keys may still be admitted to this pass.</summary>
        private bool _accepting;

        /// <inheritdoc/>
        public void Dispose()
        {
            foreach (var file in _files)
            {
                file.Dispose();
            }

            resources.Release(_workspace + _reserved);
        }

        /// <summary>Reserves buffers before constructing any spill stream.</summary>
        /// <exception cref="InvalidOperationException">The smallest spill workspace cannot fit.</exception>
        internal void ReserveWorkspace()
        {
            var charge = ((PartitionCount + ExtraBlocks) * (long)_blockBytes) + (DecodedRows * SqlSortEntryCodec.EstimateCharge(_blockBytes));
            if (_blockBytes < MinimumBlockBytes || !resources.TryReserve(charge))
            {
                throw new InvalidOperationException("Grouped aggregate exceeded query_memory_bytes before buffering a spill block.");
            }

            _workspace = charge;
#if NET11_0_OR_GREATER
            _groups = [with(_equality)];
#else
            _groups = new(_equality);
#endif
        }

        /// <summary>Partitions accepted rows once, preserving encounter order in each stream.</summary>
        /// <param name="source">Original rows.</param>
        /// <param name="filter">Outer predicate.</param>
        /// <returns>Completion after input exhaustion.</returns>
        internal async Task PartitionAsync(IAsyncEnumerable<T> source, Func<T, bool?>? filter)
        {
            long ordinal = 0;
            await using var cursor = source.GetAsyncEnumerator(token);
            while (await cursor.MoveNextAsync().ConfigureAwait(false))
            {
                token.ThrowIfCancellationRequested();
                var row = cursor.Current;
                if (filter is not null && filter(row) != true)
                {
                    continue;
                }

                AppendInput(row, ordinal);
                ordinal++;
            }
        }

        /// <summary>Finishes each partition, replaying deferred keys when a hash stream is skewed.</summary>
        internal void Reduce()
        {
            for (var partition = 0; partition < _partitions.Length; partition++)
            {
                var pending = _partitions[partition];
                _partitions[partition] = null;
                while (pending is not null)
                {
                    pending = ReducePass(pending);
                }
            }
        }

        /// <summary>Restores first-appearance ordering with the shared bounded merge.</summary>
        /// <param name="sink">Optional output consumer.</param>
        /// <returns>Collected output when no consumer was supplied.</returns>
        internal async ValueTask<List<Dictionary<string, object?>>> PublishAsync(Action<Dictionary<string, object?>>? sink)
        {
            var result = new List<Dictionary<string, object?>>();
            if (_completed is null)
            {
                return result;
            }

            var charge = (ExtraBlocks * (long)_blockBytes) + SqlSortEntryCodec.EstimateCharge(_blockBytes);
            resources.Release(_workspace - charge);
            _workspace = charge;
            var sort = new SqlExternalSort(resources, [], int.MaxValue, packed: true);
            var rows = sort.PageAsync(_completed.Read(token).ToAsyncEnumerable(), 0, int.MaxValue, false, token);
            await using var cursor = rows.GetAsyncEnumerator();
            while (await cursor.MoveNextAsync().ConfigureAwait(false))
            {
                Emit(RestoreOutput((object?[])cursor.Current.Payload!), result, sink);
            }

            return result;
        }

        /// <summary>Restores output labels from the bound projection.</summary>
        /// <param name="cells">Projected cells in declaration order.</param>
        /// <returns>Completed SQL row.</returns>
        private Dictionary<string, object?> RestoreOutput(object?[] cells)
        {
            var row = new Dictionary<string, object?>(cells.Length, StringComparer.OrdinalIgnoreCase);
            for (var index = 0; index < cells.Length; index++)
            {
                row.Add(aggregate._outputs[index].Name, cells[index]);
            }

            return row;
        }

        /// <summary>Reads keys once and appends a bounded frame to its hash stream.</summary>
        /// <param name="row">Accepted source row.</param>
        /// <param name="ordinal">Encounter ordinal.</param>
        /// <exception cref="InvalidOperationException">A row cannot fit in one packed block.</exception>
        private void AppendInput(T row, long ordinal)
        {
            var keys = new object?[aggregate._keys.Count];
            aggregate.ReadKeys(row, keys);
            var entry = new SqlSortEntry(ordinal, keys, row);
            if (SqlSortEntryCodec.GetEncodedSize(entry) > _blockBytes - sizeof(int))
            {
                throw new InvalidOperationException("Grouped aggregate row exceeds the query_memory_bytes spill block limit.");
            }

            var partition = SqlIntegerJoinIndex.PartitionOf(_equality.GetHashCode(keys), PartitionCount);
            var file = _partitions[partition] ??= CreateFile();
            file.Append(entry, token);
        }

        /// <summary>Registers a packed stream before exposing it to a writer.</summary>
        /// <returns>Query-owned stream.</returns>
        private SqlPackedSpill CreateFile()
        {
            var file = new SqlPackedSpill(resources, _blockBytes);
            _files.Add(file);
            return file;
        }

        /// <summary>Completes fitting groups and writes all other keys intact to the next pass.</summary>
        /// <param name="input">Current partition or deferred pass.</param>
        /// <returns>Deferred keys, or null when all keys were completed.</returns>
        private SqlPackedSpill? ReducePass(SqlPackedSpill input)
        {
            _groups.Clear();
            _deferred = null;
            _accepting = true;
            try
            {
                foreach (var entry in input.Read(token))
                {
                    token.ThrowIfCancellationRequested();
                    if (Admit(entry, out var states))
                    {
                        AccumulateRow(states!, (T)entry.Payload!);
                    }
                }

                FinishPass();
                return _deferred;
            }
            finally
            {
                input.Dispose();
                _ = _files.Remove(input);
                _groups.Clear();
                _groups.TrimExcess();
                resources.Release(_reserved);
                _reserved = 0;
            }
        }

        /// <summary>Admits a key or defers it before any of its rows enter a reduction.</summary>
        /// <param name="entry">Decoded source record.</param>
        /// <param name="states">Admitted state, or null when deferred.</param>
        /// <returns>Whether this pass owns the key.</returns>
        /// <exception cref="InvalidOperationException">One group cannot fit under the byte limit.</exception>
        private bool Admit(SqlSortEntry entry, out State[]? states)
        {
            var charge = GroupOverhead + ((long)StateBytes * aggregate._items.Count)
                + (SqlSortEntryCodec.EstimateCharge(SqlSortEntryCodec.GetEncodedSize(entry)) * (aggregate._items.Count + 1));
            if (_groups.TryGetValue(entry.Keys, out var group))
            {
                Grow(entry.Keys, ref group, charge);
                states = group.States;
                return true;
            }

            states = null;
            if (!_accepting || !resources.TryReserve(charge))
            {
                if (_groups.Count == 0)
                {
                    throw new InvalidOperationException("Grouped aggregate state exceeds query_memory_bytes.");
                }

                _accepting = false;
                (_deferred ??= CreateFile()).Append(entry, token);
                return false;
            }

            _reserved += charge;
            _budget.Reserve();
            states = new State[aggregate._items.Count];
            _groups.Add(entry.Keys, (states, entry.Position, charge));
            return true;
        }

        /// <summary>Accounts for a larger retained key or endpoint before accumulating it.</summary>
        /// <param name="key">Existing grouping key.</param>
        /// <param name="group">Resident state and its charge.</param>
        /// <param name="charge">New conservative state charge.</param>
        /// <exception cref="InvalidOperationException">Growing state cannot fit.</exception>
        private void Grow(object?[] key, ref (State[] States, long Position, long Charge) group, long charge)
        {
            if (charge <= group.Charge)
            {
                return;
            }

            var growth = charge - group.Charge;
            if (!resources.TryReserve(growth))
            {
                throw new InvalidOperationException("Grouped aggregate state exceeds query_memory_bytes.");
            }

            _reserved += growth;
            group.Charge = charge;
            _groups[key] = group;
        }

        /// <summary>Uses the ordinary state logic and aggregate-local predicates in source order.</summary>
        /// <param name="states">Resident group state.</param>
        /// <param name="row">Decoded original row.</param>
        private void AccumulateRow(State[] states, T row)
        {
            var items = System.Runtime.InteropServices.CollectionsMarshal.AsSpan(aggregate._items);
            for (var index = 0; index < items.Length; index++)
            {
                ref readonly var item = ref items[index];
                if (item.Filter is null || item.Filter(row) == true)
                {
                    states[index].Add(item, row, compare);
                }
            }
        }

        /// <summary>Applies HAVING and stores completed outputs without retaining a result list.</summary>
        private void FinishPass()
        {
            var values = new object?[aggregate._keys.Count + aggregate._items.Count + 1];
            values[^1] = 0;
            foreach (var (key, group) in _groups)
            {
                token.ThrowIfCancellationRequested();
                key.CopyTo(values, 0);
                aggregate.Complete(
                    values,
                    group.States,
                    [],
                    row => AppendOutput(row, group.Position),
                    token);
            }
        }

        /// <summary>Stores output cells in declaration order without repeating field names.</summary>
        /// <param name="row">Completed projection.</param>
        /// <param name="position">Original group ordinal.</param>
        private void AppendOutput(Dictionary<string, object?> row, long position)
        {
            var cells = new object?[row.Count];
            row.Values.CopyTo(cells, 0);
            _completed ??= CreateFile();
            _completed.Append(new(position, [], cells), token);
        }
    }
}
