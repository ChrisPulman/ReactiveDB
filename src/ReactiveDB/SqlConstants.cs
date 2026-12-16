// Copyright (c) 2019-2026 Chris Pulman and contributors. All rights reserved.
// Chris Pulman and contributors licenses this file to you under the MIT license.
// See the LICENSE file in the project root for full license information.

using System.Globalization;
using System.Text.RegularExpressions;

namespace ReactiveDB;

/// <summary>Parses table value constructors and standalone literal projections.</summary>
internal ref struct SqlConstants
{
    /// <summary>One input row for projections without a FROM clause.</summary>
    private static readonly int[] Singleton = [0];

    /// <summary>Recognizes one literal without consuming delimiters inside a quoted string.</summary>
    private static readonly Regex Literal = new(
        @"\A(?:'(?:[^']|'')*'|[+-]?\d+(?:\.\d+)?|(?:NULL|TRUE|FALSE)\b)",
        RegexOptions.IgnoreCase | RegexOptions.CultureInvariant | RegexOptions.NonBacktracking,
        TimeSpan.FromSeconds(1));

    /// <summary>Reads one unquoted word.</summary>
    private static readonly Regex Word = new(
        @"\A\w+",
        RegexOptions.CultureInvariant | RegexOptions.NonBacktracking,
        TimeSpan.FromSeconds(1));

    /// <summary>Locates unquoted clauses following a standalone projection.</summary>
    private static readonly Regex Clauses = new(
        @"'(?:[^']|'')*'|[()]|\b(?:FROM|WHERE|ORDER\s+BY|LIMIT|OFFSET)\b",
        RegexOptions.IgnoreCase | RegexOptions.CultureInvariant | RegexOptions.NonBacktracking,
        TimeSpan.FromSeconds(1));

    /// <summary>Unconsumed input starting at the next token.</summary>
    private ReadOnlySpan<char> _rest;

    /// <summary>Parses and validates row widths before creating an asynchronous source.</summary>
    /// <param name="sql">Statement or set operand.</param>
    /// <param name="queries">Bound subquery values.</param>
    /// <param name="cancellationToken">Scan cancellation.</param>
    /// <returns>Bound constant rows.</returns>
    /// <exception cref="FormatException">Malformed SQL.</exception>
    internal static SqlResult Parse(string sql, SqlSubqueries? queries, CancellationToken cancellationToken)
    {
        var parser = new SqlConstants { _rest = sql.AsSpan().TrimStart() };
        var verb = parser.Read(Word);
        if (verb.Equals("SELECT", StringComparison.OrdinalIgnoreCase))
        {
            var projection = parser._rest.TrimEnd();
            if (projection.EndsWith(';'))
            {
                projection = projection[..^1];
            }

            var statement = Standalone(projection);
            return SqlExtensions.Bind(Singleton.ToAsyncEnumerable(), statement, new Dictionary<string, Func<int, object?>>(), cancellationToken, queries: queries);
        }

        if (!verb.Equals("VALUES", StringComparison.OrdinalIgnoreCase))
        {
            throw new FormatException("Expected SELECT or VALUES.");
        }

        var rows = new List<object?[]>();
        var columns = new Dictionary<string, Func<object?[], object?>>(StringComparer.OrdinalIgnoreCase);
        do
        {
            var row = parser.ReadRow(columns);
            if (row.Length != columns.Count)
            {
                throw new FormatException("VALUES rows must have equal widths.");
            }

            rows.Add(row);
        }
        while (parser.Take(','));

        var query = SqlGrammar.Parse($"SELECT * FROM constants {parser._rest}");
        return SqlExtensions.Bind(rows.ToAsyncEnumerable(), query, columns, cancellationToken);
    }

    /// <summary>Converts a recognized literal using invariant SQL syntax.</summary>
    /// <param name="token">Literal spelling.</param>
    /// <returns>Typed scalar value.</returns>
    internal static object? ConvertLiteral(ReadOnlySpan<char> token)
    {
        if (token[0] == '\'')
        {
            return token[1..^1].ToString().Replace("''", "'", StringComparison.Ordinal);
        }

        if (token.Equals("NULL", StringComparison.OrdinalIgnoreCase))
        {
            return null;
        }

        if (bool.TryParse(token, out var boolean))
        {
            return boolean;
        }

        if (int.TryParse(token, NumberStyles.Integer, CultureInfo.InvariantCulture, out var integer))
        {
            return integer;
        }

        return long.TryParse(token, NumberStyles.Integer, CultureInfo.InvariantCulture, out var wide)
            ? (object)wide
            : decimal.Parse(token, NumberStyles.AllowLeadingSign | NumberStyles.AllowDecimalPoint, CultureInfo.InvariantCulture);
    }

    /// <summary>Places a one-row input before optional result modifiers.</summary>
    /// <param name="body">Projection and trailing clauses.</param>
    /// <returns>Parsed query over one row.</returns>
    /// <exception cref="FormatException">Malformed source clause.</exception>
    private static Match Standalone(ReadOnlySpan<char> body)
    {
        var depth = 0;
        foreach (var match in Clauses.EnumerateMatches(body))
        {
            var symbol = body[match.Index];
            if (symbol == '(')
            {
                depth++;
                continue;
            }

            if (symbol == ')')
            {
                depth--;
                continue;
            }

            if (depth != 0 || symbol == '\'')
            {
                continue;
            }

            if (char.ToUpperInvariant(body[match.Index]) == 'F')
            {
                if (SqlGrammar.IsDistinctPrefix(body[..match.Index]))
                {
                    continue;
                }

                throw new FormatException("Invalid FROM clause.");
            }

            return SqlGrammar.Parse($"SELECT {body[..match.Index]} FROM constants {body[match.Index..]}");
        }

        return SqlGrammar.Parse($"SELECT {body} FROM constants");
    }

    /// <summary>Reads a single row and declares the first row's columns.</summary>
    /// <param name="columns">Column selectors.</param>
    /// <returns>Parsed fields.</returns>
    /// <exception cref="FormatException">Malformed row or duplicate column name.</exception>
    private object?[] ReadRow(Dictionary<string, Func<object?[], object?>> columns)
    {
        if (!Take('('))
        {
            throw new FormatException("Expected an opening parenthesis.");
        }

        var declare = columns.Count == 0;
        var fields = new List<object?>();
        do
        {
            var token = Read(Literal);
            if (declare)
            {
                var index = fields.Count;
                var name = $"col{index}";
                columns.Add(name, row => row[index]);
            }

            fields.Add(ConvertLiteral(token));
        }
        while (Take(','));

        if (!Take(')'))
        {
            throw new FormatException("Expected a closing parenthesis.");
        }

        return fields.ToArray();
    }

    /// <summary>Consumes one required lexical element.</summary>
    /// <param name="pattern">Expected pattern.</param>
    /// <returns>Matched text.</returns>
    /// <exception cref="FormatException">Unexpected token.</exception>
    private ReadOnlySpan<char> Read(Regex pattern)
    {
        var matches = pattern.EnumerateMatches(_rest);
        if (!matches.MoveNext())
        {
            throw new FormatException("Expected an identifier or literal.");
        }

        var token = _rest[..matches.Current.Length];
        _rest = _rest[token.Length..].TrimStart();
        return token;
    }

    /// <summary>Consumes a delimiter when present.</summary>
    /// <param name="delimiter">Delimiter.</param>
    /// <returns>Whether the input advanced.</returns>
    private bool Take(char delimiter)
    {
        if (!_rest.StartsWith(delimiter))
        {
            return false;
        }

        _rest = _rest[1..].TrimStart();
        return true;
    }
}
