// Copyright (c) 2019-2026 Chris Pulman and contributors. All rights reserved.
// Chris Pulman and contributors licenses this file to you under the MIT license.
// See the LICENSE file in the project root for full license information.

using System.Runtime.CompilerServices;
using Row = System.Collections.Generic.IReadOnlyDictionary<string, object?>;

namespace ReactiveDB;

/// <summary>Runs a recursive component with separate previous and pending rows for each member.</summary>
/// <param name="plans">Component execution plans.</param>
/// <param name="bind">Binds the steps against the component's working tables.</param>
/// <param name="bounded">Whether all members can use bounded execution.</param>
/// <param name="token">Statement cancellation.</param>
internal sealed class SqlMutualRecursion(SqlMutualRecursion.Plan[] plans, Func<SqlMutualRecursion.Member[], SqlResult[]> bind, bool bounded, CancellationToken token)
{
    /// <summary>Validated execution claimed by the first reader.</summary>
    private Member[]? _first = Create(plans, bind, bounded, token);

    /// <summary>Gets a value indicating whether this component uses packed generations.</summary>
    internal bool Bounded { get; } = bounded;

    /// <summary>Exposes one member without buffering its entire history.</summary>
    /// <param name="index">Member position.</param>
    /// <returns>Stream of accepted rows.</returns>
    internal SqlResult Read(int index) => plans[index].Seed with { Rows = Run(index, null) };

    /// <summary>Runs all members once, routing output to the corresponding replay buffer.</summary>
    /// <param name="replay">Shared output of this component.</param>
    /// <returns>Interleaved member rows.</returns>
    [MethodImpl(MethodImplOptions.AggressiveInlining)]
    internal IAsyncEnumerable<Row> Share(SqlRecursiveReplay replay) => Run(-1, replay);

    /// <summary>Validates step widths and connects each step to the previous generation.</summary>
    /// <param name="plans">Component execution plans.</param>
    /// <param name="bind">Step binder.</param>
    /// <param name="bounded">Whether to bind steps to spillable generations.</param>
    /// <param name="token">Query cancellation.</param>
    /// <returns>Independent execution state.</returns>
    /// <exception cref="FormatException">Mismatched projection widths.</exception>
    private static Member[] Create(Plan[] plans, Func<Member[], SqlResult[]> bind, bool bounded, CancellationToken token)
    {
        var attempt = 0;
        while (true)
        {
            SqlRecursiveResolution.CheckAttempt(attempt);
            attempt++;
            var members = bounded
                ? Array.ConvertAll(plans, static plan => new Member(plan, new SqlRecursiveSource()))
                : Array.ConvertAll(plans, static plan => new Member(plan, null));
            var steps = bind(members);
            var changed = false;
            for (var i = 0; i < steps.Length; i++)
            {
                var seed = plans[i].Seed;
                if (steps[i].Names.Length != seed.Names.Length)
                {
                    throw new FormatException("Recursive operands must project the same number of columns.");
                }

                var common = new SqlSetPlan(seed, steps[i], seed.Names, false, token);
                if (!SqlRecursiveResolution.Same(seed.Origin!, common.Origin, seed.Names.Length))
                {
                    plans[i] = plans[i] with { Seed = seed with { Origin = common.Origin } };
                    changed = true;
                }

                members[i].Step = common.Second;
            }

            if (changed)
            {
                continue;
            }

            for (var i = 0; i < steps.Length; i++)
            {
                var seed = plans[i].Seed;
                members[i].Input = new SqlSetPlan(plans[i].Anchor, seed, seed.Names, false, token).First;
            }

            return members;
        }
    }

    /// <summary>Publishes every member before testing for convergence.</summary>
    /// <param name="members">Participating relations.</param>
    /// <param name="budget">Shared recursive limits.</param>
    /// <param name="token">Reader cancellation.</param>
    /// <returns>Whether any relation has work remaining.</returns>
    private static bool AdvanceAll(Member[] members, SqlRecursionBudget budget, CancellationToken token)
    {
        var active = false;
        foreach (var member in members)
        {
            member.Advance(budget, token);
            active |= member.Working.Count != 0;
        }

        return active;
    }

    /// <summary>Routes output to a single scan or the shared producer.</summary>
    /// <param name="member">Member emitting a row.</param>
    /// <param name="index">Requested member.</param>
    /// <param name="replay">Optional shared producer.</param>
    /// <returns>Whether to emit this member.</returns>
    private static bool Select(int member, int index, SqlRecursiveReplay? replay)
    {
        if (replay is null)
        {
            return member == index;
        }

        replay.Member = member;
        return true;
    }

    /// <summary>Publishes final keyed rows in member order.</summary>
    /// <param name="members">Component state.</param>
    /// <param name="index">Requested member.</param>
    /// <param name="replay">Optional shared producer.</param>
    /// <param name="budget">Component budget.</param>
    /// <param name="cancellationToken">Reader cancellation.</param>
    /// <returns>Selected keyed results.</returns>
    private static IEnumerable<Row> FinalRows(Member[] members, int index, SqlRecursiveReplay? replay, SqlRecursionBudget budget, CancellationToken cancellationToken)
    {
        for (var i = 0; i < members.Length; i++)
        {
            if (SelectedIndex(i) is not { } result)
            {
                continue;
            }

            result.Publish(null, budget, cancellationToken);
            foreach (var row in result.Rows)
            {
                cancellationToken.ThrowIfCancellationRequested();
                yield return row;
            }
        }

        SqlRecursiveIndex? SelectedIndex(int member) => Select(member, index, replay) ? members[member].Index : null;
    }

    /// <summary>Publishes every finite-budget member before testing for convergence.</summary>
    /// <param name="members">Participating relations.</param>
    /// <param name="states">Member storage.</param>
    /// <param name="budget">Shared recursive limits.</param>
    /// <returns>Whether any relation has work remaining.</returns>
    private static async ValueTask<bool> AdvanceSpillAsync(Member[] members, ISqlRecursiveState[] states, SqlRecursionBudget budget)
    {
        var active = false;
        for (var i = 0; i < members.Length; i++)
        {
            active |= await states[i].AdvanceAsync(budget).ConfigureAwait(false);
            members[i].Input = members[i].Step;
        }

        return active;
    }

    /// <summary>Publishes final keyed rows of the selected finite-budget members in member order.</summary>
    /// <param name="states">Member storage.</param>
    /// <param name="index">Requested member.</param>
    /// <param name="replay">Optional shared producer.</param>
    /// <param name="cancellationToken">Reader cancellation.</param>
    /// <returns>Selected keyed results.</returns>
    private static async IAsyncEnumerator<Row> FinalSpillRows(
        ISqlRecursiveState[] states,
        int index,
        SqlRecursiveReplay? replay,
        CancellationToken cancellationToken)
    {
        for (var i = 0; i < states.Length; i++)
        {
            if (!Select(i, index, replay))
            {
                continue;
            }

            await foreach (var row in states[i].ReadFinal().WithCancellation(cancellationToken).ConfigureAwait(false))
            {
                cancellationToken.ThrowIfCancellationRequested();
                yield return row;
            }
        }
    }

    /// <summary>Selects an execution path once for each reader.</summary>
    /// <param name="index">Requested member.</param>
    /// <param name="replay">Optional shared producer.</param>
    /// <returns>Accepted rows in encounter order.</returns>
    private IAsyncEnumerable<Row> Run(int index, SqlRecursiveReplay? replay) =>
        Bounded ? EnumerateSpill(index, replay, token) : Enumerate(index, token, replay);

    /// <summary>Advances the entire component only after every input has been consumed.</summary>
    /// <param name="index">Requested member.</param>
    /// <param name="cancellationToken">Reader cancellation.</param>
    /// <param name="replay">Optional shared output.</param>
    /// <returns>Rows in generation order.</returns>
    private async IAsyncEnumerable<Row> Enumerate(int index, [EnumeratorCancellation] CancellationToken cancellationToken, SqlRecursiveReplay? replay = null)
    {
        var members = Interlocked.Exchange(ref _first, null) ?? Create(plans, bind, false, token);
        var budget = new SqlRecursionBudget();
        var iteration = 0L;
        do
        {
            cancellationToken.ThrowIfCancellationRequested();
            budget.BeginGeneration();
            for (var i = 0; i < members.Length; i++)
            {
                var member = members[i];
                await foreach (var row in member.Input.WithCancellation(cancellationToken).ConfigureAwait(false))
                {
                    _ = budget.Charge(plans[i].Seed.Names, row, iteration, cancellationToken);
                    if (member.Accept(row, budget) && Select(i, index, replay))
                    {
                        yield return row;
                    }
                }
            }

            iteration++;
        }
        while (AdvanceAll(members, budget, cancellationToken));

        foreach (var row in FinalRows(members, index, replay, budget, cancellationToken))
        {
            yield return row;
        }
    }

    /// <summary>Spills each member's staged rows and advances every member at the same barrier.</summary>
    /// <param name="index">Requested member.</param>
    /// <param name="replay">Optional shared output.</param>
    /// <param name="cancellationToken">Reader cancellation.</param>
    /// <returns>Rows in generation and member order.</returns>
    private async IAsyncEnumerable<Row> EnumerateSpill(int index, SqlRecursiveReplay? replay, [EnumeratorCancellation] CancellationToken cancellationToken)
    {
        var members = Interlocked.Exchange(ref _first, null) ?? Create(plans, bind, true, token);
        var budget = new SqlRecursionBudget();
        var resources = SqlStatementLimits.Resources!;
        var states = Array.ConvertAll(members, member => member.CreateState(resources, cancellationToken));

        try
        {
            var iteration = 0L;
            bool active;
            do
            {
                cancellationToken.ThrowIfCancellationRequested();
                budget.BeginGeneration();
                for (var i = 0; i < members.Length; i++)
                {
                    var member = members[i];
                    await foreach (var row in member.Input.WithCancellation(cancellationToken).ConfigureAwait(false))
                    {
                        var bytes = budget.Charge(plans[i].Seed.Names, row, iteration, cancellationToken);
                        if (states[i].Accept(row, budget, bytes) && Select(i, index, replay))
                        {
                            yield return row;
                        }
                    }
                }

                active = await AdvanceSpillAsync(members, states, budget).ConfigureAwait(false);
                iteration++;
            }
            while (active);

            await using var final = FinalSpillRows(states, index, replay, cancellationToken);
            while (await final.MoveNextAsync().ConfigureAwait(false))
            {
                yield return final.Current;
            }
        }
        finally
        {
            foreach (var state in states)
            {
                state.Dispose();
            }
        }
    }

    /// <summary>Describes one recursive relation.</summary>
    /// <param name="Seed">Initial input.</param>
    /// <param name="All">Forward raw candidates.</param>
    /// <param name="History">Whether a step reads accumulated rows.</param>
    /// <param name="Key">Optional key layout.</param>
    /// <param name="Anchor">Original input before common type reconciliation.</param>
    internal readonly record struct Plan(SqlResult Seed, bool All, bool History, string? Key, SqlResult Anchor);

    /// <summary>Mutable state local to one query enumerator and relation.</summary>
    /// <param name="plan">Relation definition.</param>
    /// <param name="spill">Optional finite-budget working table.</param>
    internal sealed class Member(Plan plan, SqlRecursiveSource? spill)
    {
        /// <summary>Gets accumulated keyed rows through the last completed generation.</summary>
        internal SqlRecursiveIndex? Index { get; } = plan.Key is null || spill is not null ? null : new(new SqlRecursiveKey(plan.Seed, plan.Key));

        /// <summary>Gets the finite-budget accumulated rows of a keyed member.</summary>
        internal SqlRecursiveSource? KeyedHistory { get; } = plan.Key is null || spill is null ? null : new();

        /// <summary>Gets accumulated rows for the recurring namespace, or null for a member without keys.</summary>
        internal SqlRecursiveRows? Recurring
        {
            get
            {
                if (KeyedHistory is { } history)
                {
                    return new(history, true);
                }

                return Index is { } index ? new(index.Rows, true) : null;
            }
        }

        /// <summary>Gets the previous generation visible to step queries.</summary>
        internal List<Row> Working { get; } = [];

        /// <summary>Gets the finite-budget working table, when selected.</summary>
        internal SqlRecursiveSource? Spill { get; } = spill;

        /// <summary>Gets or sets the current input.</summary>
        internal IAsyncEnumerable<Row> Input { get; set; } = plan.Seed.Rows;

        /// <summary>Gets or sets the reusable step.</summary>
        internal IAsyncEnumerable<Row> Step { get; set; } = plan.Seed.Rows;

        /// <summary>Gets the duplicate set for UNION.</summary>
        private HashSet<Row>? Seen { get; } = plan.All || plan.Key is not null || spill is not null
            ? null
#if NET11_0_OR_GREATER
            : [with(new SqlSet.RowComparer(plan.Seed.Names, plan.Seed.Origin!.Collations))];
#else
            : new(new SqlSet.RowComparer(plan.Seed.Names, plan.Seed.Origin!.Collations));
#endif

        /// <summary>Gets raw candidates for ordinary recursion and keyed UNION ALL.</summary>
        private List<Row> Next { get; } = [];

        /// <summary>Creates the finite-budget state for this member.</summary>
        /// <param name="resources">Shared statement account.</param>
        /// <param name="token">Reader cancellation.</param>
        /// <returns>Owned state.</returns>
        internal ISqlRecursiveState CreateState(SqlQueryResources resources, CancellationToken token) =>
            KeyedHistory is { } history
                ? new SqlKeyedSpillState(resources, new(plan.Seed, plan.Key!), (plan.All, plan.History), (Spill!, history), token)
                : new SqlRecursiveSpillState(resources, plan.Seed, plan.All, Spill!, token);

        /// <summary>Publishes the completed generation once all steps have finished reading.</summary>
        /// <param name="budget">Shared recursive limits.</param>
        /// <param name="token">Statement cancellation.</param>
        internal void Advance(SqlRecursionBudget budget, CancellationToken token)
        {
            Working.Clear();
            if (!plan.All && Index is not null)
            {
                Index.Publish(Working, budget, token);
            }
            else
            {
                if (plan.History)
                {
                    Index?.Publish(null, budget, token);
                }

                Working.AddRange(Next);
                Next.Clear();
            }

            Input = Step;
        }

        /// <summary>Stores an accepted row for the next generation.</summary>
        /// <param name="row">Proposed row.</param>
        /// <param name="budget">Shared recursive limits.</param>
        /// <returns>Whether to stream this row immediately.</returns>
        internal bool Accept(Row row, SqlRecursionBudget budget)
        {
            if (Index is not null)
            {
                Index.Add(row, budget);
                if (plan.All)
                {
                    budget.Stage(Next, row);
                }

                return false;
            }

            if (Seen is not null && !budget.Admit(Seen, row))
            {
                return false;
            }

            budget.Stage(Next, row);
            return true;
        }
    }
}
