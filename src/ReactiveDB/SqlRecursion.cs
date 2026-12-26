// Copyright (c) 2019-2026 Chris Pulman and contributors. All rights reserved.
// Chris Pulman and contributors licenses this file to you under the MIT license.
// See the LICENSE file in the project root for full license information.

using System.Runtime.CompilerServices;
using Row = System.Collections.Generic.IReadOnlyDictionary<string, object?>;

namespace ReactiveDB;

/// <summary>Evaluates a recursive relation in generations without recursive calls.</summary>
internal static class SqlRecursion
{
    /// <summary>Validates the step before returning a reusable stream.</summary>
    /// <param name="seed">Initial rows.</param>
    /// <param name="all">Retain duplicates across and within generations.</param>
    /// <param name="bind">Binds one reusable step to its working rows.</param>
    /// <param name="token">Query cancellation.</param>
    /// <returns>Bound recursive relation.</returns>
    /// <exception cref="FormatException">Seed and step widths differ.</exception>
    internal static SqlResult Bind(SqlResult seed, bool all, Func<SqlResult, SqlResult> bind, CancellationToken token)
    {
        var anchor = seed;
        var initial = new SqlSetPlan(anchor, anchor, anchor.Names, false, token);
        seed = seed with { Origin = initial.Origin };
        var bounded = SqlStatementLimits.Active.QueryMemoryBytes < long.MaxValue;
        SqlExplain.Field("recursion_execution", bounded ? "packed-batch-spill" : "row");
        var first = Create(anchor, seed, bind, bounded, token);
        seed = seed with { Origin = first.Origin };
        var claimed = 0;
        return seed with { Rows = bounded ? ReadSpill(Claim, seed, all, token) : ReadRows(Claim, seed, all, token) };

        (List<Row>? Working, SqlRecursiveSpillState.WorkingRows? Spill, IAsyncEnumerable<Row> Anchor, IAsyncEnumerable<Row> Step, SqlOrigin Origin) Claim()
        {
            if (Interlocked.Exchange(ref claimed, 1) != 0)
            {
                return Create(anchor, seed, bind, bounded, token);
            }

            var initialPlan = first;
            first = default;
            return initialPlan;
        }
    }

    /// <summary>Runs the unlimited row engine.</summary>
    /// <param name="claim">Initial or independently rebound execution.</param>
    /// <param name="seed">Validated output schema.</param>
    /// <param name="all">Whether to retain duplicates.</param>
    /// <param name="cancellationToken">Reader cancellation.</param>
    /// <returns>Admitted rows in generation order.</returns>
    private static async IAsyncEnumerable<Row> ReadRows(
        Func<(List<Row>? Working, SqlRecursiveSpillState.WorkingRows? Spill, IAsyncEnumerable<Row> Anchor, IAsyncEnumerable<Row> Step, SqlOrigin Origin)> claim,
        SqlResult seed,
        bool all,
        [EnumeratorCancellation] CancellationToken cancellationToken)
    {
        var (working, _, input, step, _) = claim();
        var seen = all ? null : new HashSet<Row>(new SqlSet.RowComparer(seed.Names, seed.Origin!.Collations));
        var next = new List<Row>();
        var budget = new SqlRecursionBudget();
        var iteration = 0L;
        do
        {
            budget.BeginGeneration();
            await foreach (var row in input.WithCancellation(cancellationToken).ConfigureAwait(false))
            {
                budget.Charge(seed.Names, row, iteration, cancellationToken);
                if (seen is not null && !budget.Admit(seen, row))
                {
                    continue;
                }

                budget.Stage(next, row);
                yield return row;
            }

            working!.Clear();
            working.AddRange(next);
            next.Clear();
            input = step;
            iteration++;
        }
        while (working.Count != 0);
    }

    /// <summary>Stages candidates into packed batches without reading ahead of a consumer.</summary>
    /// <param name="claim">Initial or independently rebound execution.</param>
    /// <param name="seed">Validated output schema.</param>
    /// <param name="all">Whether to retain duplicates.</param>
    /// <param name="token">Reader cancellation.</param>
    /// <returns>Admitted rows in generation order.</returns>
    private static async IAsyncEnumerable<Row> ReadSpill(
        Func<(List<Row>? Working, SqlRecursiveSpillState.WorkingRows? Spill, IAsyncEnumerable<Row> Anchor, IAsyncEnumerable<Row> Step, SqlOrigin Origin)> claim,
        SqlResult seed,
        bool all,
        [EnumeratorCancellation] CancellationToken token)
    {
        var (_, working, input, step, _) = claim();
        using var state = new SqlRecursiveSpillState(SqlStatementLimits.Resources!, seed, all, working!, token);
        var budget = new SqlRecursionBudget();
        var iteration = 0L;
        do
        {
            budget.BeginGeneration();
            await foreach (var row in input.WithCancellation(token).ConfigureAwait(false))
            {
                budget.Charge(seed.Names, row, iteration, token);
                if (state.Accept(row, budget))
                {
                    yield return row;
                }
            }

            input = step;
            iteration++;
        }
        while (state.Advance());
    }

    /// <summary>Rebinds a recursive step until its common schema reaches a fixed point.</summary>
    /// <param name="anchor">Original anchor input.</param>
    /// <param name="current">Current recursive schema.</param>
    /// <param name="bind">Binds the step against a working relation.</param>
    /// <param name="bounded">Whether to bind the step against spillable generations.</param>
    /// <param name="token">Query cancellation.</param>
    /// <returns>Working rows, converted inputs and resolved metadata.</returns>
    /// <exception cref="FormatException">The step width is invalid or type resolution does not converge.</exception>
    private static (List<Row>? Working, SqlRecursiveSpillState.WorkingRows? Spill, IAsyncEnumerable<Row> Anchor, IAsyncEnumerable<Row> Step, SqlOrigin Origin) Create(
        SqlResult anchor,
        SqlResult current,
        Func<SqlResult, SqlResult> bind,
        bool bounded,
        CancellationToken token)
    {
        var working = bounded ? null : new List<Row>();
        var spill = bounded ? new SqlRecursiveSpillState.WorkingRows() : null;
        var source = spill is null ? new SqlRecursiveRows(working!) : new SqlRecursiveRows(spill);
        var attempt = 0;
        while (true)
        {
            SqlRecursiveResolution.CheckAttempt(attempt);
            attempt++;
            var step = bind(current with { Rows = source });
            if (step.Names.Length != current.Names.Length)
            {
                throw new FormatException("Recursive operands must project the same number of columns.");
            }

            var plan = new SqlSetPlan(current, step, current.Names, false, token);
            if (SqlRecursiveResolution.Same(current.Origin!, plan.Origin, current.Names.Length))
            {
                var convertedAnchor = new SqlSetPlan(anchor, current, current.Names, false, token).First;
                return (working, spill, convertedAnchor, plan.Second, plan.Origin);
            }

            current = current with { Origin = plan.Origin };
        }
    }
}
