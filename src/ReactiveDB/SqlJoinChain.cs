// Copyright (c) 2019-2026 Chris Pulman and contributors. All rights reserved.
// Chris Pulman and contributors licenses this file to you under the MIT license.
// See the LICENSE file in the project root for full license information.

using System.Text.RegularExpressions;

namespace ReactiveDB;

/// <summary>Plans left-associative joins within one query block.</summary>
internal static class SqlJoinChain
{
    /// <summary>Grammar group naming the first relation.</summary>
    private const string TableGroup = "table";

    /// <summary>Join starters and nesting tokens, ignoring the contents of quoted strings.</summary>
    private static readonly Regex Tokens = new(
        @"'(?:[^']|'')*'|[()]|\b(?:(?:NATURAL|ASOF)\s+)?(?:(?:INNER|SEMI|ANTI|CROSS|POSITIONAL|(?:LEFT|RIGHT|FULL)(?:\s+OUTER)?)\s+)?JOIN\b",
        RegexOptions.IgnoreCase | RegexOptions.CultureInvariant | RegexOptions.NonBacktracking);

    /// <summary>Locates multiple top-level joins without allocating on the single-join path.</summary>
    /// <param name="sql">Single query block.</param>
    /// <returns>Offsets for a join chain, otherwise null.</returns>
    internal static List<int>? Locate(string sql)
    {
        var first = sql.IndexOf("JOIN", StringComparison.OrdinalIgnoreCase);
        if (first < 0 || first == sql.LastIndexOf("JOIN", StringComparison.OrdinalIgnoreCase))
        {
            return null;
        }

        first = -1;
        var depth = 0;
        List<int>? joins = null;
        foreach (var token in Tokens.EnumerateMatches(sql))
        {
            var current = sql[token.Index];
            if (current == '(')
            {
                depth++;
            }
            else if (current == ')')
            {
                depth--;
            }
            else if (current != '\'' && depth == 0)
            {
                if (first < 0)
                {
                    first = token.Index;
                }
                else
                {
                    (joins ??= [first]).Add(token.Index);
                }
            }
        }

        return joins;
    }

    /// <summary>Resolves all inputs before exposing the final projection.</summary>
    /// <param name="sql">Complete selection.</param>
    /// <param name="joins">Join offsets.</param>
    /// <param name="bind">Source resolver in the current scope.</param>
    /// <param name="queries">Bound subquery values.</param>
    /// <param name="token">Query cancellation.</param>
    /// <returns>Final projected rows.</returns>
    /// <exception cref="ArgumentException">Reused correlation name.</exception>
    /// <exception cref="FormatException">Invalid intermediate clause.</exception>
    internal static SqlResult Bind(string sql, List<int> joins, Func<Match, SqlResult> bind, SqlSubqueries? queries, CancellationToken token)
    {
        var first = SqlGrammar.Parse(sql[..joins[1]]);
        var all = SqlGrammar.Parse("SELECT * FROM input");
        var source = SqlQuotedNames.Name(Resolve(first, false, all, bind, token), sql, token);
        if (source.Rows is SqlDeferred pendingSource)
        {
            return Resume(pendingSource, first.Groups[TableGroup].Value, sql, joins, bind, queries, token);
        }

        var aliases = new HashSet<string>(StringComparer.OrdinalIgnoreCase) { SqlProjection.Source(first, false) };
        IAsyncEnumerable<object> rows = source.Rows;
        var labels = source.Names;
        SqlJoinSchema? previous = null;
        var index = 0;
        while (true)
        {
            var last = index == joins.Count - 1;
            var end = last ? sql.Length : joins[index + 1];
            var statement = index == 0 ? first : SqlGrammar.Parse(string.Concat(sql.AsSpan(0, joins[0]), sql.AsSpan(joins[index], end - joins[index])));
            Validate(statement, last);

            var right = SqlQuotedNames.Name(Resolve(statement, true, all, bind, token), sql, token);
            if (right.Rows is SqlDeferred pendingRight)
            {
                return Resume(pendingRight, statement.Groups[nameof(right)].Value, sql, joins, bind, queries, token);
            }

            var (pairs, schema) = CatalogQuery.Stage(statement, rows, (labels, previous is null ? source.Origin?.Collations : null, source.Origin), right, previous, queries, token);
            if (last)
            {
                return SqlExtensions.Bind(pairs, statement, schema.Columns, token, schema.Visible, queries);
            }

            rows = pairs.Select(pair => new SqlJoinLink(pair, schema));
            labels = Array.ConvertAll(schema.Visible, static name => name[(name.IndexOf('.') + 1)..]);
            previous = schema;
            index++;
        }

        void Validate(Match statement, bool last)
        {
            SqlNesting.ValidateAliases(statement);
            if (!last && HasTail(statement))
            {
                throw new FormatException("Place filtering, grouping and ordering after all joins.");
            }

            if (!aliases.Add(SqlProjection.Source(statement, true)))
            {
                throw new ArgumentException("Join aliases must be unique.", nameof(sql));
            }
        }

        // Capture the binder only for inputs that need asynchronous schema discovery.
        static SqlResult Resume(SqlDeferred pending, string name, string sql, List<int> joins, Func<Match, SqlResult> bind, SqlSubqueries? queries, CancellationToken token) => pending.Then(resolved =>
        {
            SqlResult Lookup(Match selection) => selection.Groups[TableGroup].Value.Equals(name, StringComparison.OrdinalIgnoreCase) ? resolved : bind(selection);
            return Bind(sql, joins, Lookup, queries, token);
        });
    }

    /// <summary>Resolves an input in its lexical scope or creates a generated series.</summary>
    /// <param name="statement">Selection.</param>
    /// <param name="right">Use right-hand source syntax.</param>
    /// <param name="all">Wildcard selection for a generated source.</param>
    /// <param name="bind">Physical or local resolver.</param>
    /// <param name="token">Query cancellation.</param>
    /// <returns>Relation before joining.</returns>
    internal static SqlResult Resolve(Match statement, bool right, Match all, Func<Match, SqlResult> bind, CancellationToken token)
    {
        using var plan = SqlExplain.Enter(SqlExplainScope.Input);
        var name = statement.Groups[right ? "right" : TableGroup].Value;
        return statement.Groups[right ? "rightArgs" : "args"].Success
            ? SqlSeries.Bind(statement, right, all, token)
            : bind(SqlGrammar.Parse($"SELECT * FROM {name}"));
    }

    /// <summary>Checks for clauses that must follow the final join.</summary>
    /// <param name="statement">Intermediate selection.</param>
    /// <returns>Whether a final clause is present.</returns>
    private static bool HasTail(Match statement) =>
        statement.Groups["sample"].Success || statement.Groups["filter"].Success || statement.Groups["group"].Success || statement.Groups["having"].Success
        || statement.Groups["windows"].Success || statement.Groups["qualify"].Success || statement.Groups["order"].Success
        || statement.Groups["limit"].Success || statement.Groups["offset"].Success || statement.ValueSpan.TrimEnd().EndsWith(";");
}
