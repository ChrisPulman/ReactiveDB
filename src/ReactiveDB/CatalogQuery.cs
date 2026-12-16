// Copyright (c) 2019-2026 Chris Pulman and contributors. All rights reserved.
// Chris Pulman and contributors licenses this file to you under the MIT license.
// See the LICENSE file in the project root for full license information.

using Pair = ReactiveDB.SqlJoinPair;
using Row = System.Collections.Generic.IReadOnlyDictionary<string, object?>;

namespace ReactiveDB;

/// <summary>Binds a SELECT to tables from a single catalog view.</summary>
internal static class CatalogQuery
{
    /// <summary>Resolves the input tables and builds a relational pipeline.</summary>
    /// <param name="sql">Statement text.</param>
    /// <param name="resolve">Table resolver for one catalog snapshot.</param>
    /// <param name="cancellationToken">Cancels enumeration.</param>
    /// <returns>Projected rows.</returns>
    /// <exception cref="ArgumentException">The requested key is unavailable.</exception>
    [System.Runtime.CompilerServices.MethodImpl(System.Runtime.CompilerServices.MethodImplOptions.AggressiveInlining)]
    internal static IAsyncEnumerable<Row> Execute(string sql, Func<string, ITableState> resolve, CancellationToken cancellationToken) =>
        SqlScope.Execute(sql, statement => Bind(statement, resolve, cancellationToken), cancellationToken);

    /// <summary>Joins two already bound inputs, including derived relations.</summary>
    /// <param name="statement">Parsed selection.</param>
    /// <param name="left">Left relation.</param>
    /// <param name="right">Right relation.</param>
    /// <param name="cancellationToken">Enumeration cancellation.</param>
    /// <returns>Joined projection.</returns>
    /// <exception cref="ArgumentException">A shared key is unavailable.</exception>
    internal static SqlResult BindJoin(System.Text.RegularExpressions.Match statement, SqlResult left, SqlResult right, CancellationToken cancellationToken)
    {
        var shared = SqlJoinSchema.Shared(statement, left.Names, right.Names);
        var kind = statement.Groups["kind"].Value.ToUpperInvariant();
        var condition = statement.Groups["condition"].Value;
        var schema = new SqlJoinSchema(statement, left.Names, right.Names, shared);
        var existence = kind is "SEMI" or "ANTI";
        var test = Predicate(condition, schema);
        var keys = shared.Length == 0 ? schema.Keys(condition) : (shared[0], shared[0], false);
        IAsyncEnumerable<Pair> pairs;
        if (keys is { } names)
        {
            var comparer = new SqlJoinKeys(shared, names.NullSafe);
            object LeftKey(Row row) => comparer.Read(row, names.Left);
            object RightKey(Row row) => comparer.Read(row, names.Right);
            if (existence)
            {
                var filtered = kind == "SEMI"
                    ? left.Rows.SemiJoin(right.Rows, LeftKey, RightKey, comparer, cancellationToken)
                    : left.Rows.AntiJoin(right.Rows, LeftKey, RightKey, comparer, cancellationToken);
                var columns = new Dictionary<string, Func<Row, object?>>(StringComparer.OrdinalIgnoreCase);
                foreach (var name in left.Names)
                {
                    columns.Add(name, row => row[name]);
                }

                return SqlExtensions.Bind(filtered, statement, columns, cancellationToken);
            }

            pairs = Join(left.Rows, right.Rows, LeftKey, RightKey, kind, comparer, cancellationToken);
        }
        else
        {
            pairs = SqlPredicateJoin.Execute(left.Rows, right.Rows, test, kind, cancellationToken);
            if (existence)
            {
                return SqlExtensions.Bind(pairs, statement, schema.LeftOnly(left.Names), cancellationToken, left.Names);
            }
        }

        return SqlExtensions.Bind(pairs, statement, schema.Columns, cancellationToken, schema.Visible);
    }

    /// <summary>Validates every condition before enumerating either source.</summary>
    /// <param name="condition">Optional condition.</param>
    /// <param name="schema">Joined bindings.</param>
    /// <returns>Predicate or the Cartesian product condition.</returns>
    private static Func<Pair, bool?> Predicate(string condition, SqlJoinSchema schema) =>
        condition.Length == 0 ? static _ => true : new SqlPredicate<Pair>(condition, schema.Columns, SqlComparison.Compare).Bind();

    /// <summary>Binds one query operand against the captured catalog.</summary>
    /// <param name="statement">Parsed selection.</param>
    /// <param name="resolve">Catalog lookup.</param>
    /// <param name="cancellationToken">Enumeration cancellation.</param>
    /// <returns>Bound selection.</returns>
    /// <exception cref="ArgumentException">The requested key is unavailable.</exception>
    private static SqlResult Bind(System.Text.RegularExpressions.Match statement, Func<string, ITableState> resolve, CancellationToken cancellationToken)
    {
        var left = resolve(statement.Groups["table"].Value);
        if (!statement.Groups["right"].Success)
        {
            return left.Query(statement, cancellationToken);
        }

        var right = resolve(statement.Groups["right"].Value);
        var allColumns = SqlGrammar.Parse("SELECT * FROM input");
        return BindJoin(statement, left.Query(allColumns, cancellationToken), right.Query(allColumns, cancellationToken), cancellationToken);
    }

    /// <summary>Chooses which unmatched inputs to retain.</summary>
    /// <param name="left">Left input stream.</param>
    /// <param name="right">Right input stream.</param>
    /// <param name="leftKey">Left key selector.</param>
    /// <param name="rightKey">Right key selector.</param>
    /// <param name="kind">Join kind.</param>
    /// <param name="comparer">SQL equality and key hashing.</param>
    /// <param name="cancellationToken">Cancels the join.</param>
    /// <returns>Matching and preserved pairs.</returns>
    private static IAsyncEnumerable<Pair> Join(
        IAsyncEnumerable<Row> left,
        IAsyncEnumerable<Row> right,
        Func<Row, object> leftKey,
        Func<Row, object> rightKey,
        string kind,
        SqlJoinKeys comparer,
        CancellationToken cancellationToken)
    {
        Func<Row, Pair>? leftOnly = kind is "LEFT" or "FULL" ? static row => new(row, null) : null;
        Func<Row, Pair>? rightOnly = kind is "RIGHT" or "FULL" ? static row => new(null, row) : null;
        return left.OuterHashJoin(right, leftKey, rightKey, (static (x, y) => new Pair(x, y), leftOnly, rightOnly), comparer, cancellationToken);
    }
}
