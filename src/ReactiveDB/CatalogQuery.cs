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
    /// <param name="positional">Whether this projection is consumed by position.</param>
    /// <returns>Projected rows.</returns>
    /// <exception cref="ArgumentException">The requested key is unavailable.</exception>
    [System.Runtime.CompilerServices.MethodImpl(System.Runtime.CompilerServices.MethodImplOptions.AggressiveInlining)]
    internal static SqlResult Execute(string sql, in SqlCatalog catalog, CancellationToken cancellationToken, SqlSequenceBindings? sequences = null, bool positional = false)
    {
        sql = SqlPragmaShowTables.Normalize(SqlComments.Normalize(sql).TrimEnd());
        var (resolve, depth, started, random, bindings) = catalog;
        (sql, resolve) = SqlInformation.PrepareNative(sql, resolve);
        var registrations = bindings;
        (sql, resolve, bindings) = SqlApplicationTables.Bind(sql, resolve, bindings, cancellationToken);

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

        if (sql.Contains(".match_bm25", StringComparison.OrdinalIgnoreCase))
        {
            bindings = SqlStatementBindings.WithFullText(bindings, resolve, cancellationToken);
        }

        if (sql.Contains("table_info", StringComparison.OrdinalIgnoreCase))
        {
            (sql, resolve) = SqlTableInfo.Prepare(sql, resolve);
        }

        if (SqlStorageQuery.Applies(sql))
        {
            (sql, resolve) = SqlStorageQuery.Prepare(sql, resolve);
        }

        (sql, resolve) = SqlTimezoneNames.Prepare(sql, resolve, instant.StatementStarted);

        bindings = bindings?.ForStatement(cancellationToken);
        var services = CatalogServices(bindings, registrations);
        var result = SqlVirtualColumns.Public(SqlExplain.Bind(sql, resolve, depth, sequences, instant, cancellationToken, bindings)
            ?? SqlDescribe.Bind(sql, resolve, cancellationToken, bindings)
            ?? SqlScope.ExecuteNormalized(
                sql,
                statement => Bind(statement, new(resolve, depth, instant, random, services), cancellationToken),
                sequences,
                instant,
                bindings,
                cancellationToken,
                (positional, PhysicalProjection(positional, resolve, cancellationToken))));
        return root
            ? SqlStatementRows.Bind(result, () => Execute(sql, new(resolve, depth, (started ?? instant).Statement(sql), random, services), cancellationToken, sequences, positional), cancellationToken)
            : result;
    }

    /// <summary>Retains the scan plan when a positional projection reads a directly stored table.</summary>
    /// <param name="statement">Parsed selection.</param>
    /// <param name="resolve">Captured catalog resolver.</param>
    /// <param name="queries">Positional query bindings.</param>
    /// <param name="token">Query cancellation.</param>
    /// <returns>A physical projection, or null for a source needing relational binding.</returns>
    internal static SqlResult? ProjectTable(Match statement, Func<string, ISqlSource> resolve, SqlSubqueries queries, CancellationToken token)
    {
        if (resolve(statement.Groups["table"].Value) is not SqlTable table)
        {
            return null;
        }

        using var plan = SqlExplain.Enter(SqlExplainScope.Input);
        return table.QueryProjection(statement, token, queries);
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
        if (left.Rows is SqlDeferred pendingLeft)
        {
            return Resume(pendingLeft, right, true, statement, cancellationToken, queries);
        }

        if (right.Rows is SqlDeferred pendingRight)
        {
            return Resume(pendingRight, left, false, statement, cancellationToken, queries);
        }

        left = SqlQuotedNames.Name(left, statement.Value, cancellationToken);
        right = SqlQuotedNames.Name(right, statement.Value, cancellationToken);
        var (pairs, schema) = Stage(statement, left.Rows, (left.Names, left.Origin?.Policies, left.Origin), right, null, queries, cancellationToken);
        return SqlJoinNullability.Bind(SqlExtensions.Bind(pairs, statement, schema.Columns, cancellationToken, schema.Visible, queries), statement, schema, left, right);

        static SqlResult Resume(SqlDeferred pending, SqlResult other, bool first, Match statement, CancellationToken token, SqlSubqueries? queries) =>
            pending.Then(resolved => first
                ? BindJoin(statement, resolved, other, token, queries)
                : BindJoin(statement, other, resolved, token, queries));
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
        (string[] Labels, SqlTextPolicy[]? Policies, SqlOrigin? Origin) metadata,
        SqlResult right,
        SqlJoinSchema? previous,
        SqlSubqueries? queries,
        CancellationToken token)
    {
        var (labels, leftPolicies, leftOrigin) = metadata;
        string?[] leftTypes = [];
        if (previous is null)
        {
            leftTypes = SqlTableSource.OutputTypes(labels.Length, leftOrigin);
            left = SqlSampling.Apply(left, statement.Groups["leftSample"], token);
        }

        right = right with { Rows = SqlSampling.Apply(right.Rows, statement.Groups["rightSample"], token) };
        var shared = SqlJoinSchema.Shared(statement, labels, right.Names);
        var kind = statement.Groups["kind"].Value.ToUpperInvariant();
        var condition = statement.Groups["condition"].Value;
        var lateral = queries?.Lateral(statement);
        var schema = new SqlJoinSchema(statement, labels, right.Names, shared, previous, lateral, (leftPolicies, right.Origin?.Policies));
        var rightTypes = SqlTableSource.OutputTypes(right.Names.Length, right.Origin);
        schema.Declare(labels, leftTypes, right.Names, rightTypes, shared, previous);
        SqlVirtualColumns.Join(right, statement, schema);

        queries?.Map(schema.Scope);
        if (lateral is not null)
        {
            SqlExplain.Field("join", "row");
            var options = (kind, shared, schema.SharedPolicies(shared));
            return (lateral.Join(left, right.Rows, Predicate(statement, condition, schema, queries), options, token), schema);
        }

        if (kind == "POSITIONAL")
        {
            SqlExplain.Field("join", "row");
            return (left.PositionalJoin(right.Rows, (static (x, y) => new Pair(x, y), static x => new Pair(x, null), static y => new Pair(null, y)), token), schema);
        }

        if (statement.Groups["asof"].Success)
        {
            SqlExplain.Field("join", "row");
            return (SqlAsOfJoin.Bind(left, right.Rows, schema, (shared, condition, kind), queries?.Outer, token), schema);
        }

        var test = Predicate(statement, condition, schema, queries);
        var keys = JoinKeys(schema, shared, condition);
        var batch = SqlIntegerJoin.TryBind(left, right, (labels, leftTypes, leftPolicies), rightTypes, keys, (kind, shared), token);
        return (batch ?? GeneralJoin(left, right, schema, (keys, kind, shared, test), condition, token), schema);
    }

    /// <summary>Binds one query operand against the captured catalog.</summary>
    /// <param name="statement">Parsed selection.</param>
    /// <param name="catalog">Catalog lookup and nesting level.</param>
    /// <param name="cancellationToken">Enumeration cancellation.</param>
    /// <returns>Bound selection.</returns>
    /// <exception cref="ArgumentException">The requested key is unavailable.</exception>
    internal static SqlResult Bind(Match statement, in SqlCatalog catalog, CancellationToken cancellationToken)
    {
        using var plan = SqlExplain.Enter(SqlExplainScope.Input);
        var left = catalog.Resolve(statement.Groups["table"].Value);
        if (!statement.Groups["right"].Success)
        {
            return left.Query(statement, catalog, cancellationToken);
        }

        var right = catalog.Resolve(statement.Groups["right"].Value);
        var allColumns = SqlGrammar.Parse("SELECT * FROM input");
        return BindJoin(statement, Operand(left, allColumns, catalog, cancellationToken), Operand(right, allColumns, catalog, cancellationToken), cancellationToken);
    }

    /// <summary>Supplies a direct table binder only for positional query scopes.</summary>
    /// <param name="positional">Whether an insertion consumes the projection by position.</param>
    /// <param name="resolve">Captured catalog resolver.</param>
    /// <param name="token">Query cancellation.</param>
    /// <returns>An optional physical projection binder.</returns>
    private static Func<Match, SqlSubqueries, SqlResult?>? PhysicalProjection(bool positional, Func<string, ISqlSource> resolve, CancellationToken token)
    {
        return positional ? Bind(resolve, token) : null;

        static Func<Match, SqlSubqueries, SqlResult?> Bind(Func<string, ISqlSource> source, CancellationToken cancellationToken) =>
            (statement, queries) => ProjectTable(statement, source, queries, cancellationToken);
    }

    /// <summary>Retains registrations for views that introduce table calls absent from the outer projection.</summary>
    /// <param name="bindings">Services required by the projection.</param>
    /// <param name="registrations">Original statement registrations.</param>
    /// <returns>Services for catalog queries.</returns>
    [System.Runtime.CompilerServices.MethodImpl(System.Runtime.CompilerServices.MethodImplOptions.AggressiveInlining)]
    private static SqlStatementBindings? CatalogServices(SqlStatementBindings? bindings, SqlStatementBindings? registrations) => bindings ?? registrations;

    /// <summary>Binds one physical join input as its own plan operator.</summary>
    /// <param name="source">Table or view.</param>
    /// <param name="statement">Wildcard selection.</param>
    /// <param name="catalog">Catalog lookup and nesting level.</param>
    /// <param name="token">Enumeration cancellation.</param>
    /// <returns>Bound input.</returns>
    private static SqlResult Operand(ISqlSource source, Match statement, in SqlCatalog catalog, CancellationToken token)
    {
        using var plan = SqlExplain.Enter(SqlExplainScope.Input);
        return source.Query(statement, catalog, token);
    }

    /// <summary>Builds the plan for a join outside the partitioned batch path.</summary>
    /// <param name="left">Probe input.</param>
    /// <param name="right">Build input.</param>
    /// <param name="schema">Bound join schema.</param>
    /// <param name="binding">Join keys, kind, shared names and residual predicate.</param>
    /// <param name="condition">Validated SQL condition.</param>
    /// <param name="token">Statement cancellation.</param>
    /// <returns>Matching and preserved rows.</returns>
    private static IAsyncEnumerable<Pair> GeneralJoin(
        IAsyncEnumerable<object> left,
        SqlResult right,
        SqlJoinSchema schema,
        ((string Left, string Right, bool NullSafe)? Keys, string Kind, string[] Shared, SqlJoinTest Test) binding,
        string condition,
        CancellationToken token)
    {
        var (keys, kind, shared, test) = binding;
        var spatial = SqlSpatialJoin.TryBind(left, right.Rows, schema, condition, test, kind, token);
        if (spatial is not null)
        {
            return spatial;
        }

        var columns = SqlPackedJoin.Enabled ? SqlPackedJoin.Columns(right) : null;
        if (keys is not { } names)
        {
            SqlExplain.Field("join", columns is null ? "row" : "packed predicate join");
            return columns is null
                ? Predicate(right.Rows)
                : SqlPackedJoin.Execute(right.Rows, columns, Predicate, resources => new SqlPackedPredicateJoin(resources, left, columns, test, kind), token);
        }

        SqlExplain.Field("join", columns is null ? "row" : "packed key join");
        var comparer = schema.Comparer(shared, names);
        return columns is null
            ? Equal(right.Rows)
            : SqlPackedJoin.Execute(right.Rows, columns, Equal, resources => new SqlPackedKeyJoin(resources, left, columns, (names.Left, names.Right, shared, comparer), kind), token);

        IAsyncEnumerable<Pair> Predicate(IAsyncEnumerable<Row> rows) => SqlPredicateJoin.Execute(left, rows, test, kind, token);

        IAsyncEnumerable<Pair> Equal(IAsyncEnumerable<Row> rows) => KeyJoin(left, rows, names, comparer, kind, token);
    }

    /// <summary>Joins using one or more equality keys.</summary>
    /// <param name="left">Probe rows.</param>
    /// <param name="right">Indexed rows.</param>
    /// <param name="names">Key names and null comparison.</param>
    /// <param name="comparer">Resolved hash and equality policies.</param>
    /// <param name="kind">Join type.</param>
    /// <param name="token">Enumeration cancellation.</param>
    /// <returns>Matched and preserved rows.</returns>
    private static IAsyncEnumerable<Pair> KeyJoin(
        IAsyncEnumerable<object> left,
        IAsyncEnumerable<Row> right,
        (string Left, string Right, bool NullSafe) names,
        SqlJoinKeys comparer,
        string kind,
        CancellationToken token)
    {
        object LeftKey(object row) => comparer.Read(row, names.Left);
        object RightKey(Row row) => comparer.Read(row, names.Right);
        if (kind is "SEMI" or "ANTI")
        {
            var filtered = kind == "SEMI"
                ? left.SemiJoin(right, LeftKey, RightKey, comparer, token)
                : left.AntiJoin(right, LeftKey, RightKey, comparer, token);
            return filtered.Select(static row => new Pair(row, null));
        }

        return SqlIndexedJoin.Execute(left, right, LeftKey, RightKey, kind, comparer, token);
    }

    /// <summary>Recognizes equality joins with directly addressable keys.</summary>
    /// <param name="schema">Bound inputs.</param>
    /// <param name="shared">USING or NATURAL keys.</param>
    /// <param name="condition">Validated ON clause.</param>
    /// <returns>Source keys and null semantics, or null for a general predicate.</returns>
    private static (string Left, string Right, bool NullSafe)? JoinKeys(SqlJoinSchema schema, string[] shared, string condition) =>
        shared.Length == 0 ? schema.Keys(condition) : (shared[0], shared[0], false);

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
}
