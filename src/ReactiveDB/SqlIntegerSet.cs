// Copyright (c) 2019-2026 Chris Pulman and contributors. All rights reserved.
// Chris Pulman and contributors licenses this file to you under the MIT license.
// See the LICENSE file in the project root for full license information.

using System.Runtime.CompilerServices;
using Row = System.Collections.Generic.IReadOnlyDictionary<string, object?>;

namespace ReactiveDB;

/// <summary>Executes integer set operations while preserving their source rows.</summary>
internal static class SqlIntegerSet
{
    /// <summary>Checks aligned declarations and unambiguous column names.</summary>
    /// <param name="names">Output labels.</param>
    /// <param name="types">Common SQL declarations.</param>
    /// <returns>Whether the projection can use integer keys.</returns>
    internal static bool Supports(string[] names, string?[]? types)
    {
        if (names.Length == 0 || types?.Length != names.Length)
        {
            return false;
        }

        if (names.Length == 1)
        {
            return types[0] == "INTEGER";
        }

        var seen = new HashSet<string>(names.Length, StringComparer.OrdinalIgnoreCase);
        for (var index = 0; index < names.Length; index++)
        {
            if (types[index] != "INTEGER" || !seen.Add(names[index]))
            {
                return false;
            }
        }

        return true;
    }

    /// <summary>Combines integer projections using streaming set state.</summary>
    /// <param name="left">Left operand rows.</param>
    /// <param name="right">Right operand rows.</param>
    /// <param name="names">The aligned integer projection names.</param>
    /// <param name="operation">The set or multiset operation.</param>
    /// <param name="comparer">Fallback row equality policy.</param>
    /// <param name="cancellationToken">Scan cancellation.</param>
    /// <returns>Accepted original rows in operand order.</returns>
    internal static async IAsyncEnumerable<Row> Execute(
        IAsyncEnumerable<Row> left,
        IAsyncEnumerable<Row> right,
        string[] names,
        IntegerSetOperation operation,
        IEqualityComparer<Row> comparer,
        [EnumeratorCancellation] CancellationToken cancellationToken)
    {
        cancellationToken.ThrowIfCancellationRequested();
        ISqlIntegerSetTracker state = names.Length == 1
            ? new SqlIntegerSetState(names[0], operation, comparer)
            : new SqlIntegerSetColumns(names, operation, comparer);
        var union = operation is IntegerSetOperation.Union or IntegerSetOperation.UnionAll;
        if (!union)
        {
            await foreach (var row in right.WithCancellation(cancellationToken).ConfigureAwait(false))
            {
                cancellationToken.ThrowIfCancellationRequested();
                state.AddRight(row);
            }

            cancellationToken.ThrowIfCancellationRequested();
        }

        var source = union ? left.Concat(right) : left;
        await foreach (var row in source.WithCancellation(cancellationToken).ConfigureAwait(false))
        {
            cancellationToken.ThrowIfCancellationRequested();
            if (operation == IntegerSetOperation.UnionAll || state.Accept(row))
            {
                yield return row;
            }
        }

        cancellationToken.ThrowIfCancellationRequested();
    }

    /// <summary>Resolves a SQL set operator to its integer execution mode.</summary>
    /// <param name="operation">SQL operator text including optional modifiers.</param>
    /// <param name="all">Whether duplicate multiplicities are retained.</param>
    /// <returns>The corresponding integer operation.</returns>
    /// <exception cref="FormatException">The SQL operator is not supported.</exception>
    internal static IntegerSetOperation Resolve(string operation, bool all)
    {
        if (operation.StartsWith("UNION", StringComparison.OrdinalIgnoreCase))
        {
            return all ? IntegerSetOperation.UnionAll : IntegerSetOperation.Union;
        }

        if (operation.StartsWith("INTERSECT", StringComparison.OrdinalIgnoreCase))
        {
            return all ? IntegerSetOperation.IntersectAll : IntegerSetOperation.Intersect;
        }

        if (operation.StartsWith("EXCEPT", StringComparison.OrdinalIgnoreCase))
        {
            return all ? IntegerSetOperation.ExceptAll : IntegerSetOperation.Except;
        }

        throw new FormatException($"Unsupported set operator '{operation}'.");
    }
}
