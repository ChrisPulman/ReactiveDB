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
            return Scan(source, right, condition, (project.Both, project.Left, false), cancellationToken);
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
        Func<TLeft, TRight, bool> condition,
        (Func<TLeft, TRight, TResult>? Both, Func<TLeft, TResult>? Left, bool FirstOnly) project,
        [EnumeratorCancellation] CancellationToken token)
    {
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
                    if (!condition(row, candidate))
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

            if (!matched && project.Left is not null)
            {
                yield return project.Left(row);
            }
        }
    }
}
