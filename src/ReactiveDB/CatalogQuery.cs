// Copyright (c) 2019-2026 Chris Pulman and contributors. All rights reserved.
// Chris Pulman and contributors licenses this file to you under the MIT license.
// See the LICENSE file in the project root for full license information.

using System.Text.RegularExpressions;
using Pair = ReactiveDB.SqlJoinPair;
using Row = System.Collections.Generic.IReadOnlyDictionary<string, object?>;

namespace ReactiveDB;

/// <summary>Binds a SELECT to tables from a single catalog view.</summary>
internal static class CatalogQuery
{
    /// <summary>Resolves the input tables and builds a relational pipeline.</summary>
    /// <param name="sql">Statement text.</param>
    /// <param name="catalog">Table resolver, nesting depth and captured statement services.</param>
    /// <param name="cancellationToken">Cancels enumeration.</param>
    /// <param name="sequences">Optional transaction or snapshot counter bindings.</param>
    /// <returns>Projected rows.</returns>
    /// <exception cref="ArgumentException">The requested key is unavailable.</exception>
    [System.Runtime.CompilerServices.MethodImpl(System.Runtime.CompilerServices.MethodImplOptions.AggressiveInlining)]
    internal static SqlResult Execute(string sql, in SqlCatalog catalog, CancellationToken cancellationToken, SqlSequenceBindings? sequences = null)
    {
        sql = SqlPragmaShowTables.Normalize(SqlComments.Normalize(sql).TrimEnd());
        var (resolve, depth, started, random, bindings) = catalog;
        (sql, resolve) = SqlInformation.PrepareNative(sql, resolve);
        var instant = started ?? new SqlTransactionContext();
        var root = instant.Query is null;
        if (root)
        {
            instant = instant.Statement(sql);
            var original = resolve;
            System.Collections.Concurrent.ConcurrentDictionary<string, ISqlSource>? sources = null;
            resolve = name => LazyInitializer.EnsureInitialized(ref sources, static () => new(StringComparer.OrdinalIgnoreCase))
                .GetOrAdd(
                    name,
                    static (key, source) =>
                    {
                        var resolved = source(key);
                        return resolved is ITableState table ? table.Fork(false) : resolved;
                    },
                    original);
        }

        if (sql.Contains("table_info", StringComparison.OrdinalIgnoreCase))
        {
            (sql, resolve) = SqlTableInfo.Prepare(sql, resolve);
        }

        (sql, resolve) = SqlTimezoneNames.Prepare(sql, resolve, instant.StatementStarted);

        var result = SqlVirtualColumns.Public(SqlExplain.Bind(sql, resolve, depth, sequences, instant, cancellationToken, bindings)
            ?? SqlDescribe.Bind(sql, resolve, cancellationToken, bindings)
            ?? SqlScope.ExecuteNormalized(sql, statement => Bind(statement, new(resolve, depth, instant, random, bindings), cancellationToken), sequences, instant, bindings, cancellationToken));
        return root
            ? SqlStatementRows.Bind(result, () => Execute(sql, new(resolve, depth, (started ?? instant).Statement(sql), random, bindings), cancellationToken, sequences), cancellationToken)
            : result;
    }

    /// <summary>Joins two already bound inputs, including derived relations.</summary>
    /// <param name="statement">Parsed selection.</param>
    /// <param name="left">Left relation.</param>
    /// <param name="right">Right relation.</param>
    /// <param name="cancellationToken">Enumeration cancellation.</param>
    /// <param name="queries">Bound subquery values.</param>
    /// <returns>Joined projection.</returns>
    /// <exception cref="ArgumentException">A shared key is unavailable.</exception>
    internal static SqlResult BindJoin(Match statement, SqlResult left, SqlResult right, CancellationToken cancellationToken, SqlSubqueries? queries = null)
    {
        var (pairs, schema) = Stage(statement, left.Rows, (left.Names, left.Origin?.Collations), right, null, queries, cancellationToken);
        return SqlExtensions.Bind(pairs, statement, schema.Columns, cancellationToken, schema.Visible, queries);
    }

    /// <summary>Joins an input or prior chain without applying final SELECT clauses.</summary>
    /// <param name="statement">Current join specification.</param>
    /// <param name="left">Left stream.</param>
    /// <param name="metadata">Left column labels and comparison policies.</param>
    /// <param name="right">Right input.</param>
    /// <param name="previous">Prior joined schema.</param>
    /// <param name="queries">Bound subquery values.</param>
    /// <param name="token">Query cancellation.</param>
    /// <returns>Pair stream and bindings.</returns>
    internal static (IAsyncEnumerable<Pair> Rows, SqlJoinSchema Schema) Stage(
        Match statement,
        IAsyncEnumerable<object> left,
        (string[] Labels, SqlCollation?[]? Policies) metadata,
        SqlResult right,
        SqlJoinSchema? previous,
        SqlSubqueries? queries,
        CancellationToken token)
    {
        var (labels, leftPolicies) = metadata;
        if (previous is null)
        {
            left = SqlSampling.Apply(left, statement.Groups["leftSample"], token);
        }

        right = right with { Rows = SqlSampling.Apply(right.Rows, statement.Groups["rightSample"], token) };
        var shared = SqlJoinSchema.Shared(statement, labels, right.Names);
        var kind = statement.Groups["kind"].Value.ToUpperInvariant();
        var condition = statement.Groups["condition"].Value;
        var lateral = queries?.Lateral(statement);
        var schema = new SqlJoinSchema(statement, labels, right.Names, shared, previous, lateral, (leftPolicies, right.Origin?.Collations));
        SqlVirtualColumns.Join(right, statement, schema);

        queries?.Map(schema.Scope);
        if (lateral is not null)
        {
            var lateralCollated = CollatedCondition(statement, schema, shared, previous, ref condition);
            return (lateral.Join(left, right.Rows, Predicate(statement, condition, schema, queries), (kind, LateralKeys(shared, lateralCollated)), token), schema);
        }

        if (kind == "POSITIONAL")
        {
            return (left.PositionalJoin(right.Rows, (static (x, y) => new Pair(x, y), static x => new Pair(x, null), static y => new Pair(null, y)), token), schema);
        }

        if (statement.Groups["asof"].Success)
        {
            return (SqlAsOfJoin.Bind(left, right.Rows, schema, (shared, condition, kind), queries?.Outer, token), schema);
        }

        var collated = CollatedCondition(statement, schema, shared, previous, ref condition);
        var test = Predicate(statement, condition, schema, queries);
        return JoinKeys(schema, shared, condition, collated) is { } names
            ? (KeyJoin(left, right.Rows, names, shared, kind, token), schema)
            : (SqlPredicateJoin.Execute(left, right.Rows, test, kind, token), schema);
    }

    /// <summary>Binds one query operand against the captured catalog.</summary>
    /// <param name="statement">Parsed selection.</param>
    /// <param name="catalog">Catalog lookup and nesting level.</param>
    /// <param name="cancellationToken">Enumeration cancellation.</param>
    /// <returns>Bound selection.</returns>
    /// <exception cref="ArgumentException">The requested key is unavailable.</exception>
    internal static SqlResult Bind(Match statement, in SqlCatalog catalog, CancellationToken cancellationToken)
    {
        var left = catalog.Resolve(statement.Groups["table"].Value);
        if (!statement.Groups["right"].Success)
        {
            return left.Query(statement, catalog, cancellationToken);
        }

        var right = catalog.Resolve(statement.Groups["right"].Value);
        var allColumns = SqlGrammar.Parse("SELECT * FROM input");
        return BindJoin(statement, left.Query(allColumns, catalog, cancellationToken), right.Query(allColumns, catalog, cancellationToken), cancellationToken);
    }

    /// <summary>Joins using one or more equality keys.</summary>
    /// <param name="left">Probe rows.</param>
    /// <param name="right">Indexed rows.</param>
    /// <param name="names">Key names and null comparison.</param>
    /// <param name="shared">Shared keys.</param>
    /// <param name="kind">Join type.</param>
    /// <param name="token">Enumeration cancellation.</param>
    /// <returns>Matched and preserved rows.</returns>
    private static IAsyncEnumerable<Pair> KeyJoin(
        IAsyncEnumerable<object> left,
        IAsyncEnumerable<Row> right,
        (string Left, string Right, bool NullSafe) names,
        string[] shared,
        string kind,
        CancellationToken token)
    {
        var comparer = new SqlJoinKeys(shared, names.NullSafe);
        object LeftKey(object row) => comparer.Read(row, names.Left);
        object RightKey(Row row) => comparer.Read(row, names.Right);
        if (kind is "SEMI" or "ANTI")
        {
            var filtered = kind == "SEMI"
                ? left.SemiJoin(right, LeftKey, RightKey, comparer, token)
                : left.AntiJoin(right, LeftKey, RightKey, comparer, token);
            return filtered.Select(static row => new Pair(row, null));
        }

        return Join(left, right, LeftKey, RightKey, kind, comparer, token);
    }

    /// <summary>Leaves collated shared-key comparisons to the bound predicate.</summary>
    /// <param name="shared">Shared key columns.</param>
    /// <param name="collated">Whether the predicate applies a collation policy.</param>
    /// <returns>Keys requiring direct value comparison.</returns>
    [System.Runtime.CompilerServices.MethodImpl(System.Runtime.CompilerServices.MethodImplOptions.AggressiveInlining)]
    private static string[] LateralKeys(string[] shared, bool collated) => collated ? [] : shared;

    /// <summary>Builds comparison-aware shared-key conditions when source policies require them.</summary>
    /// <param name="statement">Join specification.</param>
    /// <param name="schema">Bound readers.</param>
    /// <param name="shared">Shared column names.</param>
    /// <param name="previous">Previous chain stage.</param>
    /// <param name="condition">Condition updated for shared keys.</param>
    /// <returns>Whether a comparison policy requires predicate execution.</returns>
    private static bool CollatedCondition(Match statement, SqlJoinSchema schema, string[] shared, SqlJoinSchema? previous, ref string condition)
    {
        var collated = false;
        foreach (var read in schema.Scope.Values)
        {
            if (SqlCollatedReader<Pair>.Policy(read) is null)
            {
                continue;
            }

            collated = true;
            break;
        }

        if (collated && shared.Length != 0)
        {
            var leftAlias = SqlProjection.Source(statement, false);
            var rightAlias = SqlProjection.Source(statement, true);
            condition = string.Join(" AND ", Array.ConvertAll(shared, key => $"{(previous is null ? $"{leftAlias}.{key}" : key)} = {rightAlias}.{key}"));
        }

        return collated;
    }

    /// <summary>Resolves direct equality keys for joins without collation policies.</summary>
    /// <param name="schema">Joined readers.</param>
    /// <param name="shared">Names shared by both sources.</param>
    /// <param name="condition">Join condition.</param>
    /// <param name="collated">Whether comparison needs the expression evaluator.</param>
    /// <returns>Direct keys or null for predicate execution.</returns>
    private static (string Left, string Right, bool NullSafe)? JoinKeys(SqlJoinSchema schema, string[] shared, string condition, bool collated)
    {
        if (collated)
        {
            return null;
        }

        return shared.Length == 0 ? schema.Keys(condition) : (shared[0], shared[0], false);
    }

    /// <summary>Validates every condition before enumerating either source.</summary>
    /// <param name="statement">Parsed join.</param>
    /// <param name="condition">Optional condition.</param>
    /// <param name="schema">Joined bindings.</param>
    /// <param name="queries">Optional subquery bindings.</param>
    /// <returns>Predicate or the Cartesian product condition.</returns>
    private static SqlJoinTest Predicate(Match statement, string condition, SqlJoinSchema schema, SqlSubqueries? queries)
    {
        var (left, prepare) = queries?.BindJoin(statement, condition, schema) ?? default;
        var test = condition.Length == 0
            ? static _ => (bool?)true
            : new SqlPredicate<Pair>(
                new SqlExpression<Pair>(condition, schema.Scope, true) { Outer = queries?.Outer },
                SqlComparison.Values,
                false).Bind();
        return new(test, left, prepare);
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
        IAsyncEnumerable<object> left,
        IAsyncEnumerable<Row> right,
        Func<object, object> leftKey,
        Func<Row, object> rightKey,
        string kind,
        SqlJoinKeys comparer,
        CancellationToken cancellationToken)
    {
        Func<object, Pair>? leftOnly = kind is "LEFT" or "FULL" ? static row => new(row, null) : null;
        Func<Row, Pair>? rightOnly = kind is "RIGHT" or "FULL" ? static row => new(null, row) : null;
        return left.OuterHashJoin(right, leftKey, rightKey, (static (x, y) => new Pair(x, y), leftOnly, rightOnly), comparer, cancellationToken);
    }
}
