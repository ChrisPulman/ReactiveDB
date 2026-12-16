// Copyright (c) 2019-2026 Chris Pulman and contributors. All rights reserved.
// Chris Pulman and contributors licenses this file to you under the MIT license.
// See the LICENSE file in the project root for full license information.

namespace ReactiveDB;

/// <summary>Buffers all row changes until every expression succeeds.</summary>
/// <typeparam name="TKey">Target identity.</typeparam>
/// <typeparam name="T">Target row.</typeparam>
/// <param name="identity">Reads the original key.</param>
/// <param name="output">Optional projection of affected rows.</param>
internal sealed class SqlMergeBatch<TKey, T>(Func<T, TKey> identity, SqlReturning<T>? output)
    where TKey : notnull
{
    /// <summary>Ordered branches grouped by available inputs.</summary>
    private readonly Dictionary<string, List<Func<T, bool>>> _branches = [];

    /// <summary>Identities to vacate before adding any rows.</summary>
    private readonly List<TKey> _removed = [];

    /// <summary>Final rows to install.</summary>
    private readonly List<T> _added = [];

    /// <summary>Gets the count of changed rows.</summary>
    internal long Count { get; private set; }

    /// <summary>Registers a branch with its bound expressions.</summary>
    /// <param name="clause">Branch definition.</param>
    /// <param name="filter">Action condition.</param>
    /// <param name="create">Replacement or insert constructor.</param>
    internal void Add(SqlMergeClause clause, Func<T, bool> filter, Func<T, T>? create)
    {
        ref var branches = ref System.Runtime.InteropServices.CollectionsMarshal.GetValueRefOrAddDefault(_branches, clause.Scope, out _);
        branches ??= [];

        var skip = clause.Action["skip"].Success;
        var insert = clause.Scope == SqlMergeClause.Incoming;
        branches.Add(row =>
        {
            if (!filter(row))
            {
                return false;
            }

            if (!skip)
            {
                Change(row, create, insert);
            }

            return true;
        });
    }

    /// <summary>Applies the first eligible branch for each target and unmatched source.</summary>
    /// <param name="table">Statement destination.</param>
    /// <param name="source">Stable source positions.</param>
    /// <param name="token">Cancellation before publication.</param>
    /// <exception cref="InvalidOperationException">Multiple source actions modify one target.</exception>
    internal void Execute(Table<TKey, T> table, SqlMergeSource<T> source, CancellationToken token)
    {
        var before = table.Current;
        Action<T> accept = row => Apply(SqlMergeClause.Both, row);
        foreach (var pair in before.Rows)
        {
            token.ThrowIfCancellationRequested();
            var prior = Count;
            if (!source.Match(pair.Value, accept))
            {
                Apply(SqlMergeClause.Stored, pair.Value);
            }
            else if (Count > prior + 1)
            {
                throw new InvalidOperationException("Multiple merge actions would change the same target row.");
            }
        }

        source.Unmatched(() => Apply(SqlMergeClause.Incoming, default!));
        table.ApplyChanges(before, _removed, _added, token);
    }

    /// <summary>Stages a single change and its optional projection.</summary>
    /// <param name="row">Original target, absent for inserts.</param>
    /// <param name="create">Row constructor, absent for deletions.</param>
    /// <param name="insert">Whether to retain all original keys.</param>
    private void Change(T row, Func<T, T>? create, bool insert)
    {
        if (!insert)
        {
            _removed.Add(identity(row));
        }

        if (create is null)
        {
            output?.Add(row, "DELETE");
        }
        else
        {
            var replacement = create(row);
            _added.Add(replacement);
            output?.Add(replacement, insert ? "INSERT" : "UPDATE");
        }

        Count++;
    }

    /// <summary>Tests eligible branches in statement order.</summary>
    /// <param name="scope">Available inputs.</param>
    /// <param name="row">Original target.</param>
    private void Apply(string scope, T row)
    {
        if (_branches.TryGetValue(scope, out var branches))
        {
            foreach (var branch in branches)
            {
                if (branch(row))
                {
                    return;
                }
            }
        }
    }
}
