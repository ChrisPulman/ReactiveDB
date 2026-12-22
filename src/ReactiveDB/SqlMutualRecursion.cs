// Copyright (c) 2019-2026 Chris Pulman and contributors. All rights reserved.
// Chris Pulman and contributors licenses this file to you under the MIT license.
// See the LICENSE file in the project root for full license information.

using System.Runtime.CompilerServices;
using Row = System.Collections.Generic.IReadOnlyDictionary<string, object?>;

namespace ReactiveDB;

/// <summary>Runs a recursive component with separate previous and pending rows for each member.</summary>
/// <param name="plans">Component execution plans.</param>
/// <param name="bind">Binds the steps against the component's working tables.</param>
/// <param name="token">Statement cancellation.</param>
internal sealed class SqlMutualRecursion(SqlMutualRecursion.Plan[] plans, Func<SqlMutualRecursion.Member[], SqlResult[]> bind, CancellationToken token)
{
    /// <summary>Validated execution claimed by the first reader.</summary>
    private Member[]? _first = Create(plans, bind, token);

    /// <summary>Exposes one member without buffering its entire history.</summary>
    /// <param name="index">Member position.</param>
    /// <returns>Stream of accepted rows.</returns>
    internal SqlResult Read(int index) => new(plans[index].Seed.Names, Enumerate(index, token));

    /// <summary>Validates step widths and connects each step to the previous generation.</summary>
    /// <param name="plans">Component execution plans.</param>
    /// <param name="bind">Step binder.</param>
    /// <param name="token">Query cancellation.</param>
    /// <returns>Independent execution state.</returns>
    /// <exception cref="FormatException">Mismatched projection widths.</exception>
    private static Member[] Create(Plan[] plans, Func<Member[], SqlResult[]> bind, CancellationToken token)
    {
        var members = new Member[plans.Length];
        for (var i = 0; i < plans.Length; i++)
        {
            members[i] = new(plans[i]);
        }

        var steps = bind(members);
        for (var i = 0; i < steps.Length; i++)
        {
            if (steps[i].Names.Length != plans[i].Seed.Names.Length)
            {
                throw new FormatException("Recursive operands must project the same number of columns.");
            }

            members[i].Step = SqlSet.Align(steps[i], plans[i].Seed.Names, false, token);
        }

        return members;
    }

    /// <summary>Publishes every member before testing for convergence.</summary>
    /// <param name="members">Participating relations.</param>
    /// <param name="token">Reader cancellation.</param>
    /// <returns>Whether any relation has work remaining.</returns>
    private static bool AdvanceAll(Member[] members, CancellationToken token)
    {
        var active = false;
        foreach (var member in members)
        {
            member.Advance(token);
            active |= member.Working.Count != 0;
        }

        return active;
    }

    /// <summary>Advances the entire component only after every input has been consumed.</summary>
    /// <param name="index">Requested member.</param>
    /// <param name="cancellationToken">Reader cancellation.</param>
    /// <returns>Rows in generation order.</returns>
    private async IAsyncEnumerable<Row> Enumerate(int index, [EnumeratorCancellation] CancellationToken cancellationToken)
    {
        var members = Interlocked.Exchange(ref _first, null) ?? Create(plans, bind, token);
        var budget = new SqlRecursionBudget();
        var iteration = 0L;
        do
        {
            cancellationToken.ThrowIfCancellationRequested();
            for (var i = 0; i < members.Length; i++)
            {
                var member = members[i];
                await foreach (var row in member.Input.WithCancellation(cancellationToken).ConfigureAwait(false))
                {
                    budget.Charge(plans[i].Seed.Names, row, iteration, cancellationToken);
                    if (member.Accept(row) && i == index)
                    {
                        yield return row;
                    }
                }
            }

            iteration++;
        }
        while (AdvanceAll(members, cancellationToken));

        if (members[index].Index is { } result)
        {
            result.Publish(null, cancellationToken);
            foreach (var row in result.Rows)
            {
                cancellationToken.ThrowIfCancellationRequested();
                yield return row;
            }
        }
    }

    /// <summary>Describes one recursive relation.</summary>
    /// <param name="Seed">Initial input.</param>
    /// <param name="All">Forward raw candidates.</param>
    /// <param name="History">Whether a step reads accumulated rows.</param>
    /// <param name="Key">Optional key layout.</param>
    internal readonly record struct Plan(SqlResult Seed, bool All, bool History, SqlRecursiveKey? Key);

    /// <summary>Mutable state local to one query enumerator and relation.</summary>
    /// <param name="plan">Relation definition.</param>
    internal sealed class Member(Plan plan)
    {
        /// <summary>Gets accumulated keyed rows through the last completed generation.</summary>
        internal SqlRecursiveIndex? Index { get; } = plan.Key is null ? null : new(plan.Key);

        /// <summary>Gets the previous generation visible to step queries.</summary>
        internal List<Row> Working { get; } = [];

        /// <summary>Gets or sets the current input.</summary>
        internal IAsyncEnumerable<Row> Input { get; set; } = plan.Seed.Rows;

        /// <summary>Gets or sets the reusable step.</summary>
        internal IAsyncEnumerable<Row> Step { get; set; } = plan.Seed.Rows;

        /// <summary>Gets the duplicate set for UNION.</summary>
        private HashSet<Row>? Seen { get; } = plan.All || plan.Key is not null
            ? null
#if NET11_0_OR_GREATER
            : [with(new SqlSet.RowComparer(plan.Seed.Names))];
#else
            : new(new SqlSet.RowComparer(plan.Seed.Names));
#endif

        /// <summary>Gets raw candidates for ordinary recursion and keyed UNION ALL.</summary>
        private List<Row> Next { get; } = [];

        /// <summary>Publishes the completed generation once all steps have finished reading.</summary>
        /// <param name="token">Statement cancellation.</param>
        internal void Advance(CancellationToken token)
        {
            Working.Clear();
            if (!plan.All && Index is not null)
            {
                Index.Publish(Working, token);
            }
            else
            {
                if (plan.History)
                {
                    Index?.Publish(null, token);
                }

                Working.AddRange(Next);
                Next.Clear();
            }

            Input = Step;
        }

        /// <summary>Stores an accepted row for the next generation.</summary>
        /// <param name="row">Proposed row.</param>
        /// <returns>Whether to stream this row immediately.</returns>
        internal bool Accept(Row row)
        {
            if (Index is not null)
            {
                Index.Add(row);
                if (plan.All)
                {
                    Next.Add(row);
                }

                return false;
            }

            if (Seen is not null && !Seen.Add(row))
            {
                return false;
            }

            Next.Add(row);
            return true;
        }
    }
}
