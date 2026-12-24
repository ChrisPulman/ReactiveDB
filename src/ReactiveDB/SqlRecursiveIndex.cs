// Copyright (c) 2019-2026 Chris Pulman and contributors. All rights reserved.
// Chris Pulman and contributors licenses this file to you under the MIT license.
// See the LICENSE file in the project root for full license information.

using Row = System.Collections.Generic.IReadOnlyDictionary<string, object?>;

namespace ReactiveDB;

/// <summary>Accumulates candidates without exposing partial generations to recursive readers.</summary>
internal sealed class SqlRecursiveIndex
{
    /// <summary>One entry per distinct key across all generations.</summary>
    private readonly Dictionary<Row, Entry> _entries;

    /// <summary>Bound key and payload layout.</summary>
    private readonly SqlRecursiveKey _plan;

    /// <summary>Keys touched by the current generation.</summary>
    private readonly List<Entry> _pending = [];

    /// <summary>Initializes a new instance of the <see cref="SqlRecursiveIndex"/> class.</summary>
    /// <param name="plan">Key definition.</param>
    internal SqlRecursiveIndex(SqlRecursiveKey plan)
    {
        var entries = new Dictionary<Row, Entry>(plan.Keys);
        _entries = entries;
        _plan = plan;
    }

    /// <summary>Gets the last completed generation's accumulated rows.</summary>
    internal List<Row> Rows { get; } = [];

    /// <summary>Folds one raw candidate into the state for its key.</summary>
    /// <param name="row">Candidate row.</param>
    /// <param name="budget">Shared recursive limits.</param>
    internal void Add(Row row, SqlRecursionBudget budget)
    {
        ref var entry = ref budget.Locate(_entries, row);
        entry ??= new(_plan.Create());
        if (entry.Last is null)
        {
            _pending.Add(entry);
        }

        entry.Last = row;
        foreach (ref var state in entry.States.AsSpan())
        {
            state.Add(row);
        }
    }

    /// <summary>Commits each touched key once and optionally collects changed output rows.</summary>
    /// <param name="changes">Next working rows for distinct union.</param>
    /// <param name="budget">Shared recursive limits.</param>
    /// <param name="token">Query cancellation.</param>
    internal void Publish(List<Row>? changes, SqlRecursionBudget budget, CancellationToken token)
    {
        foreach (var entry in _pending)
        {
            token.ThrowIfCancellationRequested();
            var result = _plan.Finish(entry.Last!, entry.States);
            entry.Last = null;
            if (entry.Position < 0)
            {
                entry.Position = Rows.Count;
                Rows.Add(result);
            }
            else
            {
                if (changes is not null && _plan.Contents.Equals(Rows[entry.Position], result))
                {
                    continue;
                }

                Rows[entry.Position] = result;
            }

            budget.Stage(changes, result);
        }

        _pending.Clear();
    }

    /// <summary>Retains reduction state and an offset in the published rows.</summary>
    /// <param name="states">Private payload accumulators.</param>
    private sealed class Entry(SqlAggregate<Row>.Payload[] states)
    {
        /// <summary>Gets the running reductions.</summary>
        internal SqlAggregate<Row>.Payload[] States { get; } = states;

        /// <summary>Gets or sets the index in the accumulated relation.</summary>
        internal int Position { get; set; } = -1;

        /// <summary>Gets or sets the most recent unpublished candidate.</summary>
        internal Row? Last { get; set; }
    }
}
