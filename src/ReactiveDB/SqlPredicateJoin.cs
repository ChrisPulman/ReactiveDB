// Copyright (c) 2019-2026 Chris Pulman and contributors. All rights reserved.
// Chris Pulman and contributors licenses this file to you under the MIT license.
// See the LICENSE file in the project root for full license information.

using System.Runtime.CompilerServices;
using Row = System.Collections.Generic.IReadOnlyDictionary<string, object?>;

namespace ReactiveDB;

/// <summary>Evaluates arbitrary join conditions against a buffered right input.</summary>
internal static class SqlPredicateJoin
{
    /// <summary>Returns matches and requested unmatched rows.</summary>
    /// <param name="left">Probe stream.</param>
    /// <param name="right">Buffered stream.</param>
    /// <param name="condition">Three-valued match condition.</param>
    /// <param name="kind">Join kind.</param>
    /// <param name="token">Query cancellation.</param>
    /// <returns>Joined pairs.</returns>
    internal static async IAsyncEnumerable<SqlJoinPair> Execute(
        IAsyncEnumerable<object> left,
        IAsyncEnumerable<Row> right,
        SqlJoinTest condition,
        string kind,
        [EnumeratorCancellation] CancellationToken token)
    {
        var rows = await SqlStatementLimits.Active.CollectAsync(right, token).ConfigureAwait(false);
        var seen = Track(kind, rows.Count);
        var preserve = Preserve(kind);

        // One probe row can visit the whole buffered input, so fewer probe rows may run on the caller.
        var limit = Math.Max(1, AsyncWork.ScanBatch / Math.Max(1, rows.Count));
        var departure = new AsyncWork.Departure(limit);
        await using var probe = left.GetAsyncEnumerator(token);
        while (await probe.MoveNextAsync().ConfigureAwait(false))
        {
            token.ThrowIfCancellationRequested();
            await departure.Visit(token);
            var row = probe.Current;
            var index = await NextAsync(row, rows, condition, 0, token).ConfigureAwait(false);
            if (index == rows.Count && preserve)
            {
                yield return new(row, null);
            }

            while (index < rows.Count && kind != "ANTI")
            {
                Mark(seen, index);
                yield return new(row, rows[index]);
                if (kind == "SEMI")
                {
                    break;
                }

                index = await NextAsync(row, rows, condition, index + 1, token).ConfigureAwait(false);
            }
        }

        for (var index = 0; index < seen.Length; index++)
        {
            token.ThrowIfCancellationRequested();
            if (!seen[index])
            {
                yield return new(null, rows[index]);
            }
        }
    }

    /// <summary>Resolves asynchronous operands only when a join contains dependent subqueries.</summary>
    /// <param name="left">Current probe.</param>
    /// <param name="rows">Right rows.</param>
    /// <param name="condition">Bound condition.</param>
    /// <param name="start">First candidate.</param>
    /// <param name="token">Cancellation.</param>
    /// <returns>Match position or input length.</returns>
    private static async ValueTask<int> NextAsync(object left, List<Row> rows, SqlJoinTest condition, int start, CancellationToken token)
    {
        if (start == 0 && rows.Count != 0 && condition.Left is { } prepare)
        {
            await prepare(new(left, null), token).ConfigureAwait(false);
        }

        if (condition.Prepare is null)
        {
            return Next(left, rows, condition.Test, start, token);
        }

        for (var index = start; index < rows.Count; index++)
        {
            token.ThrowIfCancellationRequested();
            var pair = new SqlJoinPair(left, rows[index]);
            await condition.Prepare(pair, token).ConfigureAwait(false);
            if (condition.Test(pair) == true)
            {
                return index;
            }
        }

        return rows.Count;
    }

    /// <summary>Finds the next qualifying right row.</summary>
    /// <param name="left">Current probe.</param>
    /// <param name="rows">Right rows.</param>
    /// <param name="test">Predicate.</param>
    /// <param name="start">First candidate.</param>
    /// <param name="token">Cancellation.</param>
    /// <returns>Match position or input length.</returns>
    private static int Next(object left, List<Row> rows, Func<SqlJoinPair, bool?> test, int start, CancellationToken token)
    {
        for (var index = start; index < rows.Count; index++)
        {
            token.ThrowIfCancellationRequested();
            if (test(new(left, rows[index])) == true)
            {
                return index;
            }
        }

        return rows.Count;
    }

    /// <summary>Allocates a match bitmap only for joins retaining right rows.</summary>
    /// <param name="kind">Join type.</param>
    /// <param name="count">Right cardinality.</param>
    /// <returns>Optional bitmap.</returns>
    private static bool[] Track(string kind, int count) => kind is "RIGHT" or "FULL" ? new bool[count] : [];

    /// <summary>Marks individual matches when the right side is retained.</summary>
    /// <param name="seen">Match flags or an empty array.</param>
    /// <param name="index">Matched row.</param>
    private static void Mark(bool[] seen, int index)
    {
        if (seen.Length != 0)
        {
            seen[index] = true;
        }
    }

    /// <summary>Checks preservation of unmatched probes.</summary>
    /// <param name="kind">Join type.</param>
    /// <returns>Whether unmatched rows are returned.</returns>
    private static bool Preserve(string kind) => kind is "LEFT" or "FULL" or "ANTI";
}
