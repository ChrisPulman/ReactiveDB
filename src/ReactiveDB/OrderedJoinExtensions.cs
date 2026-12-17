// Copyright (c) 2019-2026 Chris Pulman and contributors. All rights reserved.
// Chris Pulman and contributors licenses this file to you under the MIT license.
// See the LICENSE file in the project root for full license information.

using System.Runtime.CompilerServices;

namespace ReactiveDB;

/// <summary>Joins asynchronous sequences by position or nearest ordered value.</summary>
public static class OrderedJoinExtensions
{
    /// <summary>Pairs rows of the source with another stream.</summary>
    /// <typeparam name="TLeft">Source row type.</typeparam>
    /// <param name="source">Left input.</param>
    extension<TLeft>(IAsyncEnumerable<TLeft> source)
    {
        /// <summary>Pairs rows by position and emits the remaining rows of the longer input.</summary>
        /// <typeparam name="TRight">Right input type.</typeparam>
        /// <typeparam name="TResult">Projected result type.</typeparam>
        /// <param name="right">Second stream.</param>
        /// <param name="project">Projections for paired, left-only and right-only rows.</param>
        /// <param name="cancellationToken">Scan cancellation.</param>
        /// <returns>Rows in input order, without buffering either stream.</returns>
        public IAsyncEnumerable<TResult> PositionalJoin<TRight, TResult>(
            IAsyncEnumerable<TRight> right,
            (Func<TLeft, TRight, TResult> Both, Func<TLeft, TResult> Left, Func<TRight, TResult> Right) project,
            CancellationToken cancellationToken)
        {
            ArgumentNullException.ThrowIfNull(source);
            ArgumentNullException.ThrowIfNull(right);
            ArgumentNullException.ThrowIfNull(project.Both);
            ArgumentNullException.ThrowIfNull(project.Left);
            ArgumentNullException.ThrowIfNull(project.Right);
            return PairAsync(source, right, project, cancellationToken);
        }

        /// <summary>Finds one nearest right row per left row in the same partition. Ties use the first right row in input order.</summary>
        /// <typeparam name="TRight">Right input type.</typeparam>
        /// <typeparam name="TKey">Partition key type.</typeparam>
        /// <typeparam name="TOrder">Ordered value type.</typeparam>
        /// <typeparam name="TResult">Projected result type.</typeparam>
        /// <param name="right">Right rows, indexed once per enumeration.</param>
        /// <param name="leftKey">Left partition and order selectors.</param>
        /// <param name="rightKey">Right partition and order selectors.</param>
        /// <param name="match">Direction and boundary inclusion.</param>
        /// <param name="project">Matched projection and optional projections for unmatched rows.</param>
        /// <param name="comparers">Optional partition and ordering comparers.</param>
        /// <param name="cancellationToken">Scan cancellation.</param>
        /// <returns>Left results in input order followed by any requested unmatched right rows.</returns>
        /// <exception cref="ArgumentOutOfRangeException">Unknown direction.</exception>
        public IAsyncEnumerable<TResult> AsOfJoin<TRight, TKey, TOrder, TResult>(
            IAsyncEnumerable<TRight> right,
            Func<TLeft, (TKey Partition, TOrder Order)> leftKey,
            Func<TRight, (TKey Partition, TOrder Order)> rightKey,
            AsOfMatch match,
            (Func<TLeft, TRight, TResult> Both, Func<TLeft, TResult>? Left, Func<TRight, TResult>? Right) project,
            (IEqualityComparer<TKey>? Partition, IComparer<TOrder>? Order) comparers,
            CancellationToken cancellationToken)
            where TKey : notnull
        {
            ArgumentNullException.ThrowIfNull(source);
            ArgumentNullException.ThrowIfNull(right);
            ArgumentNullException.ThrowIfNull(leftKey);
            ArgumentNullException.ThrowIfNull(rightKey);
            ArgumentNullException.ThrowIfNull(project.Both);
            ArgumentOutOfRangeException.ThrowIfGreaterThan((uint)match, (uint)AsOfMatch.After);
            var lookup = new AsOfLookup<TKey, TOrder, TRight>(match, comparers, project.Right is not null);
            return lookup.Join(source, right, leftKey, rightKey, project, cancellationToken);
        }
    }

    /// <summary>Advances each enumerator only while it has input.</summary>
    /// <typeparam name="TLeft">First input type.</typeparam>
    /// <typeparam name="TRight">Second input type.</typeparam>
    /// <typeparam name="TResult">Output type.</typeparam>
    /// <param name="left">First stream.</param>
    /// <param name="right">Second stream.</param>
    /// <param name="project">Output selectors.</param>
    /// <param name="token">Scan cancellation.</param>
    /// <returns>Paired or single rows.</returns>
    private static async IAsyncEnumerable<TResult> PairAsync<TLeft, TRight, TResult>(
        IAsyncEnumerable<TLeft> left,
        IAsyncEnumerable<TRight> right,
        (Func<TLeft, TRight, TResult> Both, Func<TLeft, TResult> Left, Func<TRight, TResult> Right) project,
        [EnumeratorCancellation] CancellationToken token)
    {
        token.ThrowIfCancellationRequested();
        await using var first = left.GetAsyncEnumerator(token);
        await using var second = right.GetAsyncEnumerator(token);
        var pending = true;
        while (await first.MoveNextAsync().ConfigureAwait(false))
        {
            token.ThrowIfCancellationRequested();
            pending = pending && await second.MoveNextAsync().ConfigureAwait(false);
            token.ThrowIfCancellationRequested();
            yield return pending ? project.Both(first.Current, second.Current) : project.Left(first.Current);
        }

        while (pending && await second.MoveNextAsync().ConfigureAwait(false))
        {
            token.ThrowIfCancellationRequested();
            yield return project.Right(second.Current);
        }
    }
}
