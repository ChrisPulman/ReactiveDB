// Copyright (c) 2019-2026 Chris Pulman and contributors. All rights reserved.
// Chris Pulman and contributors licenses this file to you under the MIT license.
// See the LICENSE file in the project root for full license information.

using System.Text.RegularExpressions;

namespace ReactiveDB;

/// <summary>One ordered branch of a merge statement.</summary>
/// <param name="Scope">Both inputs, source alone or target alone.</param>
/// <param name="Condition">Optional branch predicate.</param>
/// <param name="Action">Validated operation and arguments.</param>
internal readonly record struct SqlMergeClause(string Scope, string Condition, GroupCollection Action)
{
    /// <summary>Matched rows.</summary>
    internal const string Both = "both";

    /// <summary>Input with no corresponding target.</summary>
    internal const string Incoming = "incoming";

    /// <summary>Target with no corresponding input.</summary>
    internal const string Stored = "stored";

    /// <summary>Each WHEN clause pairs a condition and an action.</summary>
    private const int Pair = 2;

    /// <summary>Parsing options for statement grammar.</summary>
    private const RegexOptions Options = RegexOptions.CultureInvariant | RegexOptions.IgnoreCase | RegexOptions.NonBacktracking;

    /// <summary>Top-level separators, quoted literals and nested scopes.</summary>
    private static readonly Regex Tokens = new(@"'(?:[^']|'')*'|[()]|\b(?:CASE|END|ON|USING|WHEN|THEN)\b", Options, TimeSpan.FromSeconds(1));

    /// <summary>Branch selection.</summary>
    private static readonly Regex Selector = new(
        @"\A(?:(?<both>MATCHED)|NOT\s+MATCHED(?:\s+BY\s+(?:(?<stored>SOURCE)|TARGET))?)(?:\s+AND\s+(?<predicate>[\s\S]+))?\z",
        Options,
        TimeSpan.FromSeconds(1));

    /// <summary>Supported merge action forms.</summary>
    private static readonly Regex Operation = new(
        @"\A(?:(?<skip>DO\s+NOTHING)|(?<delete>DELETE)|(?<update>UPDATE)(?:\s+SET\s+(?<assign>[\s\S]+)|\s+BY\s+(?<mode>NAME|POSITION))?"
        + @"|(?<insert>INSERT)(?:\s+BY\s+(?<mode>NAME|POSITION)|(?:\s*\((?<names>[^()]*)\))?\s+VALUES\s*\((?<values>[\s\S]+)\)|\s+(?<defaults>DEFAULT\s+VALUES))?)\z",
        Options,
        TimeSpan.FromSeconds(1));

    /// <summary>List of unqualified shared column names.</summary>
    private static readonly Regex SharedKeys = new(@"\A\(\s*\w+(?:\s*,\s*\w+)*\s*\)\z", RegexOptions.NonBacktracking, TimeSpan.FromSeconds(1));

    /// <summary>Expands a shared key list into qualified comparisons.</summary>
    /// <param name="text">Parenthesized names.</param>
    /// <param name="target">Destination alias.</param>
    /// <param name="source">Source alias.</param>
    /// <returns>Conjunction of equality tests.</returns>
    /// <exception cref="FormatException">Invalid shared key list.</exception>
    internal static string Shared(string text, string target, string source)
    {
        if (!SharedKeys.IsMatch(text))
        {
            throw new FormatException("Expected a parenthesized list of shared merge columns.");
        }

        var fields = SqlGrammar.Split(text[1..^1]);
        return string.Join(" AND ", Array.ConvertAll(fields, field => $"{target}.{field} = {source}.{field}"));
    }

    /// <summary>Separates the relation, match expression and ordered branches.</summary>
    /// <param name="body">Text following the first USING.</param>
    /// <returns>Relation, condition and clauses.</returns>
    /// <exception cref="FormatException">Invalid merge syntax.</exception>
    internal static (string Source, string Condition, bool Shared, List<SqlMergeClause> Clauses) Parse(string body)
    {
        var parts = Parts(body);
        if (parts.Count < Pair + Pair || parts.Count % Pair != 0 || parts[1].Text.Length == 0 || parts[1].Word is not ("ON" or "USING"))
        {
            throw new FormatException("Expected a merge source, condition and at least one WHEN clause.");
        }

        return (parts[0].Text, parts[1].Text, parts[1].Word == "USING", Branches(parts));
    }

    /// <summary>Validates alternating selectors and actions.</summary>
    /// <param name="parts">Top-level tokens.</param>
    /// <returns>Ordered merge branches.</returns>
    /// <exception cref="FormatException">Malformed selector or action.</exception>
    private static List<SqlMergeClause> Branches(List<(string Word, string Text)> parts)
    {
        var clauses = new List<SqlMergeClause>(parts.Count / Pair);
        var complete = new HashSet<string>(StringComparer.Ordinal);
        for (var index = Pair; index < parts.Count; index += Pair)
        {
            var when = parts[index];
            var then = parts[index + 1];
            var selector = Selector.Match(when.Text);
            var action = Operation.Match(then.Text);
            if (when.Word != "WHEN" || then.Word != "THEN" || !selector.Success || !action.Success)
            {
                throw new FormatException("Expected WHEN [NOT] MATCHED THEN followed by a merge action.");
            }

            var clause = Validate(selector.Groups, action.Groups);
            if (complete.Contains(clause.Scope))
            {
                throw new FormatException("The preceding unconditional merge branch already handles these rows.");
            }

            if (clause.Condition.Length == 0)
            {
                _ = complete.Add(clause.Scope);
            }

            clauses.Add(clause);
        }

        return clauses;
    }

    /// <summary>Skips subqueries, literals and CASE branches.</summary>
    /// <param name="body">Merge body.</param>
    /// <returns>Clause names and contents.</returns>
    private static List<(string Word, string Text)> Parts(string body)
    {
        var parts = new List<(string, string)>();
        var word = string.Empty;
        var offset = 0;
        var depth = 0;
        foreach (var token in Tokens.EnumerateMatches(body))
        {
            var symbol = char.ToUpperInvariant(body[token.Index]);
            if (symbol is '(' or 'C')
            {
                depth++;
            }
            else if (symbol is ')' or 'E')
            {
                depth--;
            }
            else if (symbol != '\'' && depth == 0)
            {
                parts.Add((word, body[offset..token.Index].Trim()));
                word = body.Substring(token.Index, token.Length).ToUpperInvariant();
                offset = token.Index + token.Length;
            }
        }

        parts.Add((word, body[offset..].Trim()));
        return parts;
    }

    /// <summary>Checks that each action has the required inputs.</summary>
    /// <param name="selector">Branch category.</param>
    /// <param name="action">Action captures.</param>
    /// <returns>Executable clause.</returns>
    /// <exception cref="FormatException">The action cannot operate on this branch.</exception>
    private static SqlMergeClause Validate(GroupCollection selector, GroupCollection action)
    {
        var unmatched = selector[Stored].Success ? Stored : Incoming;
        var scope = selector[Both].Success ? Both : unmatched;
        if (!action["skip"].Success && (scope == Incoming) != action["insert"].Success)
        {
            throw new FormatException("Only unmatched source rows support INSERT. UPDATE and DELETE require a target row.");
        }

        if (scope == Stored && action["update"].Success && !action["assign"].Success)
        {
            throw new FormatException("An update without a matching source requires explicit assignments.");
        }

        return new(scope, selector["predicate"].Value, action);
    }
}
