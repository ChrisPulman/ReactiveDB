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
        var anchor = seed;
        seed = seed with { Origin = new SqlSetPlan(seed, seed, seed.Names, false, token).Origin };
        var first = Create(anchor, seed, specification, bind, token);
        var claimed = 0;
        var defer = all && !history;
        return seed with { Rows = Enumerate(token), Origin = first.Origin };

        async IAsyncEnumerable<Row> Enumerate([EnumeratorCancellation] CancellationToken cancellationToken)
        {
            var ownsFirst = Interlocked.Exchange(ref claimed, 1) == 0;
            var (index, working, initial, step, _) = ownsFirst ? first : Create(anchor, seed, specification, bind, token);
            if (ownsFirst)
            {
                first = default;
            }

            var candidates = all ? new List<Row>() : null;
            var input = initial;
            var budget = new SqlRecursionBudget();
            var iteration = 0L;
            do
            {
                budget.BeginGeneration();
                await FoldAsync(seed.Names, input, index, candidates, budget, iteration, cancellationToken).ConfigureAwait(false);
                Advance(index, working, candidates, defer, budget, cancellationToken);
                input = step;
                iteration++;
            }
            while (working.Count != 0);

            if (defer)
            {
                index.Publish(null, budget, cancellationToken);
            }

            foreach (var row in index.Rows)
            {
                cancellationToken.ThrowIfCancellationRequested();
                yield return row;
            }
        }
    }

    /// <summary>Rebinds the step to a stable schema before constructing an independent execution.</summary>
    /// <param name="anchor">Unconverted seed.</param>
    /// <param name="seed">Current declarations.</param>
    /// <param name="specification">Key and aggregate list.</param>
    /// <param name="bind">Recursive step binder.</param>
    /// <param name="token">Statement cancellation.</param>
    /// <returns>Key state, converted operands and resolved declarations.</returns>
    /// <exception cref="FormatException">Step and seed widths differ.</exception>
    private static (SqlRecursiveIndex Index, List<Row> Working, IAsyncEnumerable<Row> Anchor, IAsyncEnumerable<Row> Step, SqlOrigin Origin) Create(
        SqlResult anchor,
        SqlResult seed,
        string specification,
        Func<SqlResult, SqlResult?, SqlResult> bind,
        CancellationToken token)
    {
        var attempt = 0;
        var working = new List<Row>();
        while (true)
        {
            SqlRecursiveResolution.CheckAttempt(attempt);
            attempt++;
            var index = new SqlRecursiveIndex(new SqlRecursiveKey(seed, specification));
            var step = bind(seed with { Rows = new SqlRecursiveRows(working) }, seed with { Rows = new SqlRecursiveRows(index.Rows) });
            if (step.Names.Length != seed.Names.Length)
            {
                throw new FormatException("Recursive operands must project the same number of columns.");
            }

            var combined = new SqlSetPlan(seed, step, seed.Names, false, token);
            var stable = SqlRecursiveResolution.Same(seed.Origin!, combined.Origin, seed.Names.Length);
            seed = seed with { Origin = combined.Origin };
            if (!stable)
            {
                continue;
            }

            var initial = new SqlSetPlan(anchor, seed, seed.Names, false, token);
            return (index, working, initial.First, combined.Second, combined.Origin);
        }
    }

    /// <summary>Replaces the working set with the next generation of recursive input.</summary>
    /// <param name="index">Accumulated keys.</param>
    /// <param name="working">Rows visible to the recursive step.</param>
    /// <param name="candidates">Raw UNION ALL candidates, if requested.</param>
    /// <param name="defer">Publish only after the last iteration.</param>
    /// <param name="budget">Shared recursive limits.</param>
    /// <param name="token">Statement cancellation.</param>
    private static void Advance(SqlRecursiveIndex index, List<Row> working, List<Row>? candidates, bool defer, SqlRecursionBudget budget, CancellationToken token)
    {
        working.Clear();
        if (!defer)
        {
            index.Publish(candidates is null ? working : null, budget, token);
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
            index.Add(row, budget);
            budget.Stage(candidates, row);
        }
    }
}
