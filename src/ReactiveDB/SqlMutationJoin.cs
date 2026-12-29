// Copyright (c) 2019-2026 Chris Pulman and contributors. All rights reserved.
// Chris Pulman and contributors licenses this file to you under the MIT license.
// See the LICENSE file in the project root for full license information.

using Row = System.Collections.Generic.IReadOnlyDictionary<string, object?>;

namespace ReactiveDB;

/// <summary>Matches each original target row to at most one buffered source row.</summary>
/// <typeparam name="T">Typed destination row.</typeparam>
internal sealed partial class SqlMutationJoin<T>
{
    /// <summary>Bound source query.</summary>
    private readonly SqlResult _source;

    /// <summary>Source row selected for the current target transformation.</summary>
    private Row? _current;

    /// <summary>Initializes a new instance of the <see cref="SqlMutationJoin{T}"/> class.</summary>
    /// <param name="target">Target correlation name.</param>
    /// <param name="source">Bound source and correlation name.</param>
    /// <param name="bindings">Destination accessors, extended with source fields.</param>
    /// <exception cref="ArgumentException">The sources have the same alias.</exception>
    internal SqlMutationJoin(string target, (string Alias, SqlResult Input) source, Dictionary<string, Func<T, object?>> bindings)
    {
        if (source.Alias.Equals(target, StringComparison.OrdinalIgnoreCase))
        {
            throw new ArgumentException("Give each mutation input a distinct alias.", nameof(source));
        }

        _source = source.Input;
        foreach (var name in _source.Names)
        {
            Func<T, object?> read = _ => _current![name];
            bindings.Add($"{source.Alias}.{name}", read);
            if (!bindings.TryAdd(name, read))
            {
                _ = bindings.Remove(name);
            }
        }

        Alias = source.Alias;
    }

    /// <summary>Gets the bound source for predicates requiring asynchronous evaluation.</summary>
    internal IAsyncEnumerable<Row> Rows => _source.Rows;

    /// <summary>Gets the source rows that the predicate can visit for one target row.</summary>
    internal int Candidates { get; private set; } = 1;

    /// <summary>Gets the correlation name of the read-only source.</summary>
    private string Alias { get; }

    /// <summary>Sets the source row for a merge action.</summary>
    /// <param name="row">Current source row.</param>
    internal void Select(Row row) => _current = row;

    /// <summary>Builds an equality lookup or a general predicate scan.</summary>
    /// <param name="condition">Outer WHERE clause.</param>
    /// <param name="columns">Original destination schema.</param>
    /// <param name="filter">Validated predicate over both inputs.</param>
    /// <param name="token">Statement cancellation.</param>
    /// <returns>Filter that retains the matching source through the immediate update.</returns>
    internal ValueTask<Func<T, bool>> MatchAsync(string condition, IReadOnlyDictionary<string, Func<T, object?>> columns, Func<T, bool> filter, CancellationToken token)
    {
        var index = Key(condition, columns);
        return index is null ? ScanAsync(filter, token) : IndexAsync(index, token);
    }

    /// <summary>Resolves a direct comparison between target and source.</summary>
    /// <param name="condition">Join condition.</param>
    /// <param name="columns">Target columns.</param>
    /// <returns>Selectors for indexable equality.</returns>
    private (Func<T, object?> Read, string Field, bool Safe)? Component(string condition, IReadOnlyDictionary<string, Func<T, object?>> columns)
    {
        var match = SqlJoinSchema.Equality.Match(condition);
        if (match.Success)
        {
            var groups = match.Groups;
            var x = groups["x"].Value;
            var y = groups["y"].Value;
            var left = Source(groups["a"].Value, x);
            var right = Source(groups["b"].Value, y);
            if (left != right && columns.TryGetValue(left ? y : x, out var read))
            {
                return (read, left ? x : y, groups["safe"].Success);
            }
        }

        return null;
    }

    /// <summary>Resolves ownership after the predicate binder rejects ambiguous names.</summary>
    /// <param name="alias">Explicit qualifier or empty string.</param>
    /// <param name="field">Column name.</param>
    /// <returns>Whether the field belongs to the joined input.</returns>
    private bool Source(string alias, string field) =>
        alias.Length == 0
            ? Array.Exists(_source.Names, name => field.Equals(name, StringComparison.OrdinalIgnoreCase))
            : alias.Equals(Alias, StringComparison.OrdinalIgnoreCase);

    /// <summary>Indexes first matches using the same numeric and null semantics as SELECT joins.</summary>
    /// <param name="plan">Bound source and probe accessors.</param>
    /// <param name="token">Statement cancellation.</param>
    /// <returns>Indexed target predicate.</returns>
    private async ValueTask<Func<T, bool>> IndexAsync(SqlMutationPlan<T> plan, CancellationToken token)
    {
        var limits = SqlStatementLimits.Active;
        var lookup = new Dictionary<object, Row>(plan.Comparer);
        var departure = new AsyncWork.Departure(AsyncWork.ScanBatch);
        await using var cursor = _source.Rows.GetAsyncEnumerator(token);
        while (await cursor.MoveNextAsync().ConfigureAwait(false))
        {
            token.ThrowIfCancellationRequested();
            await departure.Visit(token);
            var row = cursor.Current;
            if (plan.Source(row) is not { } key)
            {
                continue;
            }

            if (lookup.Count == limits.BufferRows)
            {
                if (lookup.ContainsKey(key))
                {
                    continue;
                }

                limits.CheckBuffer(lookup.Count + 1L);
            }

            _ = lookup.TryAdd(key, row);
        }

        return row => plan.Probe(row) is { } key && lookup.TryGetValue(key, out _current);
    }

    /// <summary>Scans a stable input for the first matching row, including cross products.</summary>
    /// <param name="filter">General SQL condition.</param>
    /// <param name="token">Statement cancellation.</param>
    /// <returns>Predicate with current source access.</returns>
    private async ValueTask<Func<T, bool>> ScanAsync(Func<T, bool> filter, CancellationToken token)
    {
        var rows = await SqlStatementLimits.Active.CollectAsync(_source.Rows, token).ConfigureAwait(false);
        Candidates = Math.Max(rows.Count, 1);
        return target =>
        {
            foreach (var row in rows)
            {
                token.ThrowIfCancellationRequested();
                _current = row;
                if (filter(target))
                {
                    return true;
                }
            }

            return false;
        };
    }
}
