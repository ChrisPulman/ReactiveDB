// Copyright (c) 2019-2026 Chris Pulman and contributors. All rights reserved.
// Chris Pulman and contributors licenses this file to you under the MIT license.
// See the LICENSE file in the project root for full license information.

using System.Text.RegularExpressions;
using Row = System.Collections.Generic.IReadOnlyDictionary<string, object?>;

namespace ReactiveDB;

/// <summary>Separates set expressions at top-level operators, preserving quoted text and nested clauses.</summary>
internal static class SqlCompound
{
    /// <summary>Skips the compound parser for a single SELECT.</summary>
    private static readonly Regex Compound = new(
        @"\A\s*\(|\b(?:UNION|INTERSECT|EXCEPT)\b",
        RegexOptions.IgnoreCase | RegexOptions.CultureInvariant | RegexOptions.NonBacktracking,
        TimeSpan.FromSeconds(1));

    /// <summary>Quoted strings, grouping, set operators and query modifiers.</summary>
    private static readonly Regex Tokens = new(
        """(?:"(?:[^"]|"")*")|'(?:[^']|'')*'|[();]|\b(?:UNION(?:\s+ALL)?(?:\s+BY\s+NAME)?|(?:INTERSECT|EXCEPT)(?:\s+ALL)?|ORDER\s+BY|LIMIT|OFFSET)\b""",
        RegexOptions.IgnoreCase | RegexOptions.CultureInvariant | RegexOptions.NonBacktracking,
        TimeSpan.FromSeconds(1));

    /// <summary>Resolves a simple SELECT or a compound statement.</summary>
    /// <param name="sql">SQL text.</param>
    /// <param name="bind">Leaf query binder.</param>
    /// <param name="cancellationToken">Scan cancellation.</param>
    /// <param name="queries">Bound subquery values.</param>
    /// <returns>Executable query.</returns>
    internal static SqlResult Execute(string sql, Func<Match, SqlResult> bind, CancellationToken cancellationToken, SqlSubqueries? queries = null)
    {
        ArgumentNullException.ThrowIfNull(sql);
        if (!Compound.IsMatch(sql))
        {
            return Leaf(sql, bind, cancellationToken, queries);
        }

        var text = sql.Trim();
        return Parse(text.EndsWith(';') ? text[..^1].TrimEnd() : text, bind, 0, cancellationToken, queries);
    }

    /// <summary>Finds the expression root and first outer modifier.</summary>
    /// <param name="text">SQL expression.</param>
    /// <param name="before">Exclude operators following the first recursive reference when locating the seed.</param>
    /// <returns>Operator position, width and start of modifiers.</returns>
    /// <exception cref="FormatException">Invalid modifier order or unmatched parentheses.</exception>
    internal static (int Start, int Length, int Tail) Locate(string text, int before = int.MaxValue)
    {
        var depth = 0;
        var start = -1;
        var length = 0;
        var tail = text.Length;
        var intersection = true;
        foreach (var match in Tokens.EnumerateMatches(text))
        {
            var initial = char.ToUpperInvariant(text[match.Index]);
            if (Skip(initial, ref depth) || StarException(initial, text, match.Index))
            {
                continue;
            }

            if (initial is 'O' or 'L')
            {
                tail = Math.Min(tail, match.Index);
                continue;
            }

            if (tail != text.Length)
            {
                throw new FormatException("Parenthesize ordered or paged set operands.");
            }

            if (match.Index >= before || LowerPriority(initial, intersection))
            {
                continue;
            }

            start = match.Index;
            length = match.Length;
            intersection = initial == 'I';
        }

        return depth == 0 ? (start, length, tail) : throw new FormatException("Unclosed parenthesis.");

        static bool LowerPriority(char initial, bool intersection) => initial == 'I' && !intersection;
    }

    /// <summary>Distinguishes a wildcard exclusion from set subtraction.</summary>
    /// <param name="initial">Token initial.</param>
    /// <param name="text">Query text.</param>
    /// <param name="position">Operator position.</param>
    /// <returns>Whether the token modifies a star.</returns>
    private static bool StarException(char initial, string text, int position) =>
        initial == 'E' && text.AsSpan(0, position).TrimEnd().EndsWith("*");

    /// <summary>Binds the rightmost operator of lowest precedence, then applies outer modifiers.</summary>
    /// <param name="text">Trimmed expression.</param>
    /// <param name="bind">Leaf binder.</param>
    /// <param name="depth">Current expression depth.</param>
    /// <param name="cancellationToken">Scan cancellation.</param>
    /// <param name="queries">Bound subquery values.</param>
    /// <returns>Bound result.</returns>
    /// <exception cref="FormatException">Invalid set operation or excessive nesting.</exception>
    private static SqlResult Parse(string text, Func<Match, SqlResult> bind, int depth, CancellationToken cancellationToken, SqlSubqueries? queries = null)
    {
        const int maximumDepth = 128;
        if (depth >= maximumDepth)
        {
            throw new FormatException("Set expression is too deep.");
        }

        var (start, length, tail) = Locate(text);
        if (start < 0 && !text.StartsWith('('))
        {
            return Leaf(text, bind, cancellationToken, queries);
        }

        var body = text[..tail].TrimEnd();
        SqlResult result;
        if (start < 0)
        {
            if (!body.EndsWith(')'))
            {
                throw new FormatException("Expected a parenthesized query.");
            }

            result = Parse(body[1..^1].Trim(), bind, depth + 1, cancellationToken, queries);
        }
        else
        {
            var left = Parse(body[..start].TrimEnd(), bind, depth + 1, cancellationToken, queries);
            var right = Parse(body[(start + length)..].TrimStart(), bind, depth + 1, cancellationToken, queries);
            result = SqlSet.Combine(left, right, text[start..(start + length)], cancellationToken);
        }

        if (tail == text.Length)
        {
            return result;
        }

        var columns = new Dictionary<string, Func<Row, object?>>(StringComparer.OrdinalIgnoreCase);
        for (var index = 0; index < result.Names.Length; index++)
        {
            var name = result.Names[index];
            columns.Add(name, SqlCollatedReader<Row>.Attach(row => row[name], result.Origin?.Collations?[index]));
        }

        return SqlExtensions.Bind(result.Rows, SqlGrammar.Parse($"SELECT * FROM combined {text[tail..]}"), columns, cancellationToken, queries: queries) with { Origin = result.Origin };
    }

    /// <summary>Normalizes TABLE and source-first operands to ordinary projections.</summary>
    /// <param name="sql">Query operand.</param>
    /// <returns>Selection or unchanged operand.</returns>
    private static string ExpandTable(string sql)
    {
        const string keyword = "TABLE";
        var text = sql.AsSpan().TrimStart();
        if (text.StartsWith("FROM", StringComparison.OrdinalIgnoreCase))
        {
            return SqlFromFirst.Expand(text);
        }

        return text.StartsWith(keyword, StringComparison.OrdinalIgnoreCase) && text.Length > keyword.Length && char.IsWhiteSpace(text[keyword.Length])
            ? $"SELECT * FROM {text[keyword.Length..]}"
            : sql;
    }

    /// <summary>Skips the table grammar for expressions without a source clause.</summary>
    /// <param name="sql">Operand text.</param>
    /// <returns>The table match or an empty match.</returns>
    private static Match MatchTable(string sql) =>
        sql.Contains("FROM", StringComparison.OrdinalIgnoreCase) ? SqlGrammar.Statement.Match(sql) : Match.Empty;

    /// <summary>Resolves physical sources, generated relations and literal operands.</summary>
    /// <param name="sql">Operand text.</param>
    /// <param name="bind">Physical source binder.</param>
    /// <param name="cancellationToken">Scan cancellation.</param>
    /// <param name="queries">Bound subquery values.</param>
    /// <returns>Bound query operand.</returns>
    private static SqlResult Leaf(string sql, Func<Match, SqlResult> bind, CancellationToken cancellationToken, SqlSubqueries? queries = null)
    {
        sql = ExpandTable(sql);

        if (SqlJsonTable.Bind(sql, queries, cancellationToken) is { } json)
        {
            return json;
        }

        if (SqlJoinChain.Locate(sql) is { } joins)
        {
            return SqlJoinChain.Bind(sql, joins, bind, queries, cancellationToken);
        }

        var statement = MatchTable(sql);
        if (!statement.Success || SqlGrammar.IsDistinctPrefix(statement.Groups["select"].ValueSpan))
        {
            return SqlConstants.Parse(sql, queries, cancellationToken);
        }

        SqlNesting.ValidateAliases(statement);
        var left = statement.Groups["args"].Success;
        var rightGenerated = statement.Groups["rightArgs"].Success;
        if (!left && !rightGenerated)
        {
            return bind(statement);
        }

        if (!statement.Groups["right"].Success)
        {
            return SqlHistogramTable.Source(statement, bind, queries, cancellationToken);
        }

        var all = SqlGrammar.Parse("SELECT * FROM input");
        var first = left ? SqlSeries.Bind(statement, false, all, cancellationToken) : bind(SqlGrammar.Parse($"SELECT * FROM {statement.Groups["table"].Value}"));
        var second = rightGenerated ? SqlSeries.Bind(statement, true, all, cancellationToken) : bind(SqlGrammar.Parse($"SELECT * FROM {statement.Groups["right"].Value}"));
        return CatalogQuery.BindJoin(statement, first, second, cancellationToken, queries);
    }

    /// <summary>Skips literals and nested tokens while checking the nesting level.</summary>
    /// <param name="initial">First character of the token.</param>
    /// <param name="depth">Current parenthesis depth.</param>
    /// <returns>Whether the token is outside the current operator list.</returns>
    /// <exception cref="FormatException">Unexpected closing parenthesis.</exception>
    private static bool Skip(char initial, ref int depth)
    {
        if (initial == ';')
        {
            throw new FormatException("Unexpected statement separator in a set expression.");
        }

        if (initial == '(')
        {
            depth++;
            return true;
        }

        if (initial == ')')
        {
            depth--;
            return depth >= 0 ? true : throw new FormatException("Unexpected closing parenthesis.");
        }

        return initial is '\'' or '\"' || depth != 0;
    }
}
