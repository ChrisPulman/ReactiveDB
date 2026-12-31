// Copyright (c) 2019-2026 Chris Pulman and contributors. All rights reserved.
// Chris Pulman and contributors licenses this file to you under the MIT license.
// See the LICENSE file in the project root for full license information.

using System.Runtime.CompilerServices;
using Row = System.Collections.Generic.IReadOnlyDictionary<string, object?>;

namespace ReactiveDB;

/// <summary>Aligns query projections before applying a set or multiset operation.</summary>
internal static class SqlSet
{
    /// <summary>EXPLAIN field describing set execution.</summary>
    private const string ExecutionField = "set_execution";

    /// <summary>Combines two operands without enumerating either during binding.</summary>
    /// <param name="left">Left input.</param>
    /// <param name="right">Right input.</param>
    /// <param name="operation">Validated operator.</param>
    /// <param name="cancellationToken">Scan cancellation.</param>
    /// <returns>The combined projection.</returns>
    /// <exception cref="FormatException">The positional inputs differ in width.</exception>
    internal static SqlResult Combine(SqlResult left, SqlResult right, string operation, CancellationToken cancellationToken)
    {
        var byName = operation.EndsWith("NAME", StringComparison.OrdinalIgnoreCase);
        var all = operation.Contains("ALL", StringComparison.OrdinalIgnoreCase);
        if (!byName && left.Names.Length != right.Names.Length)
        {
            throw new FormatException("Set operands must project the same number of columns.");
        }

        var names = byName ? NamedColumns(left, right) : left.Names;
        var plan = new SqlSetPlan(left, right, names, byName, cancellationToken);
        var origin = left.Origin?.RenamedDuplicates == true ? plan.Origin with { RenamedDuplicates = true } : plan.Origin;
        var first = plan.First;
        var second = plan.Second;
        var kind = SqlIntegerSet.Resolve(operation, all);
        if (kind == IntegerSetOperation.UnionAll)
        {
            SqlExplain.Field(ExecutionField, "streaming concatenation");
            return new(names, first.Concat(second), origin);
        }

        if (SqlStatementLimits.Active.QueryMemoryBytes < long.MaxValue)
        {
            SqlExplain.Field(ExecutionField, "budgeted spill");
            return new(names, SqlBudgetedSet.Run(plan, names, kind, cancellationToken), origin);
        }

        return new(names, UnlimitedSet(plan, names, kind, cancellationToken), origin);
    }

    /// <summary>Renames or pads one input stream.</summary>
    /// <param name="rows">Incoming records.</param>
    /// <param name="names">Output column names.</param>
    /// <param name="lookup">Input name per output position.</param>
    /// <param name="cancellationToken">Scan cancellation.</param>
    /// <returns>Aligned records.</returns>
    internal static async IAsyncEnumerable<Row> Remap(
        IAsyncEnumerable<Row> rows,
        string[] names,
        string[] lookup,
        [EnumeratorCancellation] CancellationToken cancellationToken)
    {
        await foreach (var row in rows.WithCancellation(cancellationToken).ConfigureAwait(false))
        {
            var output = new Dictionary<string, object?>(names.Length, StringComparer.OrdinalIgnoreCase);
            for (var index = 0; index < names.Length; index++)
            {
                _ = row.TryGetValue(lookup[index], out var value);
                output.Add(names[index], value);
            }

            yield return output;
        }
    }

    /// <summary>Skips rewriting rows whose column layout already matches.</summary>
    /// <param name="source">Input projection.</param>
    /// <param name="names">Output layout.</param>
    /// <param name="byName">Fill missing fields with null.</param>
    /// <param name="cancellationToken">Scan cancellation.</param>
    /// <returns>Aligned rows.</returns>
    internal static IAsyncEnumerable<Row> Align(SqlResult source, string[] names, bool byName, CancellationToken cancellationToken) =>
        source.Names.AsSpan().SequenceEqual(names) ? source.Rows : Remap(source.Rows, names, byName ? names : source.Names, cancellationToken);

    /// <summary>Chooses the integer or general row path when a byte limit is absent.</summary>
    /// <param name="plan">Aligned operands.</param>
    /// <param name="names">Output column names.</param>
    /// <param name="kind">Set operation.</param>
    /// <param name="token">Query cancellation.</param>
    /// <returns>Rows in encounter order.</returns>
    private static IAsyncEnumerable<Row> UnlimitedSet(SqlSetPlan plan, string[] names, IntegerSetOperation kind, CancellationToken token)
    {
        var comparer = new RowComparer(names, plan.Origin.Policies);
        if (!SqlVectorization.Enabled || !SqlIntegerSet.Supports(names, plan.Origin.CastTypes))
        {
            SqlExplain.Field(ExecutionField, "row");
            return CombineRows(plan, kind, comparer, token);
        }

        if (SqlStatementLimits.Active.BufferRows != int.MaxValue)
        {
            SqlExplain.Field(ExecutionField, "integer row");
            return SqlIntegerSet.Execute(plan.First, plan.Second, names, kind, comparer, token);
        }

        SqlExplain.Field(ExecutionField, "integer batch");
        return SqlIntegerSetBatch.Execute(plan.First, plan.Second, names, kind, comparer, token);
    }

    /// <summary>Combines aligned row streams after the concatenation and typed fast paths.</summary>
    /// <param name="plan">Operands with common column names and conversions.</param>
    /// <param name="kind">Set or multiset operation.</param>
    /// <param name="comparer">Common row equality policy.</param>
    /// <param name="cancellationToken">Scan cancellation.</param>
    /// <returns>The lazy result stream.</returns>
    private static IAsyncEnumerable<Row> CombineRows(SqlSetPlan plan, IntegerSetOperation kind, RowComparer comparer, CancellationToken cancellationToken)
    {
        if (kind == IntegerSetOperation.IntersectAll)
        {
            return plan.First.IntersectAll(plan.Second, comparer, cancellationToken);
        }

        return kind == IntegerSetOperation.ExceptAll
            ? plan.First.ExceptAll(plan.Second, comparer, cancellationToken)
            : kind switch
            {
                IntegerSetOperation.Union => Unique(plan.First.Concat(plan.Second), null, comparer, false, cancellationToken),
                IntegerSetOperation.Intersect => Unique(plan.First, plan.Second, comparer, true, cancellationToken),
                _ => Unique(plan.First, plan.Second, comparer, false, cancellationToken),
            };
    }

    /// <summary>Streams distinct set results while charging one slot for each retained SQL key.</summary>
    /// <param name="source">Left input or concatenated union inputs.</param>
    /// <param name="other">Right side for intersection or subtraction.</param>
    /// <param name="comparer">Aligned SQL equality and collation rules.</param>
    /// <param name="intersection">Whether to consume common keys instead of emitting new ones.</param>
    /// <param name="token">Execution cancellation.</param>
    /// <returns>Rows in first-occurrence order.</returns>
    private static async IAsyncEnumerable<Row> Unique(
        IAsyncEnumerable<Row> source,
        IAsyncEnumerable<Row>? other,
        RowComparer comparer,
        bool intersection,
        [EnumeratorCancellation] CancellationToken token)
    {
        var keys = new HashSet<Row>(comparer);
        var limits = SqlStatementLimits.Active;
        if (other is not null)
        {
            await foreach (var row in other.WithCancellation(token).ConfigureAwait(false))
            {
                token.ThrowIfCancellationRequested();
                _ = limits.Retain(keys, row);
            }
        }

        await foreach (var row in source.WithCancellation(token).ConfigureAwait(false))
        {
            token.ThrowIfCancellationRequested();
            if (intersection ? keys.Remove(row) : limits.Retain(keys, row))
            {
                yield return row;
            }
        }
    }

    /// <summary>Validates and merges column names from a pair of name-aligned operands.</summary>
    /// <param name="left">First operand.</param>
    /// <param name="right">Second operand.</param>
    /// <returns>First operand labels followed by new labels from the second operand.</returns>
    /// <exception cref="FormatException">An operand has repeated labels.</exception>
    private static string[] NamedColumns(SqlResult left, SqlResult right)
    {
        if (left.Origin?.RenamedDuplicates == true || right.Origin?.RenamedDuplicates == true)
        {
            throw new FormatException("Duplicate projection column.");
        }

        var known = ValidateNames(left.Names);
        ValidateRightNames(right.Names);
        var merged = new List<string>(left.Names);
        foreach (var name in right.Names)
        {
            if (known.Add(name))
            {
                merged.Add(name);
            }
        }

        return merged.ToArray();
    }

    /// <summary>Validates multiple right labels without allocating for singleton projections.</summary>
    /// <param name="names">Right operand labels.</param>
    private static void ValidateRightNames(string[] names)
    {
        if (names.Length > 1)
        {
            _ = ValidateNames(names);
        }
    }

    /// <summary>Rejects ambiguous operand labels before aligning streams.</summary>
    /// <param name="names">Operand projection labels.</param>
    /// <returns>The validated unique labels.</returns>
    /// <exception cref="FormatException">An operand repeats a label.</exception>
    private static HashSet<string> ValidateNames(string[] names)
    {
        var unique = new HashSet<string>(StringComparer.OrdinalIgnoreCase);
        foreach (var name in names)
        {
            if (!unique.Add(name))
            {
                throw new FormatException("BY NAME set operands require unique column names.");
            }
        }

        return unique;
    }

    /// <summary>Compares projected values, treating two nulls as equal for set operations.</summary>
    /// <param name="names">Shared row layout.</param>
    /// <param name="policies">Optional policy per aligned position.</param>
    internal sealed class RowComparer(string[] names, SqlTextPolicy[]? policies = null) : IEqualityComparer<Row>
    {
        /// <summary>Collations of the current statement, resolved when the first row is compared.</summary>
        private SqlCollation?[]? _collations;

        /// <inheritdoc/>
        public bool Equals(Row? x, Row? y)
        {
            for (var index = 0; index < names.Length; index++)
            {
                var left = x![names[index]];
                var right = y![names[index]];
                var equal = Collation(index) is { } policy && left is string a && right is string b
                    ? policy.Equals(a, b)
                    : SqlJoinKeys.Equal(left, right);
                if (!equal)
                {
                    return false;
                }
            }

            return true;
        }

        /// <inheritdoc/>
        public int GetHashCode(Row obj)
        {
            HashCode hash = default;
            for (var index = 0; index < names.Length; index++)
            {
                var value = obj[names[index]];
                hash.Add(Collation(index) is { } policy && SqlCollation.Text(value) is { } text ? policy.GetHashCode(text) : SqlJoinKeys.Hash(value));
            }

            return hash.ToHashCode();
        }

        /// <summary>Gets the collation of one column.</summary>
        /// <param name="index">Column position.</param>
        /// <returns>Collation, or null.</returns>
        [System.Runtime.CompilerServices.MethodImpl(System.Runtime.CompilerServices.MethodImplOptions.AggressiveInlining)]
        private SqlCollation? Collation(int index) => policies is null ? null : (_collations ??= Array.ConvertAll(policies, static policy => policy.Current))[index];
    }
}
