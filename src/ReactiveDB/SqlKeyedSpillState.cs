// Copyright (c) 2019-2026 Chris Pulman and contributors. All rights reserved.
// Chris Pulman and contributors licenses this file to you under the MIT license.
// See the LICENSE file in the project root for full license information.

using Row = System.Collections.Generic.IReadOnlyDictionary<string, object?>;

namespace ReactiveDB;

/// <summary>Keeps keyed recursion in memory within its allowance, then folds each generation through hash partitions.</summary>
/// <param name="resources">Shared statement account.</param>
/// <param name="plan">Bound key and payload layout.</param>
/// <param name="mode">Whether raw candidates feed the step and whether the step reads accumulated rows.</param>
/// <param name="sources">Stable stream handles for the previous generation and the accumulated rows.</param>
/// <param name="token">Execution cancellation.</param>
internal sealed class SqlKeyedSpillState(
    SqlQueryResources resources,
    SqlRecursiveKey plan,
    (bool All, bool History) mode,
    (SqlRecursiveSource Working, SqlRecursiveSource History) sources,
    CancellationToken token) : ISqlRecursiveState
{
    /// <summary>Fraction of statement memory available to resident keys and candidates.</summary>
    private const int RetentionDivisor = 4;

    /// <summary>Resident keys, unused after the first spill.</summary>
    private readonly Dictionary<Row, SqlKeyedSlot> _index = SqlRecursiveKey.CreateIndex<Row, SqlKeyedSlot>(plan.Keys);

    /// <summary>Resident candidates of the current generation, ending at the latest ordinal.</summary>
    private readonly List<(Row Row, long Bytes)> _candidates = [];

    /// <summary>Resident keys touched by the generation being folded.</summary>
    private readonly List<SqlKeyedSlot> _pending = [];

    /// <summary>Resident generation visible to the step.</summary>
    private List<Row> _rows = [];

    /// <summary>Resident keys in discovery order.</summary>
    private List<SqlKeyedSlot> _order = [];

    /// <summary>Partitioned keys after the memory allowance was exceeded.</summary>
    private SqlKeyedSpillStore? _store;

    /// <summary>Raw candidates staged for the next step.</summary>
    private SqlRecursiveSpillBuffer? _next;

    /// <summary>Packed generation visible to the step.</summary>
    private SqlRecursiveSpillBuffer? _working;

    /// <summary>Packed accumulated rows visible to the step.</summary>
    private SqlRecursiveSpillBuffer? _history;

    /// <summary>Total resident reservation, including rows still readable by the step.</summary>
    private long _reserved;

    /// <summary>Part of the reservation held for resident step input.</summary>
    private long _workingBytes;

    /// <summary>Encounter ordinal across generations.</summary>
    private long _ordinal;

    /// <summary>Gets whether results are finished only after convergence.</summary>
    private bool Deferred => mode is { All: true, History: false };

    /// <inheritdoc/>
    public void Dispose()
    {
        _store?.Dispose();
        _next?.Dispose();
        _working?.Dispose();
        _history?.Dispose();
        resources.Release(_reserved);
        _reserved = 0;
    }

    /// <inheritdoc/>
    public bool Accept(Row row, SqlRecursionBudget budget, long bytes)
    {
        if (mode.All)
        {
            budget.Stage();
        }

        if (_store is null)
        {
            var total = plan.Charge(bytes) + ChargeWorking(bytes);
            if (total <= (resources.MemoryBudgetBytes / RetentionDivisor) - _reserved && resources.TryReserve(total))
            {
                _reserved += total;
                _candidates.Add((row, bytes));
                _ordinal++;
                return false;
            }

            Spill();
        }

        _store!.Append(plan.ReadKey(row), row, _ordinal);
        _ordinal++;
        _next?.Add(row, token);
        return false;
    }

    /// <inheritdoc/>
    public async ValueTask<bool> AdvanceAsync(SqlRecursionBudget budget)
    {
        if (_store is not { } store)
        {
            return AdvanceResident(budget);
        }

        _working?.Dispose();
        _history?.Dispose();
        _rows = [];
        resources.Release(_reserved);
        _reserved = 0;
        var changes = mode.All ? null : new SqlRecursiveSpillBuffer(resources, plan.Names);
        _working = _next ?? changes;
        _next = mode.All ? new(resources, plan.Names) : null;
        await store.FoldAsync(budget, Deferred, changes).ConfigureAwait(false);
        if (mode.History)
        {
            var history = new SqlRecursiveSpillBuffer(resources, plan.Names);
            _history = history;
            var reader = store.ReadAsync(false).GetAsyncEnumerator(token);
            try
            {
                while (await reader.MoveNextAsync().ConfigureAwait(false))
                {
                    history.Add(reader.Current, token);
                }
            }
            finally
            {
                await reader.DisposeAsync().ConfigureAwait(false);
            }

            sources.History.Rows = history;
        }

        sources.Working.Rows = _working!;
        return _working!.Count != 0;
    }

    /// <inheritdoc/>
    public IAsyncEnumerable<Row> ReadFinal()
    {
        if (_store is { } store)
        {
            return store.ReadAsync(Deferred);
        }

        if (Deferred)
        {
            foreach (var slot in _order)
            {
                token.ThrowIfCancellationRequested();
                slot.Published = plan.Finish(slot.Published!, slot.States);
            }
        }

        return ReadResident(_order).ToAsyncEnumerable();
    }

    /// <summary>Reads published resident rows without copying them.</summary>
    /// <param name="slots">Keys in discovery order.</param>
    /// <returns>Accumulated rows.</returns>
    private static IEnumerable<Row> ReadResident(List<SqlKeyedSlot> slots)
    {
        foreach (var slot in slots)
        {
            yield return slot.Published!;
        }
    }

    /// <summary>Charges a raw candidate that feeds the next step.</summary>
    /// <param name="bytes">Logical row size.</param>
    /// <returns>Working charge, or zero when the step reads published changes.</returns>
    [System.Runtime.CompilerServices.MethodImpl(System.Runtime.CompilerServices.MethodImplOptions.AggressiveInlining)]
    private long ChargeWorking(long bytes) => mode.All ? SqlRecursiveKey.ObjectFactor * bytes : 0;

    /// <summary>Moves resident keys and candidates to partitions while the step can still read its current input.</summary>
    private void Spill()
    {
        var store = new SqlKeyedSpillStore(resources, plan, token);
        _store = store;
        store.Seed(_order);
        _next = mode.All ? new(resources, plan.Names) : null;
        long released = 0;
        var ordinal = _ordinal - _candidates.Count;
        foreach (var (row, bytes) in _candidates)
        {
            store.Append(plan.ReadKey(row), row, ordinal);
            ordinal++;
            _next?.Add(row, token);
            released += plan.Charge(bytes) + ChargeWorking(bytes);
        }

        _candidates.Clear();
        _candidates.TrimExcess();
        _index.Clear();
        _index.TrimExcess();
        _order = [];
        resources.Release(released);
        _reserved -= released;
    }

    /// <summary>Folds the resident candidates and transfers their reservations to keys and step input.</summary>
    /// <param name="budget">Shared logical limits.</param>
    /// <returns>Whether the next generation has work.</returns>
    private bool AdvanceResident(SqlRecursionBudget budget)
    {
        _rows.Clear();
        var released = _workingBytes;
        _workingBytes = 0;
        var ordinal = _ordinal - _candidates.Count;
        foreach (var (row, bytes) in _candidates)
        {
            token.ThrowIfCancellationRequested();
            var slot = Locate(row, ordinal, budget);
            ordinal++;
            if (slot.Last is null)
            {
                _pending.Add(slot);
            }

            slot.Fold(row);
            var charge = plan.Charge(bytes);
            var retained = Math.Max(slot.Charge, charge);
            released += charge - (retained - slot.Charge);
            slot.Charge = retained;
            _workingBytes += ChargeWorking(bytes);
            if (mode.All)
            {
                _rows.Add(row);
            }
        }

        _candidates.Clear();
        foreach (var slot in _pending)
        {
            token.ThrowIfCancellationRequested();
            if (slot.Publish(plan, (Deferred, !mode.All)) is { } changed && !mode.All)
            {
                budget.Stage(_rows, changed);
            }
        }

        _pending.Clear();
        resources.Release(released);
        _reserved -= released;
        sources.Working.Rows = _rows.ToAsyncEnumerable();
        if (mode.History)
        {
            sources.History.Rows = ReadResident(_order).ToAsyncEnumerable();
        }

        return _rows.Count != 0;
    }

    /// <summary>Finds a resident key or admits it to the shared history.</summary>
    /// <param name="row">Candidate holding the key.</param>
    /// <param name="ordinal">Candidate ordinal.</param>
    /// <param name="budget">Shared logical limits.</param>
    /// <returns>Resident slot.</returns>
    private SqlKeyedSlot Locate(Row row, long ordinal, SqlRecursionBudget budget)
    {
        ref var slot = ref System.Runtime.InteropServices.CollectionsMarshal.GetValueRefOrAddDefault(_index, row, out _);
        if (slot is not null)
        {
            return slot;
        }

        budget.Admit();
        slot = new(plan.Create(), ordinal);
        _order.Add(slot);
        return slot;
    }
}
