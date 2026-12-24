// Copyright (c) 2019-2026 Chris Pulman and contributors. All rights reserved.
// Chris Pulman and contributors licenses this file to you under the MIT license.
// See the LICENSE file in the project root for full license information.

using System.Runtime.CompilerServices;
using System.Runtime.InteropServices;

namespace ReactiveDB;

/// <summary>SQL inner hash joins that buffer the right input and stream the left input.</summary>
public static class JoinExtensions
{
    /// <summary>Joins asynchronous rows.</summary>
    /// <typeparam name="TLeft">Left row type.</typeparam>
    /// <param name="source">Left input.</param>
    extension<TLeft>(IAsyncEnumerable<TLeft> source)
    {
        /// <summary>Produces every matching pair in encounter order. Null keys never match.</summary>
        /// <typeparam name="TRight">Right row type.</typeparam>
        /// <typeparam name="TKey">Key type.</typeparam>
        /// <typeparam name="TResult">Result type.</typeparam>
        /// <param name="right">Right input.</param>
        /// <param name="leftKeySelector">Left key selector.</param>
        /// <param name="rightKeySelector">Right key selector.</param>
        /// <param name="resultSelector">Result projection.</param>
        /// <param name="comparer">Key comparer.</param>
        /// <param name="cancellationToken">Cancellation token.</param>
        /// <returns>Matching pairs.</returns>
        /// <exception cref="ArgumentNullException">An input stream or selector is null.</exception>
        [MethodImpl(MethodImplOptions.AggressiveInlining)]
        public IAsyncEnumerable<TResult> InnerHashJoin<TRight, TKey, TResult>(
            IAsyncEnumerable<TRight> right,
            Func<TLeft, TKey> leftKeySelector,
            Func<TRight, TKey> rightKeySelector,
            Func<TLeft, TRight, TResult> resultSelector,
            IEqualityComparer<TKey>? comparer,
            CancellationToken cancellationToken)
            where TKey : notnull
        {
            ArgumentNullException.ThrowIfNull(resultSelector);
            return source.OuterHashJoin(right, leftKeySelector, rightKeySelector, (resultSelector, null, null), comparer, cancellationToken);
        }

        /// <summary>Includes unmatched rows for each side with a supplied projection. Null keys never match.</summary>
        /// <typeparam name="TRight">Right row type.</typeparam>
        /// <typeparam name="TKey">Key type.</typeparam>
        /// <typeparam name="TResult">Result type.</typeparam>
        /// <param name="right">Right input.</param>
        /// <param name="leftKeySelector">Left key selector.</param>
        /// <param name="rightKeySelector">Right key selector.</param>
        /// <param name="project">Matched projection and optional left-only and right-only projections.</param>
        /// <param name="comparer">Key comparer.</param>
        /// <param name="cancellationToken">Cancellation token.</param>
        /// <returns>Matching pairs.</returns>
        /// <exception cref="ArgumentNullException">An input stream, key selector or matched projection is null.</exception>
        public IAsyncEnumerable<TResult> OuterHashJoin<TRight, TKey, TResult>(
            IAsyncEnumerable<TRight> right,
            Func<TLeft, TKey> leftKeySelector,
            Func<TRight, TKey> rightKeySelector,
            (Func<TLeft, TRight, TResult> Both, Func<TLeft, TResult>? Left, Func<TRight, TResult>? Right) project,
            IEqualityComparer<TKey>? comparer,
            CancellationToken cancellationToken)
            where TKey : notnull
        {
            ArgumentNullException.ThrowIfNull(source);
            ArgumentNullException.ThrowIfNull(right);
            ArgumentNullException.ThrowIfNull(leftKeySelector);
            ArgumentNullException.ThrowIfNull(rightKeySelector);
            ArgumentNullException.ThrowIfNull(project.Both);
            return JoinCore(source, right, leftKeySelector, rightKeySelector, project, comparer, cancellationToken);
        }

        /// <summary>Filters left rows by the existence of a matching non-null key.</summary>
        /// <typeparam name="TRight">Right row type.</typeparam>
        /// <typeparam name="TKey">Key type.</typeparam>
        /// <param name="right">Right input.</param>
        /// <param name="leftKeySelector">Left key selector.</param>
        /// <param name="rightKeySelector">Right key selector.</param>
        /// <param name="comparer">Key comparer.</param>
        /// <param name="cancellationToken">Cancellation token.</param>
        /// <returns>Qualifying left rows.</returns>
        public IAsyncEnumerable<TLeft> SemiJoin<TRight, TKey>(
            IAsyncEnumerable<TRight> right,
            Func<TLeft, TKey> leftKeySelector,
            Func<TRight, TKey> rightKeySelector,
            IEqualityComparer<TKey>? comparer,
            CancellationToken cancellationToken)
            where TKey : notnull
        {
            ArgumentNullException.ThrowIfNull(source);
            ArgumentNullException.ThrowIfNull(right);
            ArgumentNullException.ThrowIfNull(leftKeySelector);
            ArgumentNullException.ThrowIfNull(rightKeySelector);
            return FilterCore(source, right, leftKeySelector, rightKeySelector, comparer, true, cancellationToken);
        }

        /// <summary>Filters left rows by the absence of a matching non-null key.</summary>
        /// <typeparam name="TRight">Right row type.</typeparam>
        /// <typeparam name="TKey">Key type.</typeparam>
        /// <param name="right">Right input.</param>
        /// <param name="leftKeySelector">Left key selector.</param>
        /// <param name="rightKeySelector">Right key selector.</param>
        /// <param name="comparer">Key comparer.</param>
        /// <param name="cancellationToken">Cancellation token.</param>
        /// <returns>Qualifying left rows.</returns>
        public IAsyncEnumerable<TLeft> AntiJoin<TRight, TKey>(
            IAsyncEnumerable<TRight> right,
            Func<TLeft, TKey> leftKeySelector,
            Func<TRight, TKey> rightKeySelector,
            IEqualityComparer<TKey>? comparer,
            CancellationToken cancellationToken)
            where TKey : notnull
        {
            ArgumentNullException.ThrowIfNull(source);
            ArgumentNullException.ThrowIfNull(right);
            ArgumentNullException.ThrowIfNull(leftKeySelector);
            ArgumentNullException.ThrowIfNull(rightKeySelector);
            return FilterCore(source, right, leftKeySelector, rightKeySelector, comparer, false, cancellationToken);
        }
    }

    /// <summary>Executes the join.</summary>
    /// <typeparam name="TLeft">Left type.</typeparam>
    /// <typeparam name="TRight">Right type.</typeparam>
    /// <typeparam name="TKey">Key type.</typeparam>
    /// <typeparam name="TResult">Result type.</typeparam>
    /// <param name="left">Left input.</param>
    /// <param name="right">Right input.</param>
    /// <param name="leftKey">Left selector.</param>
    /// <param name="rightKey">Right selector.</param>
    /// <param name="project">Projection.</param>
    /// <param name="comparer">Comparer.</param>
    /// <param name="cancellationToken">Cancellation token.</param>
    /// <returns>Joined rows.</returns>
    private static async IAsyncEnumerable<TResult> JoinCore<TLeft, TRight, TKey, TResult>(
        IAsyncEnumerable<TLeft> left,
        IAsyncEnumerable<TRight> right,
        Func<TLeft, TKey> leftKey,
        Func<TRight, TKey> rightKey,
        (Func<TLeft, TRight, TResult> Both, Func<TLeft, TResult>? Left, Func<TRight, TResult>? Right) project,
        IEqualityComparer<TKey>? comparer,
        [EnumeratorCancellation] CancellationToken cancellationToken)
        where TKey : notnull
    {
        var index = new Dictionary<TKey, (TRight First, List<TRight>? Duplicates)>(comparer);
        var (nulls, matched) = await IndexAsync(right, rightKey, index, project.Right is not null, cancellationToken).ConfigureAwait(false);
        cancellationToken.ThrowIfCancellationRequested();
        await foreach (var row in left.WithCancellation(cancellationToken).ConfigureAwait(false))
        {
            cancellationToken.ThrowIfCancellationRequested();
            var key = leftKey(row);
            if (key is not null && index.TryGetValue(key, out var bucket))
            {
                _ = matched?.Add(key);
                cancellationToken.ThrowIfCancellationRequested();
                yield return project.Both(row, bucket.First);
                if (bucket.Duplicates is null)
                {
                    continue;
                }

                foreach (var match in bucket.Duplicates)
                {
                    cancellationToken.ThrowIfCancellationRequested();
                    yield return project.Both(row, match);
                }
            }
            else if (project.Left is not null)
            {
                yield return project.Left(row);
            }
        }

        cancellationToken.ThrowIfCancellationRequested();
        if (project.Right is not null)
        {
            foreach (var row in Unmatched(index, matched!, nulls, cancellationToken))
            {
                cancellationToken.ThrowIfCancellationRequested();
                yield return project.Right(row);
            }
        }
    }

    /// <summary>Builds the hash index and retains null rows only when required.</summary>
    /// <typeparam name="TKey">Key type.</typeparam>
    /// <typeparam name="TRight">Input row type.</typeparam>
    /// <param name="right">Build input.</param>
    /// <param name="selector">Key selector.</param>
    /// <param name="index">Destination buckets.</param>
    /// <param name="keepNulls">Whether unmatched right rows are needed.</param>
    /// <param name="cancellationToken">Cancellation token.</param>
    /// <returns>Unmatchable rows and optional match tracking for right-side output.</returns>
    private static async ValueTask<(List<TRight> Nulls, HashSet<TKey>? Matched)> IndexAsync<TKey, TRight>(
        IAsyncEnumerable<TRight> right,
        Func<TRight, TKey> selector,
        Dictionary<TKey, (TRight First, List<TRight>? Duplicates)> index,
        bool keepNulls,
        CancellationToken cancellationToken)
        where TKey : notnull
    {
        var limits = SqlStatementLimits.Active;
        var retained = 0L;
        var nulls = new List<TRight>();
        await using var cursor = right.GetAsyncEnumerator(cancellationToken);
        while (await cursor.MoveNextAsync().ConfigureAwait(false))
        {
            cancellationToken.ThrowIfCancellationRequested();
            var row = cursor.Current;
            if (selector(row) is { } key)
            {
                retained++;
                limits.CheckBuffer(retained);
                Add(index, key, row);
            }
            else if (keepNulls)
            {
                retained++;
                limits.CheckBuffer(retained);
                nulls.Add(row);
            }
        }

        cancellationToken.ThrowIfCancellationRequested();
        return (nulls, keepNulls ? new HashSet<TKey>(index.Comparer) : null);
    }

    /// <summary>Appends one value to the matching bucket.</summary>
    /// <typeparam name="TKey">Key type.</typeparam>
    /// <typeparam name="TRight">Row type.</typeparam>
    /// <param name="index">Bucket index.</param>
    /// <param name="key">Join key.</param>
    /// <param name="row">Value to append.</param>
    private static void Add<TKey, TRight>(Dictionary<TKey, (TRight First, List<TRight>? Duplicates)> index, TKey key, TRight row)
        where TKey : notnull
    {
        ref var bucket = ref CollectionsMarshal.GetValueRefOrAddDefault(index, key, out var exists);
        if (exists)
        {
            (bucket.Duplicates ??= []).Add(row);
        }
        else
        {
            bucket.First = row;
        }
    }

    /// <summary>Enumerates right buckets without a matching left key.</summary>
    /// <typeparam name="TKey">Join key type.</typeparam>
    /// <typeparam name="TRight">Right row type.</typeparam>
    /// <param name="index">Buffered right rows.</param>
    /// <param name="matched">Keys observed on both sides.</param>
    /// <param name="nulls">Unmatchable null-key rows.</param>
    /// <param name="cancellationToken">Scan cancellation.</param>
    /// <returns>Unmatched rows.</returns>
    private static IEnumerable<TRight> Unmatched<TKey, TRight>(
        Dictionary<TKey, (TRight First, List<TRight>? Duplicates)> index,
        HashSet<TKey> matched,
        List<TRight> nulls,
        CancellationToken cancellationToken)
        where TKey : notnull
    {
        foreach (var item in nulls)
        {
            yield return item;
        }

        foreach (var pair in index)
        {
            cancellationToken.ThrowIfCancellationRequested();
            if (!matched.Contains(pair.Key))
            {
                yield return pair.Value.First;
                if (pair.Value.Duplicates is null)
                {
                    continue;
                }

                foreach (var item in pair.Value.Duplicates)
                {
                    yield return item;
                }
            }
        }
    }

    /// <summary>Executes a semi or anti join using only distinct right keys.</summary>
    /// <typeparam name="TLeft">Left row type.</typeparam>
    /// <typeparam name="TRight">Right row type.</typeparam>
    /// <typeparam name="TKey">Join key type.</typeparam>
    /// <param name="left">Rows to filter.</param>
    /// <param name="right">Rows to index.</param>
    /// <param name="leftKey">Left selector.</param>
    /// <param name="rightKey">Right selector.</param>
    /// <param name="comparer">Key comparison.</param>
    /// <param name="includeMatches">Whether matches qualify.</param>
    /// <param name="cancellationToken">Cancels the join.</param>
    /// <returns>Selected left rows.</returns>
    private static async IAsyncEnumerable<TLeft> FilterCore<TLeft, TRight, TKey>(
        IAsyncEnumerable<TLeft> left,
        IAsyncEnumerable<TRight> right,
        Func<TLeft, TKey> leftKey,
        Func<TRight, TKey> rightKey,
        IEqualityComparer<TKey>? comparer,
        bool includeMatches,
        [EnumeratorCancellation] CancellationToken cancellationToken)
        where TKey : notnull
    {
        cancellationToken.ThrowIfCancellationRequested();
        var limits = SqlStatementLimits.Active;
        var keys = new HashSet<TKey>(comparer);
        await foreach (var row in right.WithCancellation(cancellationToken).ConfigureAwait(false))
        {
            cancellationToken.ThrowIfCancellationRequested();
            if (rightKey(row) is not { } key)
            {
                continue;
            }

            if (keys.Count == limits.BufferRows)
            {
                if (keys.Contains(key))
                {
                    continue;
                }

                limits.CheckBuffer(keys.Count + 1L);
            }

            _ = keys.Add(key);
        }

        cancellationToken.ThrowIfCancellationRequested();
        await foreach (var row in left.WithCancellation(cancellationToken).ConfigureAwait(false))
        {
            cancellationToken.ThrowIfCancellationRequested();
            var match = leftKey(row) is { } key && keys.Contains(key);
            if (match == includeMatches)
            {
                yield return row;
            }
        }
    }
}
