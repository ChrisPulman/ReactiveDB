// Copyright (c) 2019-2026 Chris Pulman and contributors. All rights reserved.
// Chris Pulman and contributors licenses this file to you under the MIT license.
// See the LICENSE file in the project root for full license information.

using System.Runtime.CompilerServices;
using Row = System.Collections.Generic.IReadOnlyDictionary<string, object?>;

namespace ReactiveDB;

/// <summary>Runs a recursive component with separate previous and pending rows for each member.</summary>
/// <param name="seeds">Initial relations in component order.</param>
/// <param name="all">Whether to retain duplicates for each member.</param>
/// <param name="bind">Binds the steps against the component's working tables.</param>
/// <param name="token">Statement cancellation.</param>
internal sealed class SqlMutualRecursion(SqlResult[] seeds, bool[] all, Func<SqlResult[], SqlResult[]> bind, CancellationToken token)
{
    /// <summary>Validated execution claimed by the first reader.</summary>
    private Member[]? _first = Create(seeds, all, bind, token);

    /// <summary>Exposes one member without buffering its entire history.</summary>
    /// <param name="index">Member position.</param>
    /// <returns>Stream of accepted rows.</returns>
    internal SqlResult Read(int index) => new(seeds[index].Names, Enumerate(index, token));

    /// <summary>Validates step widths and connects each step to the previous generation.</summary>
    /// <param name="seeds">Starting rows.</param>
    /// <param name="all">Duplicate policy.</param>
    /// <param name="bind">Step binder.</param>
    /// <param name="token">Query cancellation.</param>
    /// <returns>Independent execution state.</returns>
    /// <exception cref="FormatException">Mismatched projection widths.</exception>
    private static Member[] Create(SqlResult[] seeds, bool[] all, Func<SqlResult[], SqlResult[]> bind, CancellationToken token)
    {
        var members = new Member[seeds.Length];
        var inputs = new SqlResult[seeds.Length];
        for (var i = 0; i < seeds.Length; i++)
        {
            var member = new Member(seeds[i], all[i]);
            members[i] = member;
            inputs[i] = new(seeds[i].Names, new SqlRecursiveRows(member.Working));
        }

        var steps = bind(inputs);
        for (var i = 0; i < steps.Length; i++)
        {
            if (steps[i].Names.Length != seeds[i].Names.Length)
            {
                throw new FormatException("Recursive operands must project the same number of columns.");
            }

            members[i].Step = SqlSet.Align(steps[i], seeds[i].Names, false, token);
        }

        return members;
    }

    /// <summary>Advances the entire component only after every input has been consumed.</summary>
    /// <param name="index">Requested member.</param>
    /// <param name="cancellationToken">Reader cancellation.</param>
    /// <returns>Rows in generation order.</returns>
    private async IAsyncEnumerable<Row> Enumerate(int index, [EnumeratorCancellation] CancellationToken cancellationToken)
    {
        var members = Interlocked.Exchange(ref _first, null) ?? Create(seeds, all, bind, token);
        var active = true;
        while (active)
        {
            cancellationToken.ThrowIfCancellationRequested();
            active = false;
            for (var i = 0; i < members.Length; i++)
            {
                var member = members[i];
                await foreach (var row in member.Input.WithCancellation(cancellationToken).ConfigureAwait(false))
                {
                    if (member.Accept(row) && i == index)
                    {
                        yield return row;
                    }
                }
            }

            foreach (var member in members)
            {
                active |= member.Next.Count != 0;
                member.Working.Clear();
                member.Working.AddRange(member.Next);
                member.Next.Clear();
                member.Input = member.Step;
            }
        }
    }

    /// <summary>Mutable state local to one query enumerator and relation.</summary>
    /// <param name="seed">Initial input.</param>
    /// <param name="all">Retain duplicate rows.</param>
    private sealed class Member(SqlResult seed, bool all)
    {
        /// <summary>Gets the previous generation visible to step queries.</summary>
        internal List<Row> Working { get; } = [];

        /// <summary>Gets the accepted rows of the current generation.</summary>
        internal List<Row> Next { get; } = [];

        /// <summary>Gets or sets the current input.</summary>
        internal IAsyncEnumerable<Row> Input { get; set; } = seed.Rows;

        /// <summary>Gets or sets the reusable step.</summary>
        internal IAsyncEnumerable<Row> Step { get; set; } = seed.Rows;

        /// <summary>Gets the duplicate set for UNION.</summary>
        private HashSet<Row>? Seen { get; } = all
            ? null
#if NET11_0_OR_GREATER
            : [with(new SqlSet.RowComparer(seed.Names))];
#else
            : new(new SqlSet.RowComparer(seed.Names));
#endif

        /// <summary>Stores an accepted row for the next generation.</summary>
        /// <param name="row">Proposed row.</param>
        /// <returns>Whether the row was accepted.</returns>
        internal bool Accept(Row row)
        {
            if (Seen is not null && !Seen.Add(row))
            {
                return false;
            }

            Next.Add(row);
            return true;
        }
    }
}
