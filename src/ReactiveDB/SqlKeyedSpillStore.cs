// Copyright (c) 2019-2026 Chris Pulman and contributors. All rights reserved.
// Chris Pulman and contributors licenses this file to you under the MIT license.
// See the LICENSE file in the project root for full license information.

using Row = System.Collections.Generic.IReadOnlyDictionary<string, object?>;

namespace ReactiveDB;

/// <summary>Folds keyed generations through hash partitions with bounded resident keys.</summary>
/// <remarks>Each pass rewrites the keys of one partition, so replaced rows never accumulate on disk.</remarks>
internal sealed class SqlKeyedSpillStore : IDisposable
{
    /// <summary>Hash stream count; repeated passes also handle completely skewed input.</summary>
    private const int PartitionCount = 4;

    /// <summary>Largest packed block.</summary>
    private const int MaximumBlockBytes = 65_536;

    /// <summary>Smallest useful packed block.</summary>
    private const int MinimumBlockBytes = 64;

    /// <summary>Share of statement memory used by one block.</summary>
    private const int BlockDivisor = 128;

    /// <summary>State writer, deferred writer, change writer and reader block.</summary>
    private const int FoldBlocks = 4;

    /// <summary>Change block and reader block while a sort consumes a stream.</summary>
    private const int SortBlocks = 2;

    /// <summary>Decoded rows alive during a pass.</summary>
    private const int DecodedRows = 2;

    /// <summary>Share of statement memory for the keys of one pass, leaving room for growth.</summary>
    private const int SlotDivisor = 4;

    /// <summary>Statement account.</summary>
    private readonly SqlQueryResources _resources;

    /// <summary>Key and payload layout.</summary>
    private readonly SqlRecursiveKey _plan;

    /// <summary>Execution cancellation.</summary>
    private readonly CancellationToken _token;

    /// <summary>Every open file, so that failures release them.</summary>
    private readonly HashSet<SqlPackedSpill> _files = [];

    /// <summary>Candidates of the current generation.</summary>
    private readonly SqlPackedSpill?[] _inputs = new SqlPackedSpill?[PartitionCount];

    /// <summary>One current entry for each key.</summary>
    private readonly SqlPackedSpill?[] _states = new SqlPackedSpill?[PartitionCount];

    /// <summary>Keys resident in the current pass.</summary>
    private readonly Dictionary<object?[], SqlKeyedSlot> _slots;

    /// <summary>Packed frame capacity.</summary>
    private readonly int _blockBytes;

    /// <summary>Changed rows of the current generation, ordered by encounter ordinal after a sort.</summary>
    private SqlPackedSpill? _changes;

    /// <summary>Candidate writer reservation held between folds.</summary>
    private long _workspace;

    /// <summary>Reservation of the resident keys.</summary>
    private long _slotBytes;

    /// <summary>Initializes a new instance of the <see cref="SqlKeyedSpillStore"/> class.</summary>
    /// <param name="resources">Statement account.</param>
    /// <param name="plan">Key and payload layout.</param>
    /// <param name="token">Execution cancellation.</param>
    /// <exception cref="InvalidOperationException">The smallest writer workspace cannot fit.</exception>
    internal SqlKeyedSpillStore(SqlQueryResources resources, SqlRecursiveKey plan, CancellationToken token)
    {
        _resources = resources;
        _plan = plan;
        _token = token;
        _slots = SqlRecursiveKey.CreateIndex<object?[], SqlKeyedSlot>(plan.Tuples);
        _blockBytes = (int)Math.Min(MaximumBlockBytes, resources.MemoryBudgetBytes / BlockDivisor);
        if (_blockBytes < MinimumBlockBytes)
        {
            throw MemoryLimit();
        }

        _workspace = Reserve((PartitionCount + 1) * (long)_blockBytes);
    }

    /// <inheritdoc/>
    public void Dispose()
    {
        foreach (var file in _files)
        {
            file.Dispose();
        }

        _resources.Release(_workspace + _slotBytes);
        _workspace = 0;
        _slotBytes = 0;
    }

    /// <summary>Writes resident keys that no candidate of this generation has changed yet.</summary>
    /// <param name="slots">Published keys.</param>
    internal void Seed(List<SqlKeyedSlot> slots)
    {
        for (var partition = 0; partition < PartitionCount; partition++)
        {
            SqlPackedSpill? file = null;
            foreach (var slot in slots)
            {
                if (Partition(_plan.ReadKey(slot.Published!)) != partition)
                {
                    continue;
                }

                file ??= Create();
                WriteState(file, slot);
            }

            file?.Seal(_token);
            _states[partition] = file;
        }
    }

    /// <summary>Stores one candidate until the generation is complete.</summary>
    /// <param name="key">Candidate key.</param>
    /// <param name="row">Candidate.</param>
    /// <param name="ordinal">Encounter ordinal.</param>
    internal void Append(object?[] key, Row row, long ordinal)
    {
        var file = _inputs[Partition(key)] ??= Create();
        file.Append(new(ordinal, [], _plan.ReadCells(row)), _token);
    }

    /// <summary>Folds the generation and forwards changed rows in encounter order.</summary>
    /// <param name="budget">Shared logical limits.</param>
    /// <param name="deferred">Whether to finish reductions only after convergence.</param>
    /// <param name="changes">Destination for changed rows, or null when raw candidates feed the step.</param>
    /// <returns>Completion after every partition is folded.</returns>
    internal async ValueTask FoldAsync(SqlRecursionBudget budget, bool deferred, SqlRecursiveSpillBuffer? changes)
    {
        var workspace = Reserve((FoldBlocks * (long)_blockBytes) + (DecodedRows * SqlSortEntryCodec.EstimateCharge(_blockBytes)));
        try
        {
            for (var partition = 0; partition < PartitionCount; partition++)
            {
                var input = _inputs[partition];
                _inputs[partition] = null;
                while (input is not null)
                {
                    input = Pass(partition, input, budget, (deferred, changes is not null));
                }
            }
        }
        finally
        {
            _resources.Release(workspace);
        }

        if (_changes is not { } changed)
        {
            return;
        }

        _changes = null;
        var reader = SortAsync(changed.Read(_token)).GetAsyncEnumerator(_token);
        try
        {
            while (await reader.MoveNextAsync().ConfigureAwait(false))
            {
                budget.Stage();
                changes!.Add(_plan.CreateRow(reader.Current), _token);
            }
        }
        finally
        {
            await reader.DisposeAsync().ConfigureAwait(false);
            Close(changed);
        }
    }

    /// <summary>Reads every key in discovery order.</summary>
    /// <param name="deferred">Whether the stored rows still need their reductions finished.</param>
    /// <returns>Accumulated rows. The complete input is evaluated before the first row.</returns>
    internal async IAsyncEnumerable<Row> ReadAsync(bool deferred)
    {
        await foreach (var cells in SortAsync(ReadStates(deferred)).ConfigureAwait(false))
        {
            yield return _plan.CreateRow(cells);
        }
    }

    /// <summary>Describes insufficient state memory.</summary>
    /// <returns>Error naming the setting.</returns>
    private static InvalidOperationException MemoryLimit() => new("USING KEY state exceeded query_memory_bytes.");

    /// <summary>Restores every reduction of one key.</summary>
    /// <param name="states">Destination accumulators.</param>
    /// <param name="cells">Captured reductions.</param>
    private static void Restore(SqlAggregate<Row>.Payload[] states, object?[] cells)
    {
        for (var index = 0; index < states.Length; index++)
        {
            states[index].Load((object?[])cells[index]!);
        }
    }

    /// <summary>Orders entries by position with a shared bounded merge.</summary>
    /// <param name="entries">Unordered cells.</param>
    /// <returns>Cells in position order.</returns>
    private async IAsyncEnumerable<object?[]> SortAsync(IEnumerable<SqlSortEntry> entries)
    {
        var workspace = Reserve((SortBlocks * (long)_blockBytes) + SqlSortEntryCodec.EstimateCharge(_blockBytes));
        try
        {
            var sort = new SqlExternalSort(_resources, [], int.MaxValue, packed: true);
            await foreach (var entry in sort.PageAsync(entries.ToAsyncEnumerable(), 0, int.MaxValue, false, _token).ConfigureAwait(false))
            {
                yield return (object?[])entry.Payload!;
            }
        }
        finally
        {
            _resources.Release(workspace);
        }
    }

    /// <summary>Reads the current entry of every key.</summary>
    /// <param name="deferred">Whether to finish reductions.</param>
    /// <returns>Discovery positions and result cells.</returns>
    private IEnumerable<SqlSortEntry> ReadStates(bool deferred)
    {
        foreach (var file in _states)
        {
            if (file is null)
            {
                continue;
            }

            foreach (var entry in file.Read(_token))
            {
                var payload = (object?[])entry.Payload!;
                var cells = (object?[])payload[0]!;
                if (deferred)
                {
                    var states = _plan.Create();
                    Restore(states, (object?[])payload[1]!);
                    cells = _plan.ReadCells(_plan.Finish(_plan.CreateRow(cells), states));
                }

                yield return new(entry.Position, [], cells);
            }
        }
    }

    /// <summary>Folds the keys that fit and writes all other candidates intact to the next pass.</summary>
    /// <param name="partition">Hash partition.</param>
    /// <param name="input">Candidates in encounter order.</param>
    /// <param name="budget">Shared logical limits.</param>
    /// <param name="mode">Whether finishing waits for convergence and whether changes feed the step.</param>
    /// <returns>Candidates of deferred keys, or null.</returns>
    private SqlPackedSpill? Pass(int partition, SqlPackedSpill input, SqlRecursionBudget budget, (bool Defer, bool Changes) mode)
    {
        Admit(input);
        var output = Create();
        Load(_states[partition], output);
        var deferred = Accumulate(input);
        foreach (var slot in _slots.Values)
        {
            _token.ThrowIfCancellationRequested();
            if (slot.Published is null)
            {
                budget.Admit();
            }

            if (slot.Publish(_plan, mode) is { } changed && mode.Changes)
            {
                (_changes ??= Create()).Append(new(slot.Touched, [], _plan.ReadCells(changed)), _token);
            }

            WriteState(output, slot);
        }

        output.Seal(_token);
        _states[partition] = output;
        Close(input);
        _slots.Clear();
        _resources.Release(_slotBytes);
        _slotBytes = 0;
        return deferred;
    }

    /// <summary>Selects the keys of this pass in encounter order.</summary>
    /// <param name="input">Candidates.</param>
    private void Admit(SqlPackedSpill input)
    {
        foreach (var entry in input.Read(_token))
        {
            var row = _plan.CreateRow((object?[])entry.Payload!);
            var key = _plan.ReadKey(row);
            if (_slots.ContainsKey(key))
            {
                continue;
            }

            var charge = _plan.Charge(SqlRecursiveSize.Measure(_plan.Names, row, long.MaxValue, _token));
            if (_slots.Count != 0 && charge > (_resources.MemoryBudgetBytes / SlotDivisor) - _slotBytes)
            {
                return;
            }

            _slotBytes += Reserve(charge);
            _slots.Add(key, new(_plan.Create(), entry.Position) { Charge = charge });
        }
    }

    /// <summary>Loads prior reductions for this pass and copies every other key.</summary>
    /// <param name="previous">Prior entries.</param>
    /// <param name="output">Replacement entries.</param>
    private void Load(SqlPackedSpill? previous, SqlPackedSpill output)
    {
        if (previous is null)
        {
            return;
        }

        foreach (var entry in previous.Read(_token))
        {
            var payload = (object?[])entry.Payload!;
            var row = _plan.CreateRow((object?[])payload[0]!);
            if (!_slots.TryGetValue(_plan.ReadKey(row), out var slot))
            {
                output.Append(entry, _token);
                continue;
            }

            Grow(slot, row);
            Restore(slot.States, (object?[])payload[1]!);
            slot.Published = row;
            slot.Position = entry.Position;
        }

        Close(previous);
    }

    /// <summary>Folds admitted candidates in encounter order.</summary>
    /// <param name="input">Candidates.</param>
    /// <returns>Candidates of keys outside this pass, or null.</returns>
    private SqlPackedSpill? Accumulate(SqlPackedSpill input)
    {
        SqlPackedSpill? deferred = null;
        foreach (var entry in input.Read(_token))
        {
            var row = _plan.CreateRow((object?[])entry.Payload!);
            if (!_slots.TryGetValue(_plan.ReadKey(row), out var slot))
            {
                deferred ??= Create();
                deferred.Append(entry, _token);
                continue;
            }

            Grow(slot, row);
            slot.Fold(row);
        }

        return deferred;
    }

    /// <summary>Charges a larger retained row or endpoint before keeping it.</summary>
    /// <param name="slot">Resident key.</param>
    /// <param name="row">Decoded row.</param>
    private void Grow(SqlKeyedSlot slot, Row row)
    {
        var growth = Math.Max(0, _plan.Charge(SqlRecursiveSize.Measure(_plan.Names, row, long.MaxValue, _token)) - slot.Charge);
        _slotBytes += Reserve(growth);
        slot.Charge += growth;
    }

    /// <summary>Writes the current entry of one key.</summary>
    /// <param name="file">Destination partition.</param>
    /// <param name="slot">Published key.</param>
    private void WriteState(SqlPackedSpill file, SqlKeyedSlot slot)
    {
        var states = Array.ConvertAll(slot.States, static state => (object?)state.Save());
        file.Append(new(slot.Position, [], new object?[] { _plan.ReadCells(slot.Published!), states }), _token);
    }

    /// <summary>Opens an owned file.</summary>
    /// <returns>Empty packed file.</returns>
    private SqlPackedSpill Create()
    {
        var file = new SqlPackedSpill(_resources, _blockBytes);
        _ = _files.Add(file);
        return file;
    }

    /// <summary>Deletes a consumed file.</summary>
    /// <param name="file">Owned file.</param>
    private void Close(SqlPackedSpill file)
    {
        file.Dispose();
        _ = _files.Remove(file);
    }

    /// <summary>Selects the partition of a key.</summary>
    /// <param name="key">Key tuple.</param>
    /// <returns>Partition ordinal.</returns>
    [System.Runtime.CompilerServices.MethodImpl(System.Runtime.CompilerServices.MethodImplOptions.AggressiveInlining)]
    private int Partition(object?[] key) => SqlIntegerJoinIndex.PartitionOf(_plan.Tuples.GetHashCode(key), PartitionCount);

    /// <summary>Reserves memory or reports the setting.</summary>
    /// <param name="bytes">Requested bytes.</param>
    /// <returns>The granted bytes.</returns>
    private long Reserve(long bytes) => _resources.TryReserve(bytes) ? bytes : throw MemoryLimit();
}
