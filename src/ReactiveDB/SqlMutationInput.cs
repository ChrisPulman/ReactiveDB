// Copyright (c) 2019-2026 Chris Pulman and contributors. All rights reserved.
// Chris Pulman and contributors licenses this file to you under the MIT license.
// See the LICENSE file in the project root for full license information.

using System.Text.RegularExpressions;

namespace ReactiveDB;

/// <summary>Separates top-level write clauses without consuming nested queries or quoted text.</summary>
/// <param name="Assignments">Update expressions, empty for deletes.</param>
/// <param name="Source">Optional joined relation.</param>
/// <param name="Condition">Target selection predicate.</param>
internal readonly record struct SqlMutationInput(string Assignments, string Source, string Condition)
{
    /// <summary>Keywords and nesting delimiters outside string literals.</summary>
    private static readonly Regex Clauses = new(
        @"'(?:[^']|'')*'|[()]|\b(?:FROM|WHERE)\b",
        RegexOptions.IgnoreCase | RegexOptions.CultureInvariant | RegexOptions.NonBacktracking);

    /// <summary>One table, table function or derived input with a correlation name.</summary>
    private static readonly Regex Relation = new(
        @"\A(?<name>(?:information_schema\.)?\w+)(?:\s*\([-+,\s\d]*\))?(?:\s+(?<explicit>AS\s+)?(?<alias>\w+)(?:\s*\(\s*\w+(?:\s*,\s*\w+)*\s*\))?)?\z",
        RegexOptions.IgnoreCase | RegexOptions.CultureInvariant | RegexOptions.NonBacktracking);

    /// <summary>Locates the outer WHERE and the optional UPDATE source.</summary>
    /// <param name="groups">Parsed write.</param>
    /// <returns>Top-level clause contents.</returns>
    internal static SqlMutationInput Parse(GroupCollection groups)
    {
        var update = groups["set"].Success;
        var body = groups[update ? "set" : "using"].Value;
        return body.Length == 0 ? new(string.Empty, string.Empty, groups["filter"].Value) : Locate(body, update);
    }

    /// <summary>Captures the source using the same staged catalog as the destination.</summary>
    /// <param name="context">Current transaction.</param>
    /// <param name="token">Statement cancellation.</param>
    /// <returns>Source alias and rows.</returns>
    /// <exception cref="FormatException">Unsupported input shape.</exception>
    internal (string Alias, SqlResult Input) Bind(SqlWriteContext context, CancellationToken token)
    {
        var shape = Source.StartsWith('(') ? $"derived{Source[(SqlNesting.Close(Source, 1) + 1)..]}" : Source;
        var relation = Relation.Match(shape);
        if (!relation.Success)
        {
            throw new FormatException("Expected one named or derived source.");
        }

        SqlNesting.ValidateAliases(relation);
        var alias = relation.Groups["alias"];
        if (Condition.Length == 0)
        {
            SqlCommand.ValidateSourceAlias(alias, relation.Groups["explicit"]);
        }

        var name = relation.Groups["name"].Value;
        var local = Source.Contains('(') ? null : context.Scope?.Local(name);
        return (alias.Success ? alias.Value : name[(name.LastIndexOf('.') + 1)..], local ?? context.BindSql($"SELECT * FROM {Source}", token));
    }

    /// <summary>Finds outer clauses in a nonempty mutation body.</summary>
    /// <param name="body">Remaining statement.</param>
    /// <param name="update">Whether this is an update.</param>
    /// <returns>Parsed clauses.</returns>
    private static SqlMutationInput Locate(string body, bool update)
    {
        var depth = 0;
        var from = -1;
        var condition = string.Empty;
        foreach (var part in Clauses.EnumerateMatches(body))
        {
            var symbol = char.ToUpperInvariant(body[part.Index]);
            if (symbol == '(')
            {
                depth++;
            }
            else if (symbol == ')')
            {
                depth--;
            }
            else if (depth == 0 && symbol == 'W')
            {
                condition = Required(body[(part.Index + part.Length)..]);
                body = body[..part.Index];
                break;
            }
            else if (depth == 0 && symbol == 'F' && !SqlGrammar.IsDistinctPrefix(body.AsSpan(0, part.Index)))
            {
                from = part.Index;
            }
        }

        return Split(body, update, from, condition);
    }

    /// <summary>Validates required clauses before any mutation.</summary>
    /// <param name="text">Clause contents.</param>
    /// <returns>Trimmed nonempty text.</returns>
    /// <exception cref="FormatException">A required expression is absent.</exception>
    private static string Required(string text) => string.IsNullOrWhiteSpace(text) ? throw new FormatException("Missing mutation clause.") : text.Trim();

    /// <summary>Separates the assignments from the optional source.</summary>
    /// <param name="body">Clause preceding WHERE.</param>
    /// <param name="update">Whether this is an UPDATE.</param>
    /// <param name="from">Top-level FROM offset.</param>
    /// <param name="condition">Outer predicate.</param>
    /// <returns>Validated statement parts.</returns>
    private static SqlMutationInput Split(string body, bool update, int from, string condition)
    {
        if (!update)
        {
            return new(string.Empty, Required(body), condition);
        }

        return from < 0
            ? new(Required(body), string.Empty, condition)
            : new(Required(body[..from]), Required(body[(from + "FROM".Length)..]), condition);
    }
}
