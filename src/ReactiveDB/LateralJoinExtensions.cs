// Copyright (c) 2019-2026 Chris Pulman and contributors. All rights reserved.
// Chris Pulman and contributors licenses this file to you under the MIT license.
// See the LICENSE file in the project root for full license information.

using System.Runtime.CompilerServices;

namespace ReactiveDB;

/// <summary>Joins each input row to a stream selected for that row.</summary>
public static class LateralJoinExtensions
{
    /// <summary>Provides dependent joins over an asynchronous source.</summary>
    /// <typeparam name="TLeft">Source row.</typeparam>
    /// <param name="source">Left input.</param>
    extension<TLeft>(IAsyncEnumerable<TLeft> source)
    {
        /// <summary>Streams all qualifying pairs and optionally projects unmatched left rows.</summary>
        /// <typeparam name="TRight">Dependent input row.</typeparam>
        /// <typeparam name="TResult">Output row.</typeparam>
        /// <param name="right">Creates a stream for the current row and active cancellation token.</param>
        /// <param name="condition">Test for each candidate pair.</param>
        /// <param name="project">Projection for matches and optional projection for unmatched left rows.</param>
        /// <param name="cancellationToken">Scan cancellation.</param>
        /// <returns>Results in left input order and then dependent stream order.</returns>
        public IAsyncEnumerable<TResult> LateralJoin<TRight, TResult>(
            Func<TLeft, CancellationToken, IAsyncEnumerable<TRight>> right,
            Func<TLeft, TRight, bool> condition,
            (Func<TLeft, TRight, TResult> Both, Func<TLeft, TResult>? Left) project,
            CancellationToken cancellationToken)
        {
            ArgumentNullException.ThrowIfNull(source);
            ArgumentNullException.ThrowIfNull(right);
            ArgumentNullException.ThrowIfNull(condition);
            ArgumentNullException.ThrowIfNull(project.Both);
            return Scan(source, right, (condition, null), (project.Both, project.Left, false), cancellationToken);
        }

        /// <summary>Streams pairs selected by an asynchronous predicate.</summary>
        /// <typeparam name="TRight">Dependent input row.</typeparam>
        /// <typeparam name="TResult">Output row.</typeparam>
        /// <param name="right">Creates the dependent stream for each left row.</param>
        /// <param name="condition">Asynchronous match test receiving the active scan token.</param>
        /// <param name="project">Matched and optional unmatched projections.</param>
        /// <param name="cancellationToken">Scan cancellation.</param>
        /// <returns>Qualifying pairs and requested unmatched rows in input order.</returns>
        public IAsyncEnumerable<TResult> LateralJoin<TRight, TResult>(
            Func<TLeft, CancellationToken, IAsyncEnumerable<TRight>> right,
            Func<TLeft, TRight, CancellationToken, ValueTask<bool>> condition,
            (Func<TLeft, TRight, TResult> Both, Func<TLeft, TResult>? Left) project,
            CancellationToken cancellationToken)
        {
            ArgumentNullException.ThrowIfNull(source);
            ArgumentNullException.ThrowIfNull(right);
            ArgumentNullException.ThrowIfNull(condition);
            ArgumentNullException.ThrowIfNull(project.Both);
            return Scan(source, right, (null, condition), (project.Both, project.Left, false), cancellationToken);
        }
    }

    /// <summary>Streams dependent rows, stopping on the first match for existence joins.</summary>
    /// <typeparam name="TLeft">Probe row.</typeparam>
    /// <typeparam name="TRight">Dependent row.</typeparam>
    /// <typeparam name="TResult">Output row.</typeparam>
    /// <param name="left">Left input.</param>
    /// <param name="right">Dependent stream selector.</param>
    /// <param name="condition">Join test.</param>
    /// <param name="project">Match, nonmatch and existence options.</param>
    /// <param name="token">Scan cancellation.</param>
    /// <returns>Qualifying rows.</returns>
    internal static async IAsyncEnumerable<TResult> Scan<TLeft, TRight, TResult>(
        IAsyncEnumerable<TLeft> left,
        Func<TLeft, CancellationToken, IAsyncEnumerable<TRight>> right,
        (Func<TLeft, TRight, bool>? Test, Func<TLeft, TRight, CancellationToken, ValueTask<bool>>? TestAsync) condition,
        (Func<TLeft, TRight, TResult>? Both, Func<TLeft, TResult>? Left, bool FirstOnly) project,
        [EnumeratorCancellation] CancellationToken token)
    {
        token.ThrowIfCancellationRequested();
        await using var outer = left.GetAsyncEnumerator(token);
        while (await outer.MoveNextAsync().ConfigureAwait(false))
        {
            token.ThrowIfCancellationRequested();
            var row = outer.Current;
            var matched = false;
            await using (var inner = right(row, token).GetAsyncEnumerator(token))
            {
                while (await inner.MoveNextAsync().ConfigureAwait(false))
                {
                    token.ThrowIfCancellationRequested();
                    var candidate = inner.Current;
                    var matches = await MatchesAsync(row, candidate, condition, token).ConfigureAwait(false);
                    token.ThrowIfCancellationRequested();
                    if (!matches)
                    {
                        continue;
                    }

                    matched = true;
                    if (project.Both is null)
                    {
                        break;
                    }

                    yield return project.Both(row, candidate);
                    if (project.FirstOnly)
                    {
                        break;
                    }
                }
            }

            token.ThrowIfCancellationRequested();
            if (!matched && project.Left is not null)
            {
                yield return project.Left(row);
            }
        }
    }

    /// <summary>Evaluates the selected predicate without allocating a task for synchronous matches.</summary>
    /// <typeparam name="TLeft">Probe row.</typeparam>
    /// <typeparam name="TRight">Candidate row.</typeparam>
    /// <param name="row">Left input.</param>
    /// <param name="candidate">Right input.</param>
    /// <param name="condition">Configured predicate.</param>
    /// <param name="token">Scan cancellation.</param>
    /// <returns>Whether this pair qualifies.</returns>
    [MethodImpl(MethodImplOptions.AggressiveInlining)]
    private static ValueTask<bool> MatchesAsync<TLeft, TRight>(
        TLeft row,
        TRight candidate,
        (Func<TLeft, TRight, bool>? Test, Func<TLeft, TRight, CancellationToken, ValueTask<bool>>? TestAsync) condition,
        CancellationToken token) =>
        condition.Test is { } test ? new(test(row, candidate)) : condition.TestAsync!(row, candidate, token);
}
