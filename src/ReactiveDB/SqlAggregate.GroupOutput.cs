// Copyright (c) 2019-2026 Chris Pulman and contributors. All rights reserved.
// Chris Pulman and contributors licenses this file to you under the MIT license.
// See the LICENSE file in the project root for full license information.

namespace ReactiveDB;

/// <summary>Completes aggregate states and publishes their output rows.</summary>
internal sealed partial class SqlAggregate<T>
{
    /// <summary>Publishes a completed row to its collector or directly to its consumer.</summary>
    /// <param name="row">Completed output.</param>
    /// <param name="results">Default collector.</param>
    /// <param name="sink">Optional consumer.</param>
    private static void Emit(Dictionary<string, object?> row, List<Dictionary<string, object?>> results, Action<Dictionary<string, object?>>? sink)
    {
        if (sink is null)
        {
            results.Add(row);
        }
        else
        {
            sink(row);
        }
    }

    /// <summary>Reduces inputs requiring a full row scan.</summary>
    /// <param name="source">Input rows.</param>
    /// <param name="filter">Optional filter.</param>
    /// <param name="compare">SQL comparison.</param>
    /// <param name="sink">Optional consumer that retains completed outputs instead of the returned list.</param>
    /// <param name="cancellationToken">Scan cancellation.</param>
    /// <returns>Completed groups.</returns>
    private async ValueTask<List<Dictionary<string, object?>>> ScanAsync(
        IAsyncEnumerable<T> source,
        Func<T, bool?>? filter,
        Comparison<object?> compare,
        Action<Dictionary<string, object?>>? sink,
        CancellationToken cancellationToken)
    {
        if (_keys.Count != 0 && SqlStatementLimits.Resources is { } resources)
        {
            return await SpillGroupsAsync(source, filter, compare, sink, resources, cancellationToken).ConfigureAwait(false);
        }

        if (_vectorized is { } plan)
        {
            return await ReduceVectorAsync(plan, source, sink, cancellationToken).ConfigureAwait(false);
        }

        using var applications = OpenApplications(cancellationToken);
        var budget = new GroupBudget(_items) { Applications = applications };
        using var retained = new InputScope(budget.Inputs);
        var groups = new Dictionary<object?[], State[]>(SqlKeyComparer.WithCollations(_keys.ConvertAll(SqlCollatedReader<T>.Policy).ToArray()));
        var key = new object?[_keys.Count];
        if (_keys.Count == 0)
        {
            budget.Reserve();
            groups.Add(key, new State[_items.Count]);
        }

        await using var cursor = source.GetAsyncEnumerator(cancellationToken);
        while (await cursor.MoveNextAsync().ConfigureAwait(false))
        {
            cancellationToken.ThrowIfCancellationRequested();
            var row = cursor.Current;
            if (filter is not null && filter(row) != true)
            {
                continue;
            }

            ReadKeys(row, key);
            key = Accumulate(groups, key, row, compare, ref budget);
        }

        var results = new List<Dictionary<string, object?>>(sink is null ? groups.Count : 0);
        var values = new object?[_keys.Count + _items.Count];
        foreach (var entry in groups)
        {
            cancellationToken.ThrowIfCancellationRequested();
            entry.Key.CopyTo(values, 0);
            await Complete(values, entry.Value, results, sink, cancellationToken).ConfigureAwait(false);
        }

        return results;
    }

    /// <summary>Accumulates independent grouping alternatives in one pass.</summary>
    /// <param name="source">Source rows.</param>
    /// <param name="filter">Optional row filter.</param>
    /// <param name="compare">Value comparison.</param>
    /// <param name="sink">Optional completed output consumer.</param>
    /// <param name="token">Scan cancellation.</param>
    /// <returns>Completed groups in declaration order.</returns>
    private async ValueTask<List<Dictionary<string, object?>>> ScanSetsAsync(
        IAsyncEnumerable<T> source,
        Func<T, bool?>? filter,
        Comparison<object?> compare,
        Action<Dictionary<string, object?>>? sink,
        CancellationToken token)
    {
        using var applications = OpenApplications(token);
        var budget = new GroupBudget(_items) { Applications = applications };
        using var retained = new InputScope(budget.Inputs);
        var buckets = new Bucket[_sets!.Length];
        for (var index = 0; index < buckets.Length; index++)
        {
            var positions = _sets[index];
            if (positions.Length == 0)
            {
                budget.Reserve();
            }

            buckets[index] = new(positions, _items.Count, GroupComparer(positions));
        }

        var values = new object?[_keys.Count + _items.Count + 1];
        await using var cursor = source.GetAsyncEnumerator(token);
        while (await cursor.MoveNextAsync().ConfigureAwait(false))
        {
            token.ThrowIfCancellationRequested();
            var row = cursor.Current;
            if (filter is not null && filter(row) != true)
            {
                continue;
            }

            ReadKeys(row, values);
            foreach (var bucket in buckets)
            {
                var key = bucket.Key;
                for (var index = 0; index < key.Length; index++)
                {
                    key[index] = values[bucket.Positions[index]];
                }

                bucket.Key = Accumulate(bucket.Groups, key, row, compare, ref budget);
            }
        }

        return await ProjectSets(buckets, values, sink, token).ConfigureAwait(false);
    }

    /// <summary>Uses the collation of each active grouping key.</summary>
    /// <param name="positions">Active key positions.</param>
    /// <returns>Comparer for the projected key tuple.</returns>
    [System.Runtime.CompilerServices.MethodImpl(System.Runtime.CompilerServices.MethodImplOptions.AggressiveInlining)]
    private SqlKeyComparer GroupComparer(int[] positions) =>
        SqlKeyComparer.WithCollations(Array.ConvertAll(positions, position => SqlCollatedReader<T>.Policy(_keys[position])));

    /// <summary>Fills inactive grouping columns with null and preserves one mask per set.</summary>
    /// <param name="buckets">Accumulated groups.</param>
    /// <param name="values">Reusable projection buffer.</param>
    /// <param name="sink">Optional completed output consumer.</param>
    /// <param name="token">Scan cancellation.</param>
    /// <returns>Projected rows.</returns>
    private async ValueTask<List<Dictionary<string, object?>>> ProjectSets(Bucket[] buckets, object?[] values, Action<Dictionary<string, object?>>? sink, CancellationToken token)
    {
        var results = new List<Dictionary<string, object?>>();
        for (var set = 0; set < buckets.Length; set++)
        {
            var bucket = buckets[set];
            Array.Clear(values, 0, _keys.Count);
            values[^1] = set;
            foreach (var entry in bucket.Groups)
            {
                token.ThrowIfCancellationRequested();
                for (var index = 0; index < entry.Key.Length; index++)
                {
                    values[bucket.Positions[index]] = entry.Key[index];
                }

                await Complete(values, entry.Value, results, sink, token).ConfigureAwait(false);
            }
        }

        return results;
    }

    /// <summary>Finishes one group and applies HAVING.</summary>
    /// <param name="values">Key and result slots.</param>
    /// <param name="states">Reduction states.</param>
    /// <param name="results">Accepted output rows.</param>
    /// <param name="sink">Optional completed output consumer.</param>
    /// <param name="cancellationToken">Completion cancellation.</param>
    /// <returns>Completion of dependent operands and group publication.</returns>
    private ValueTask Complete(object?[] values, State[] states, List<Dictionary<string, object?>> results, Action<Dictionary<string, object?>>? sink, CancellationToken cancellationToken)
    {
        for (var index = 0; index < _items.Count; index++)
        {
            var item = _items[index];
            if (item.Application is { } call)
            {
                using var state = (ApplicationAggregateState?)states[index].Selected ?? new(call.Function, cancellationToken);
                values[_keys.Count + index] = state.Finish();
                continue;
            }

            if (item.Operation == "LTTB")
            {
                values[_keys.Count + index] = ((SqlLttb?)states[index].Selected)?.Result(item.ArgLimit, cancellationToken) ?? [];
                continue;
            }

            values[_keys.Count + index] = SqlPairedStats.Supports(item.Operation) ? states[index].Selected : Finish(item, states[index]);
        }

        return Publish(values, results, sink, cancellationToken);
    }

    /// <summary>Applies HAVING to completed key and result slots and publishes the projected row.</summary>
    /// <param name="values">Key and result slots.</param>
    /// <param name="results">Accepted output rows.</param>
    /// <param name="sink">Optional completed output consumer.</param>
    /// <param name="token">Group evaluation cancellation.</param>
    /// <returns>Completion of dependent operands and group publication.</returns>
    private async ValueTask Publish(object?[] values, List<Dictionary<string, object?>> results, Action<Dictionary<string, object?>>? sink, CancellationToken token)
    {
        if (_prepareGroup is not null)
        {
            await _prepareGroup(values, true, token).ConfigureAwait(false);
        }

        if (_having is not null && _having(values) != true)
        {
            return;
        }

        if (_prepareGroup is not null)
        {
            await _prepareGroup(values, false, token).ConfigureAwait(false);
        }

        Emit(Project(values), results, sink);
    }

    /// <summary>Releases input reservations even on cancellation or a failed projection.</summary>
    /// <param name="inputs">Per-reduction counters.</param>
    private readonly struct InputScope(SqlReductionBudget?[]? inputs) : IDisposable
    {
        /// <inheritdoc/>
        public void Dispose()
        {
            if (inputs is null)
            {
                return;
            }

            foreach (var input in inputs)
            {
                input?.Release();
            }
        }
    }

    /// <summary>Shares a single group count across all alternatives in a scan.</summary>
    /// <param name="items">Bound reductions.</param>
    private struct GroupBudget(List<Projection> items)
    {
        /// <summary>Captured session limits.</summary>
        private readonly SqlStatementLimits _limits = SqlStatementLimits.Active;

        /// <summary>Number of reserved groups, including empty sets.</summary>
        private int _count;

        /// <summary>Gets the owner of application states for this scan.</summary>
        internal ApplicationScope? Applications { get; init; }

        /// <summary>Gets a value indicating whether only existing keys can be updated.</summary>
        internal readonly bool Full => _count == _limits.BufferRows;

        /// <summary>Gets counters shared across groups for reductions retaining input rows.</summary>
        internal readonly SqlReductionBudget?[]? Inputs { get; } = CreateInputs(items, SqlStatementLimits.Active);

        /// <summary>Reserves space for a new aggregate state.</summary>
        internal void Reserve()
        {
            _limits.CheckBuffer(_count + 1L);
            _count++;
        }

        /// <summary>Allocates counters only for bounded reductions that store input values.</summary>
        /// <param name="items">Bound reductions.</param>
        /// <param name="limits">Captured session settings.</param>
        /// <returns>Reduction counters or null for streaming input.</returns>
        private static SqlReductionBudget?[]? CreateInputs(List<Projection> items, SqlStatementLimits limits)
        {
            if (limits.BufferRows == int.MaxValue && SqlStatementLimits.Resources is null)
            {
                return null;
            }

            SqlReductionBudget?[]? inputs = null;
            for (var index = 0; index < items.Count; index++)
            {
                if (!items[index].BuffersInputs)
                {
                    continue;
                }

                inputs ??= new SqlReductionBudget?[items.Count];
                inputs[index] = new(limits);
            }

            return inputs;
        }
    }

    /// <summary>Per-enumeration state for one grouping alternative.</summary>
    private sealed class Bucket
    {
        /// <summary>Initializes a new instance of the <see cref="Bucket"/> class.</summary>
        /// <param name="positions">Active key positions.</param>
        /// <param name="count">Number of reductions.</param>
        /// <param name="comparer">Equality policy for active keys.</param>
        internal Bucket(int[] positions, int count, SqlKeyComparer comparer)
        {
            Positions = positions;
            var groups = new Dictionary<object?[], State[]>(comparer);
            Groups = groups;
            Key = new object?[positions.Length];
            if (positions.Length == 0)
            {
                Groups.Add(Key, new State[count]);
            }
        }

        /// <summary>Gets the active grouping expressions.</summary>
        internal int[] Positions { get; }

        /// <summary>Gets or sets the scratch key for insertion.</summary>
        internal object?[] Key { get; set; }

        /// <summary>Gets the distinct active keys and their accumulators.</summary>
        internal Dictionary<object?[], State[]> Groups { get; }
    }
}
