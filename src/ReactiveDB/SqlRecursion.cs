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
        seed = SqlRecursivePolicy.Anchor(seed);
        var first = Create();
        var claimed = 0;
        return seed with { Rows = Enumerate(token) };

        (List<Row> Working, IAsyncEnumerable<Row> Step) Create()
        {
            var working = new List<Row>();
            SqlResult step;
            do
            {
                step = bind(seed with { Rows = new SqlRecursiveRows(working) });
            }
            while (SqlRecursivePolicy.Merge(ref seed, step));

            return (working, SqlSet.Align(step, seed.Names, false, token));
        }

        async IAsyncEnumerable<Row> Enumerate([EnumeratorCancellation] CancellationToken cancellationToken)
        {
            var ownsFirst = Interlocked.Exchange(ref claimed, 1) == 0;
            var (working, step) = ownsFirst ? first : Create();
            if (ownsFirst)
            {
                first = default;
            }

            var seen = all ? null : new HashSet<Row>(new SqlSet.RowComparer(seed.Names, seed.Origin?.Collations));
            var next = new List<Row>();
            var input = seed.Rows;
            var budget = new SqlRecursionBudget();
            var iteration = 0L;
            do
            {
                await foreach (var row in input.WithCancellation(cancellationToken).ConfigureAwait(false))
                {
                    budget.Charge(seed.Names, row, iteration, cancellationToken);
                    if (seen is not null && !seen.Add(row))
                    {
                        continue;
                    }

                    next.Add(row);
                    yield return row;
                }

                working.Clear();
                working.AddRange(next);
                next.Clear();
                input = step;
                iteration++;
            }
            while (working.Count != 0);
        }
    }
}
