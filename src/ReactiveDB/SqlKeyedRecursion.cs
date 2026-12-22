// Copyright (c) 2019-2026 Chris Pulman and contributors. All rights reserved.
// Chris Pulman and contributors licenses this file to you under the MIT license.
// See the LICENSE file in the project root for full license information.

using System.Runtime.CompilerServices;
using Row = System.Collections.Generic.IReadOnlyDictionary<string, object?>;

namespace ReactiveDB;

/// <summary>Evaluates a recursive step over the working rows and prior keyed results.</summary>
internal static class SqlKeyedRecursion
{
    /// <summary>Validates recursive inputs and binds an independent execution for each scan.</summary>
    /// <param name="seed">Initial candidates.</param>
    /// <param name="specification">Key and aggregate list.</param>
    /// <param name="all">Forward raw rows even when a published value did not change.</param>
    /// <param name="history">The step reads previously accumulated rows.</param>
    /// <param name="bind">Recursive step binder.</param>
    /// <param name="token">Statement cancellation.</param>
    /// <returns>Final rows in key discovery order.</returns>
    /// <exception cref="FormatException">Step and seed widths differ.</exception>
    internal static SqlResult Bind(SqlResult seed, string specification, bool all, bool history, Func<SqlResult, SqlResult?, SqlResult> bind, CancellationToken token)
    {
        seed = SqlRecursivePolicy.Anchor(seed);
        var plan = new SqlRecursiveKey(seed, specification);
        var first = Create();
        var claimed = 0;
        var defer = all && !history;
        return seed with { Rows = Enumerate(token) };

        (SqlRecursiveIndex Index, List<Row> Working, IAsyncEnumerable<Row> Step) Create()
        {
            var working = new List<Row>();
            var index = new SqlRecursiveIndex(plan);
            var step = BindRows(index);
            while (SqlRecursivePolicy.Merge(ref seed, step))
            {
                plan = new(seed, specification);
                index = new(plan);
                step = BindRows(index);
            }

            SqlResult BindRows(SqlRecursiveIndex state) =>
                bind(seed with { Rows = new SqlRecursiveRows(working) }, seed with { Rows = new SqlRecursiveRows(state.Rows) });

            return (index, working, SqlSet.Align(step, seed.Names, false, token));
        }

        async IAsyncEnumerable<Row> Enumerate([EnumeratorCancellation] CancellationToken cancellationToken)
        {
            var ownsFirst = Interlocked.Exchange(ref claimed, 1) == 0;
            var (index, working, step) = ownsFirst ? first : Create();
            if (ownsFirst)
            {
                first = default;
            }

            var candidates = all ? new List<Row>() : null;
            var input = seed.Rows;
            var budget = new SqlRecursionBudget();
            var iteration = 0L;
            do
            {
                await FoldAsync(seed.Names, input, index, candidates, budget, iteration, cancellationToken).ConfigureAwait(false);
                Advance(index, working, candidates, defer, cancellationToken);
                input = step;
                iteration++;
            }
            while (working.Count != 0);

            if (defer)
            {
                index.Publish(null, cancellationToken);
            }

            foreach (var row in index.Rows)
            {
                cancellationToken.ThrowIfCancellationRequested();
                yield return row;
            }
        }
    }

    /// <summary>Replaces the working set with the next generation of recursive input.</summary>
    /// <param name="index">Accumulated keys.</param>
    /// <param name="working">Rows visible to the recursive step.</param>
    /// <param name="candidates">Raw UNION ALL candidates, if requested.</param>
    /// <param name="defer">Publish only after the last iteration.</param>
    /// <param name="token">Statement cancellation.</param>
    private static void Advance(SqlRecursiveIndex index, List<Row> working, List<Row>? candidates, bool defer, CancellationToken token)
    {
        working.Clear();
        if (!defer)
        {
            index.Publish(candidates is null ? working : null, token);
        }

        if (candidates is null)
        {
            return;
        }

        working.AddRange(candidates);
        candidates.Clear();
    }

    /// <summary>Consumes and disposes the entire generation before publishing its changes.</summary>
    /// <param name="names">Bound column layout.</param>
    /// <param name="input">Seed or recursive step.</param>
    /// <param name="index">Accumulated key state.</param>
    /// <param name="candidates">Raw rows for UNION ALL.</param>
    /// <param name="budget">Per-enumeration resource limits.</param>
    /// <param name="iteration">Current recursive generation, with zero for the anchor.</param>
    /// <param name="token">Query cancellation.</param>
    /// <returns>Completion of this generation.</returns>
    private static async ValueTask FoldAsync(
        string[] names,
        IAsyncEnumerable<Row> input,
        SqlRecursiveIndex index,
        List<Row>? candidates,
        SqlRecursionBudget budget,
        long iteration,
        CancellationToken token)
    {
        await using var cursor = input.GetAsyncEnumerator(token);
        while (await cursor.MoveNextAsync().ConfigureAwait(false))
        {
            token.ThrowIfCancellationRequested();
            var row = cursor.Current;
            budget.Charge(names, row, iteration, token);
            index.Add(row);
            candidates?.Add(row);
        }
    }
}
