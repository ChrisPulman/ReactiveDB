// Copyright (c) 2019-2026 Chris Pulman and contributors. All rights reserved.
// Chris Pulman and contributors licenses this file to you under the MIT license.
// See the LICENSE file in the project root for full license information.

using Row = System.Collections.Generic.IReadOnlyDictionary<string, object?>;

namespace ReactiveDB;

/// <summary>Tracks matched source positions independently of the selected operation.</summary>
/// <typeparam name="T">Destination row type.</typeparam>
/// <param name="rows">Buffered source snapshot.</param>
/// <param name="join">Current source binding.</param>
/// <param name="predicate">General ON condition.</param>
/// <param name="token">Cancellation during a scan.</param>
internal sealed class SqlMergeSource<T>(Row[] rows, SqlMutationJoin<T> join, Func<T, bool> predicate, CancellationToken token)
{
    /// <summary>Source rows matched by at least one target.</summary>
    private readonly bool[] _matched = new bool[rows.Length];

    /// <summary>First source position for each equality key.</summary>
    private Dictionary<object, int>? _first;

    /// <summary>Lookup for indexed target keys.</summary>
    private Func<T, object?>? _key;

    /// <summary>Next position with the same key, encoded as position plus one.</summary>
    private int[]? _next;

    /// <summary>Builds a reverse chain so the first match is in source order.</summary>
    /// <param name="key">Direct equality accessors.</param>
    internal void Index((Func<T, object?> Read, string Field, bool Safe) key)
    {
        var keys = new SqlJoinKeys([], key.Safe);
        var indexHeads = new Dictionary<object, int>(rows.Length, keys);
        _first = indexHeads;
        _key = row => keys.Scalar(key.Read(row));
        _next = new int[rows.Length];
        for (var index = rows.Length - 1; index >= 0; index--)
        {
            token.ThrowIfCancellationRequested();
            if (keys.Scalar(rows[index][key.Field]) is not { } value)
            {
                continue;
            }

            ref var head = ref System.Runtime.InteropServices.CollectionsMarshal.GetValueRefOrAddDefault(indexHeads, value, out _);
            _next[index] = head;
            head = index + 1;
        }
    }

    /// <summary>Finds all source rows matching one target.</summary>
    /// <param name="target">Original row.</param>
    /// <param name="accept">Selects an action for a matching pair.</param>
    /// <returns>Whether the target had any matches.</returns>
    internal bool Match(T target, Action<T> accept)
    {
        if (_key is null)
        {
            return Scan(target, accept);
        }

        if (_key(target) is not { } value || !_first!.TryGetValue(value, out var position))
        {
            return false;
        }

        while (position != 0)
        {
            token.ThrowIfCancellationRequested();
            var index = position - 1;
            _matched[index] = true;
            join.Select(rows[index]);
            accept(target);

            position = _next![index];
        }

        return true;
    }

    /// <summary>Evaluates inserts only after matching every original destination row.</summary>
    /// <param name="insert">Processes the selected source row.</param>
    internal void Unmatched(Action insert)
    {
        for (var index = 0; index < rows.Length; index++)
        {
            token.ThrowIfCancellationRequested();
            if (_matched[index])
            {
                continue;
            }

            join.Select(rows[index]);
            insert();
        }
    }

    /// <summary>Evaluates arbitrary conditions against the original inputs.</summary>
    /// <param name="target">Original row.</param>
    /// <param name="accept">Evaluates matched clauses.</param>
    /// <returns>Whether the target had any matches.</returns>
    private bool Scan(T target, Action<T> accept)
    {
        var found = false;
        for (var index = 0; index < rows.Length; index++)
        {
            token.ThrowIfCancellationRequested();
            join.Select(rows[index]);
            if (!predicate(target))
            {
                continue;
            }

            found = true;
            _matched[index] = true;
            accept(target);
        }

        return found;
    }
}
