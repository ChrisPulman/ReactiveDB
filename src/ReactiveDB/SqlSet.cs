// Copyright (c) 2019-2026 Chris Pulman and contributors. All rights reserved.
// Chris Pulman and contributors licenses this file to you under the MIT license.
// See the LICENSE file in the project root for full license information.

using System.Runtime.CompilerServices;
using Row = System.Collections.Generic.IReadOnlyDictionary<string, object?>;

namespace ReactiveDB;

/// <summary>Aligns query projections before applying a set or multiset operation.</summary>
internal static class SqlSet
{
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
        var names = left.Names;
        if (byName)
        {
            var known = ValidateNames(left.Names);
            ValidateRightNames(right.Names);

            var merged = new List<string>(names);
            foreach (var name in right.Names)
            {
                if (known.Add(name))
                {
                    merged.Add(name);
                }
            }

            names = merged.ToArray();
        }
        else if (names.Length != right.Names.Length)
        {
            throw new FormatException("Set operands must project the same number of columns.");
        }

        var plan = new SqlSetPlan(left, right, names, byName, cancellationToken);
        var first = plan.First;
        var second = plan.Second;
        var kind = SqlIntegerSet.Resolve(operation, all);
        if (kind == IntegerSetOperation.UnionAll)
        {
            return new(names, first.Concat(second), plan.Origin);
        }

        var comparer = new RowComparer(names, plan.Origin.Collations);
        if (SqlVectorization.Enabled && names.Length == 1 && plan.Origin.CastTypes?[0] == "INTEGER")
        {
            return new(names, SqlIntegerSet.Execute(first, second, names[0], kind, comparer, cancellationToken), plan.Origin);
        }

        var rows = kind switch
        {
            IntegerSetOperation.Union => first.Union(second, comparer),
            IntegerSetOperation.Intersect => first.Intersect(second, comparer),
            IntegerSetOperation.IntersectAll => first.IntersectAll(second, comparer, cancellationToken),
            IntegerSetOperation.ExceptAll => first.ExceptAll(second, comparer, cancellationToken),
            _ => first.Except(second, comparer),
        };
        return new(names, rows, plan.Origin);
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
    /// <param name="collations">Optional policy per aligned position.</param>
    internal sealed class RowComparer(string[] names, SqlCollation?[]? collations = null) : IEqualityComparer<Row>
    {
        /// <inheritdoc/>
        public bool Equals(Row? x, Row? y)
        {
            for (var index = 0; index < names.Length; index++)
            {
                var left = x![names[index]];
                var right = y![names[index]];
                var equal = collations?[index] is { } policy && left is string a && right is string b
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
                hash.Add(collations?[index] is { } policy && value is string text ? policy.GetHashCode(text) : SqlJoinKeys.Hash(value));
            }

            return hash.ToHashCode();
        }
    }
}
