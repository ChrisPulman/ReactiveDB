// Copyright (c) 2019-2026 Chris Pulman and contributors. All rights reserved.
// Chris Pulman and contributors licenses this file to you under the MIT license.
// See the LICENSE file in the project root for full license information.

using System.Runtime.CompilerServices;

using Row = System.Collections.Generic.IReadOnlyDictionary<string, object?>;

namespace ReactiveDB;

/// <summary>Streams first occurrences or sorts only the best row retained for each key.</summary>
/// <typeparam name="T">Input row type.</typeparam>
/// <param name="keys">Unique expressions.</param>
/// <param name="columns">Source accessors.</param>
/// <param name="order">Sort specification.</param>
/// <param name="project">Output projection.</param>
/// <param name="cache">Whether to retain volatile projections.</param>
internal sealed partial class SqlDistinct<T>(
    string[] keys,
    Dictionary<string, Func<T, object?>> columns,
    SqlOrder[] order,
    Func<T, Row> project,
    bool cache)
{
    /// <summary>Prebound key expressions.</summary>
    private readonly Func<T, object?>[] _read = Array.ConvertAll(keys, name => ResolveKey(name, columns));

    /// <summary>Prebound sort expressions.</summary>
    private readonly Func<T, object?>[] _sort = Array.ConvertAll(order, term => columns[term.Name]);

    /// <summary>Resolves a projected alias or binds a hidden key against the same source scope.</summary>
    /// <param name="name">Key label or expression.</param>
    /// <param name="columns">Available readers.</param>
    /// <returns>The reader shared by scalar and batch binding.</returns>
    internal static Func<T, object?> ResolveKey(string name, Dictionary<string, Func<T, object?>> columns) =>
        columns.TryGetValue(name, out var read) ? read : new SqlExpression<T>(name, columns).Bind();

    /// <summary>Eliminates duplicates before applying the page.</summary>
    /// <param name="source">Input stream.</param>
    /// <param name="filter">Optional row predicate.</param>
    /// <param name="page">Rows to skip and take.</param>
    /// <param name="token">Cancellation.</param>
    /// <returns>Unique output.</returns>
    internal IAsyncEnumerable<Row> Run(
        IAsyncEnumerable<T> source,
        Func<T, bool?>? filter,
        (int Offset, int Limit, bool WithTies) page,
        CancellationToken token) =>
        SqlStatementLimits.Active.QueryMemoryBytes < long.MaxValue
            ? RunBudgeted(source, filter, page, token)
            : RunInMemory(source, filter, page, token);

    /// <summary>Compares validated integer terms without general numeric conversion.</summary>
    /// <param name="term">Ordering policy.</param>
    /// <param name="left">First validated term.</param>
    /// <param name="right">Second validated term.</param>
    /// <returns>Signed ordering result.</returns>
    [MethodImpl(MethodImplOptions.AggressiveInlining)]
    private static int CompareTerm(in SqlOrder term, object? left, object? right)
    {
        if (left is int a && right is int b)
        {
            return term.Descending ? b.CompareTo(a) : a.CompareTo(b);
        }

        if (left is long x && right is long y)
        {
            return term.Descending ? y.CompareTo(x) : x.CompareTo(y);
        }

        return term.Compare(left, right);
    }

    /// <summary>Checks the optional filter.</summary>
    /// <param name="filter">Predicate.</param>
    /// <param name="item">Source row.</param>
    /// <returns>Whether the row failed the predicate.</returns>
    [MethodImpl(MethodImplOptions.AggressiveInlining)]
    private static bool Rejected(Func<T, bool?>? filter, T item) => filter is not null && filter(item) != true;

    /// <summary>Consumes at most one offset unit per new tuple.</summary>
    /// <param name="offset">Remaining offset.</param>
    /// <returns>Whether to skip this row.</returns>
    private static bool Skip(ref int offset)
    {
        if (offset == 0)
        {
            return false;
        }

        offset--;
        return true;
    }

    /// <summary>Eliminates duplicates with the original in-memory plans.</summary>
    /// <param name="source">Input stream.</param>
    /// <param name="filter">Optional row predicate.</param>
    /// <param name="page">Rows to skip and take.</param>
    /// <param name="token">Cancellation.</param>
    /// <returns>Unique output.</returns>
    private async IAsyncEnumerable<Row> RunInMemory(
        IAsyncEnumerable<T> source,
        Func<T, bool?>? filter,
        (int Offset, int Limit, bool WithTies) page,
        [EnumeratorCancellation] CancellationToken token)
    {
        if (page.Limit == 0)
        {
            yield break;
        }

        var key = new object?[keys.Length];
        var sort = new object?[order.Length];
        var winners = new List<Winner>();
        var state = CreateState(page, winners);
        long position = 0;
        await using (var cursor = source.GetAsyncEnumerator(token))
        {
            while (await cursor.MoveNextAsync().ConfigureAwait(false))
            {
                token.ThrowIfCancellationRequested();
                var item = cursor.Current;
                if (Rejected(filter, item))
                {
                    continue;
                }

                var output = Cached(item);
                ReadKey(item, output, key);
                if (order.Length != 0)
                {
                    var candidate = new Winner(item, output, sort, position);
                    position++;
                    sort = Retain(winners, state, ref key, candidate);
                    continue;
                }

                _ = state.Index!.Locate(ref key, out var exists);
                if (exists || Skip(ref page.Offset))
                {
                    continue;
                }

                yield return Output(output, item);
                page.Limit--;
                if (page.Limit == 0)
                {
                    yield break;
                }
            }
        }

        if (order.Length == 0)
        {
            yield break;
        }

        await AsyncWork.SortAsync(winners, Compare, token).ConfigureAwait(false);
        var count = PageCount(winners, page);
        for (var i = 0; i < count; i++)
        {
            token.ThrowIfCancellationRequested();
            var winner = winners[i + page.Offset];
            yield return Output(winner.Output, winner.Item);
        }
    }

    /// <summary>Includes all peers of the boundary after duplicate elimination.</summary>
    /// <param name="winners">Ordered distinct rows.</param>
    /// <param name="page">Requested page.</param>
    /// <returns>Retained row count.</returns>
    private int PageCount(List<Winner> winners, (int Offset, int Limit, bool WithTies) page)
    {
        var count = Math.Min(page.Limit, winners.Count - page.Offset);
        if (!page.WithTies || count <= 0)
        {
            return count;
        }

        var end = page.Offset + count;
        while (end < winners.Count && Peers(winners[end - 1], winners[end]))
        {
            end++;
        }

        return end - page.Offset;
    }

    /// <summary>Compares ordering keys without source positions.</summary>
    /// <param name="left">First retained row.</param>
    /// <param name="right">Second retained row.</param>
    /// <returns>Whether the rows have equal ordering keys.</returns>
    [MethodImpl(MethodImplOptions.AggressiveInlining)]
    private bool Peers(Winner left, Winner right) => Peers(left.Sort, right.Sort);

    /// <summary>Compares ordering tuples without source positions.</summary>
    /// <param name="left">First ordering tuple.</param>
    /// <param name="right">Second ordering tuple.</param>
    /// <returns>Whether all sort terms compare equal.</returns>
    private bool Peers(object?[] left, object?[] right)
    {
        for (var index = 0; index < order.Length; index++)
        {
            if (order[index].Compare(left[index], right[index]) != 0)
            {
                return false;
            }
        }

        return true;
    }

    /// <summary>Evaluates volatile expressions once per accepted row.</summary>
    /// <param name="item">Source row.</param>
    /// <returns>Cached output if required.</returns>
    [MethodImpl(MethodImplOptions.AggressiveInlining)]
    private Row? Cached(T item) => cache ? project(item) : null;

    /// <summary>Projects on demand.</summary>
    /// <param name="output">Cached row.</param>
    /// <param name="item">Input.</param>
    /// <returns>Projected row.</returns>
    [MethodImpl(MethodImplOptions.AggressiveInlining)]
    private Row Output(Row? output, T item) => output ?? project(item);

    /// <summary>Reads the unique tuple, reusing volatile values.</summary>
    /// <param name="item">Source row.</param>
    /// <param name="output">Cached output.</param>
    /// <param name="key">Tuple buffer.</param>
    private void ReadKey(T item, Row? output, object?[] key)
    {
        for (var i = 0; i < keys.Length; i++)
        {
            key[i] = output is not null && output.TryGetValue(keys[i], out var value) ? value : _read[i](item);
        }
    }

    /// <summary>Retains the earliest ordered candidate and recycles the discarded sort tuple.</summary>
    /// <param name="winners">Current representatives.</param>
    /// <param name="state">Full or bounded winner index.</param>
    /// <param name="key">Reusable distinct tuple.</param>
    /// <param name="candidate">New row.</param>
    /// <returns>Scratch space for the next row.</returns>
    private object?[] Retain(List<Winner> winners, (SqlIntegerSetSlots? Index, SqlWinnerPage<object?, Winner>? Page) state, ref object?[] key, Winner candidate)
    {
        for (var i = 0; i < order.Length; i++)
        {
            var raw = candidate.Output is not null && candidate.Output.TryGetValue(order[i].Name, out var value) ? value : _sort[i](candidate.Item);
            candidate.Sort[i] = order[i].Validate(raw);
        }

        if (state.Page is not null)
        {
            return state.Page.Offer(ref key, candidate)?.Sort ?? new object?[candidate.Sort.Length];
        }

        var slot = state.Index!.Locate(ref key, out _);
        if (slot == winners.Count)
        {
            winners.Add(candidate);
            return new object?[order.Length];
        }

        var previous = winners[slot];
        if (Compare(candidate, previous) >= 0)
        {
            return candidate.Sort;
        }

        winners[slot] = candidate;
        return previous.Sort;
    }

    /// <summary>Breaks ties using source position.</summary>
    /// <param name="left">First candidate.</param>
    /// <param name="right">Second candidate.</param>
    /// <returns>Relative order.</returns>
    private int Compare(Winner left, Winner right)
    {
        for (var i = 0; i < order.Length; i++)
        {
            var result = CompareTerm(order[i], left.Sort[i], right.Sort[i]);
            if (result != 0)
            {
                return result;
            }
        }

        return left.Position.CompareTo(right.Position);
    }

    /// <summary>One representative per tuple.</summary>
    /// <param name="Item">Input row.</param>
    /// <param name="Output">Cached volatile output.</param>
    /// <param name="Sort">Sort tuple.</param>
    /// <param name="Position">Original position.</param>
    private readonly record struct Winner(T Item, Row? Output, object?[] Sort, long Position);
}
