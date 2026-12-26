// Copyright (c) 2019-2026 Chris Pulman and contributors. All rights reserved.
// Chris Pulman and contributors licenses this file to you under the MIT license.
// See the LICENSE file in the project root for full license information.

using System.Runtime.CompilerServices;

using Row = System.Collections.Generic.IReadOnlyDictionary<string, object?>;

namespace ReactiveDB;

/// <summary>Uses spillable key counts for bounded SQL set operations.</summary>
internal static class SqlBudgetedSet
{
    /// <summary>Retains right counts first where required, and emits original rows in encounter order.</summary>
    /// <param name="plan">Aligned and promoted inputs.</param>
    /// <param name="names">Output columns in comparison order.</param>
    /// <param name="operation">Set operation other than streaming UNION ALL.</param>
    /// <param name="token">Enumeration cancellation.</param>
    /// <returns>Accepted original rows.</returns>
    internal static async IAsyncEnumerable<Row> Run(
        SqlSetPlan plan,
        string[] names,
        IntegerSetOperation operation,
        [EnumeratorCancellation] CancellationToken token)
    {
        var comparer = SqlKeyComparer.WithCollations(plan.Origin.Collations ?? new SqlCollation?[names.Length]);
        using var counts = new SqlSpillKeyCounts(SqlStatementLimits.Resources!, comparer, token);
        var union = operation == IntegerSetOperation.Union;
        if (!union)
        {
            await IndexRight(plan.Second, names, operation is IntegerSetOperation.IntersectAll or IntegerSetOperation.ExceptAll, counts, token).ConfigureAwait(false);
        }

        var source = union ? plan.First.Concat(plan.Second) : plan.First;
        await foreach (var row in source.WithCancellation(token).ConfigureAwait(false))
        {
            token.ThrowIfCancellationRequested();
            var key = ReadKey(row, names);
            var previous = counts.Get(key);
            if (Accept(counts, operation, key, previous))
            {
                yield return row;
            }
        }
    }

    /// <summary>Stores right membership or multiplicities under the aligned comparison policy.</summary>
    /// <param name="source">Right input.</param>
    /// <param name="names">Comparison columns.</param>
    /// <param name="all">Whether to count duplicate occurrences.</param>
    /// <param name="counts">Spillable key storage.</param>
    /// <param name="token">Enumeration cancellation.</param>
    /// <returns>Indexing completion.</returns>
    private static async ValueTask IndexRight(IAsyncEnumerable<Row> source, string[] names, bool all, SqlSpillKeyCounts counts, CancellationToken token)
    {
        await using var cursor = source.GetAsyncEnumerator(token);
        while (await cursor.MoveNextAsync().ConfigureAwait(false))
        {
            token.ThrowIfCancellationRequested();
            var key = ReadKey(cursor.Current, names);
            var previous = counts.Get(key);
            if (all || previous == SqlSpillKeyCounts.Missing)
            {
                counts.Set(key, previous, checked(Math.Max(previous, 0) + 1));
            }
        }
    }

    /// <summary>Consumes a matching right occurrence or tracks a new distinct left key.</summary>
    /// <param name="counts">Spillable key counts.</param>
    /// <param name="operation">Set semantics.</param>
    /// <param name="key">Probed key.</param>
    /// <param name="previous">Count found by the probe.</param>
    /// <returns>Whether the left occurrence is part of the result.</returns>
    private static bool Accept(SqlSpillKeyCounts counts, IntegerSetOperation operation, object?[] key, long previous)
    {
        if (operation is IntegerSetOperation.Union or IntegerSetOperation.Except)
        {
            if (previous != SqlSpillKeyCounts.Missing)
            {
                return false;
            }

            counts.Set(key, previous, 1);
            return true;
        }

        var matched = previous > 0;
        if (matched)
        {
            counts.Set(key, previous, previous - 1);
        }

        return matched != (operation == IntegerSetOperation.ExceptAll);
    }

    /// <summary>Reads the common aligned tuple.</summary>
    /// <param name="row">Original operand row.</param>
    /// <param name="names">Common column names.</param>
    /// <returns>Key in comparison order.</returns>
    private static object?[] ReadKey(Row row, string[] names)
    {
        var key = new object?[names.Length];
        for (var index = 0; index < names.Length; index++)
        {
            key[index] = row[names[index]];
        }

        return key;
    }
}
