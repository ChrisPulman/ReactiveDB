// Copyright (c) 2019-2026 Chris Pulman and contributors. All rights reserved.
// Chris Pulman and contributors licenses this file to you under the MIT license.
// See the LICENSE file in the project root for full license information.

using System.Text.RegularExpressions;

namespace ReactiveDB;

/// <summary>Evaluates asynchronous subqueries against original target rows.</summary>
internal sealed partial class SqlWriter<TKey, TRow>
{
    /// <summary>Stages changes after resolving filter operands and then selected assignments.</summary>
    /// <param name="command">Parsed outer statement.</param>
    /// <param name="input">Mutation expressions.</param>
    /// <param name="bindings">Visible columns.</param>
    /// <param name="join">Optional source.</param>
    /// <param name="scope">Statement definitions.</param>
    /// <param name="token">Statement cancellation.</param>
    /// <returns>Changed row count.</returns>
    private async ValueTask<long> NestedAsync(
        Match command,
        SqlMutationInput input,
        Dictionary<string, Func<TRow, object?>> bindings,
        SqlMutationJoin<TRow>? join,
        SqlScope scope,
        CancellationToken token)
    {
        var queries = new SqlSubqueries();
        var predicate = queries.BindWrite(input.Condition, command, scope, bindings, token);
        var assignments = queries.BindWrite(input.Assignments, command, scope, bindings, token);
        var filter = Filter(predicate.Text, bindings);
        var replace = assignments.Text.Length == 0 ? null : Replacement(assignments.Text, bindings, SqlProjection.Source(command, false), static row => row);
        var before = table.Current;
        var removed = new List<TKey>();
        var added = new List<TRow>();
        var source = join is null ? null : await SqlStatementLimits.Active.CollectAsync(join.Rows, token).ConfigureAwait(false);
        var departure = new AsyncWork.Departure(AsyncWork.NestedBatch);
        foreach (var pair in before.Rows)
        {
            token.ThrowIfCancellationRequested();
            if (!await MatchesAsync(pair.Value).ConfigureAwait(false))
            {
                continue;
            }

            removed.Add(pair.Key);
            var row = pair.Value;
            if (replace is not null)
            {
                await assignments.Prepare(row).ConfigureAwait(false);
                row = replace(row);
                added.Add(row);
            }

            returning?.Add(row);
        }

        table.ApplyChanges(before, removed, added, token);
        return removed.Count;

        async ValueTask<bool> MatchesAsync(TRow target)
        {
            if (source is null)
            {
                await departure.Visit(token);
                await predicate.Prepare(target).ConfigureAwait(false);
                return filter(target);
            }

            foreach (var row in source)
            {
                token.ThrowIfCancellationRequested();
                await departure.Visit(token);
                join!.Select(row);
                await predicate.Prepare(target).ConfigureAwait(false);
                if (filter(target))
                {
                    return true;
                }
            }

            return false;
        }
    }
}
