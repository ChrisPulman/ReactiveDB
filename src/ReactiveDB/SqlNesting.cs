// Copyright (c) 2019-2026 Chris Pulman and contributors. All rights reserved.
// Chris Pulman and contributors licenses this file to you under the MIT license.
// See the LICENSE file in the project root for full license information.

using System.Collections.Frozen;
using System.Text.RegularExpressions;

namespace ReactiveDB;

/// <summary>Locates nested SQL input sources without interpreting parentheses or keywords in literals.</summary>
internal static class SqlNesting
{
    /// <summary>Detects a local name scope or a subquery source.</summary>
    internal static readonly Regex Nested = new(
        @"\A\s*(?:WITH|SUMMARIZE)\b|\b(?:UNPIVOT|PIVOT(?:_WIDER)?)\b|\b(?:FROM|JOIN)\s*\(|\(\s*(?:SELECT|VALUES|WITH|FROM)\b",
        RegexOptions.CultureInvariant | RegexOptions.IgnoreCase | RegexOptions.NonBacktracking,
        TimeSpan.FromSeconds(1));

    /// <summary>Optional relation alias without a column list.</summary>
    internal static readonly Regex SimpleAlias = new(
        @"\A(?:\s+(?:AS\s+)?\w+)?\z",
        RegexOptions.CultureInvariant | RegexOptions.IgnoreCase | RegexOptions.NonBacktracking,
        TimeSpan.FromSeconds(1));

    /// <summary>Identifies the recursive modifier after WITH.</summary>
    internal static readonly Regex Recursive = new(
        @"\A\s*RECURSIVE\b",
        RegexOptions.CultureInvariant | RegexOptions.IgnoreCase | RegexOptions.NonBacktracking,
        TimeSpan.FromSeconds(1));

    /// <summary>CTE name, optional column names, materialization mode and opening parenthesis.</summary>
    internal static readonly Regex Header = new(
        @"\A\s*(?<name>\w+)(?:\s*\((?<names>\s*\w+(?:\s*,\s*\w+)*\s*)\))?"
        + @"(?:\s+USING\s+KEY\s*\((?<keys>(?:[^()]|\([^()]*\))+)\))?\s+AS\s*(?:(?<mode>(?:NOT\s+)?MATERIALIZED)\s*)?\(",
        RegexOptions.CultureInvariant | RegexOptions.IgnoreCase | RegexOptions.NonBacktracking,
        TimeSpan.FromSeconds(1));

    /// <summary>Finds relation references outside string literals.</summary>
    private static readonly Regex References = new(
        @"'(?:[^']|'')*'|\b(?:FROM|JOIN|TABLE)\s+(?:recurring\.)?(?<source>\w+)",
        RegexOptions.CultureInvariant | RegexOptions.IgnoreCase | RegexOptions.NonBacktracking,
        TimeSpan.FromSeconds(1));

    /// <summary>Clause starters that cannot serve as implicit table aliases.</summary>
    private static readonly FrozenSet<string> Clauses = new[]
    {
        "SELECT", "WHERE", "ORDER", "GROUP", "HAVING", "WINDOW", "QUALIFY", "ON", "TABLESAMPLE", "CROSS", "NATURAL", "OUTER", "LIMIT", "OFFSET", "JOIN", "USING",
        "INNER", "LEFT", "RIGHT", "FULL", "SEMI", "ANTI", "ASOF", "POSITIONAL", "RETURNING", "UNION", "INTERSECT", "EXCEPT", "AS",
    }.ToFrozenSet(StringComparer.OrdinalIgnoreCase);

    /// <summary>Skips literals while locating a derived table source.</summary>
    private static readonly Regex Source = new(
        @"'(?:[^']|'')*'|(?:(?:\bFROM|\bJOIN)(?:\s+LATERAL)?|,\s*LATERAL)\s*\(",
        RegexOptions.CultureInvariant | RegexOptions.IgnoreCase | RegexOptions.NonBacktracking,
        TimeSpan.FromSeconds(1));

    /// <summary>Identifies the active top-level clause before an ambiguous comma.</summary>
    private static readonly Regex ClausesAndGroups = new(
        """'(?:[^']|'')*'|"(?:[^"]|"")*"|[()]|\b(?:SELECT|FROM|WHERE|GROUP|HAVING|WINDOW|QUALIFY|ORDER|LIMIT|OFFSET|UNION|EXCEPT|INTERSECT)\b""",
        RegexOptions.CultureInvariant | RegexOptions.IgnoreCase | RegexOptions.NonBacktracking,
        TimeSpan.FromSeconds(1));

    /// <summary>Parentheses outside quoted text.</summary>
    private static readonly Regex Delimiters = new(
        """'(?:[^']|'')*'|"(?:[^"]|"")*"|[()]""",
        RegexOptions.CultureInvariant | RegexOptions.NonBacktracking,
        TimeSpan.FromSeconds(1));

    /// <summary>Optional table alias.</summary>
    private static readonly Regex Alias = new(
        """\A\s+(?:(?<explicit>AS)\s+)?(?:"(?<name>\w+)"|(?<name>\w+))(?:\s*\((?<aliases>\s*(?:\w+|"(?:[^"]|"")+")(?:\s*,\s*(?:\w+|"(?:[^"]|"")+"))*\s*)\))?""",
        RegexOptions.IgnoreCase | RegexOptions.CultureInvariant | RegexOptions.NonBacktracking,
        TimeSpan.FromSeconds(1));

    /// <summary>Checks whether a definition reads from its own name.</summary>
    /// <param name="text">Definition body.</param>
    /// <param name="name">Local name.</param>
    /// <returns>Whether the definition has a recursive input.</returns>
    internal static bool Reads(string text, string name) => FirstRead(text, name) < text.Length;

    /// <summary>Locates the first source read outside quoted literals.</summary>
    /// <param name="text">Definition body.</param>
    /// <param name="name">Recursive relation name.</param>
    /// <returns>Offset of the first reference or the length if absent.</returns>
    internal static int FirstRead(string text, string name)
    {
        var matches = References.Matches(text);
        for (var index = 0; index < matches.Count; index++)
        {
            if (matches[index].Groups["source"].ValueSpan.Equals(name, StringComparison.OrdinalIgnoreCase))
            {
                return matches[index].Index;
            }
        }

        return text.Length;
    }

    /// <summary>Scans references for recursive dependency analysis.</summary>
    /// <param name="text">Local query body.</param>
    /// <returns>Source and literal matches.</returns>
    [System.Runtime.CompilerServices.MethodImpl(System.Runtime.CompilerServices.MethodImplOptions.AggressiveInlining)]
    internal static MatchCollection Sources(string text) => References.Matches(text);

    /// <summary>Rejects incomplete clauses parsed as correlation names.</summary>
    /// <param name="statement">Parsed statement.</param>
    /// <exception cref="FormatException">Reserved clause in the alias position.</exception>
    internal static void ValidateAliases(Match statement)
    {
        if (Clauses.Contains(statement.Groups["alias"].Value) || Clauses.Contains(statement.Groups["rightAlias"].Value))
        {
            throw new FormatException("Expected an alias distinct from SQL clause keywords.");
        }
    }

    /// <summary>Distinguishes an implicit comma join from a scalar subquery in an expression list.</summary>
    /// <param name="text">Query block.</param>
    /// <returns>Opening delimiter, source introducer, join flag and optional scalar expression.</returns>
    internal static (int Open, int Start, bool Join, Match? Expression) NextInput(string text)
    {
        var source = FindSource(text, out var start, out var join);
        var expression = SqlSubqueries.Find(text, source);
        if (expression is null)
        {
            return (source, start, join, null);
        }

        var open = expression.Groups["open"].Index;
        var prefix = text.AsSpan(0, open).TrimEnd();
        return prefix.EndsWith(",") && InSourceList(prefix)
            ? (open, prefix.Length - 1, true, null)
            : (open, start, false, expression);
    }

    /// <summary>Finds the closing parenthesis of a nested query.</summary>
    /// <param name="text">Input SQL.</param>
    /// <param name="start">First character after the opening parenthesis.</param>
    /// <returns>Index of the closing parenthesis.</returns>
    /// <exception cref="FormatException">Missing closing parenthesis.</exception>
    internal static int Close(ReadOnlySpan<char> text, int start)
    {
        var level = 1;
        foreach (var match in Delimiters.EnumerateMatches(text[start..]))
        {
            var index = start + match.Index;
            switch (text[index])
            {
                case '(':
                {
                    level++;
                    break;
                }

                case ')':
                {
                    level--;
                    if (level == 0)
                    {
                        return index;
                    }

                    break;
                }
            }
        }

        throw new FormatException("Missing closing parenthesis in nested query.");
    }

    /// <summary>Skips a derived table alias while retaining following clauses.</summary>
    /// <param name="suffix">Remaining SQL after the closing parenthesis.</param>
    /// <param name="columns">Declared output column names.</param>
    /// <returns>Unconsumed text.</returns>
    [System.Runtime.CompilerServices.MethodImpl(System.Runtime.CompilerServices.MethodImplOptions.AggressiveInlining)]
    internal static string SkipAlias(string suffix, out string columns) => SkipAlias(suffix, out columns, out _);

    /// <summary>Extracts the optional derived table alias and column list.</summary>
    /// <param name="suffix">Input after the source.</param>
    /// <param name="columns">Column aliases.</param>
    /// <param name="relation">The leaf alias used to qualify column references.</param>
    /// <returns>Normalized alias and remaining clauses.</returns>
    internal static string SkipAlias(string suffix, out string columns, out string relation)
    {
        relation = string.Empty;
        var alias = Alias.Match(suffix);
        columns = alias.Groups["aliases"].Value;
        if (!alias.Success)
        {
            return suffix;
        }

        var name = alias.Groups["name"].Value;
        if (!alias.Groups["explicit"].Success && Clauses.Contains(name))
        {
            return suffix;
        }

        relation = name;
        return $" AS {name}{suffix[alias.Length..]}";
    }

    /// <summary>Maps quoted references to a derived alias without rewriting literals or projection labels.</summary>
    /// <param name="text">Query with the derived input bound.</param>
    /// <param name="alias">Accepted word alias, or empty if omitted.</param>
    /// <returns>Text with matching quoted qualifiers normalized.</returns>
    internal static string NormalizeQualifier(string text, string alias)
    {
        const int delimiters = 2;
        if (alias.Length == 0 || !text.Contains('"'))
        {
            return text;
        }

        var tokens = SqlTokens.Tokenize(text);
        var edits = new List<SqlEdit>();
        for (var i = 0; i < tokens.Count - 1; i++)
        {
            var token = tokens[i];
            if (token.Kind == SqlTokenKind.Quoted && tokens[i + 1].Kind == SqlTokenKind.Dot
                && text.AsSpan(token.Start + 1, token.Length - delimiters).Equals(alias, StringComparison.OrdinalIgnoreCase))
            {
                edits.Add(new(token.Start, token.Length, alias));
            }
        }

        return SqlTokens.Apply(text, edits);
    }

    /// <summary>Tests whether a comma separates sources at query depth zero.</summary>
    /// <param name="prefix">Input through the comma.</param>
    /// <returns>Whether a derived table can follow.</returns>
    internal static bool InSourceList(ReadOnlySpan<char> prefix)
    {
        var depth = 0;
        var from = false;
        foreach (var match in ClausesAndGroups.EnumerateMatches(prefix))
        {
            var first = prefix[match.Index];
            if (first == '(')
            {
                depth++;
            }
            else if (first == ')')
            {
                depth--;
            }
            else if (depth == 0 && first is not ('\'' or '"'))
            {
                from = prefix.Slice(match.Index, match.Length).Equals("FROM", StringComparison.OrdinalIgnoreCase);
            }
        }

        return from && depth == 0;
    }

    /// <summary>Gets the first derived input opening parenthesis.</summary>
    /// <param name="text">Query text.</param>
    /// <param name="start">Start of the source introducer.</param>
    /// <param name="join">Whether this input can depend on a preceding source.</param>
    /// <returns>Position or minus one for named sources.</returns>
    private static int FindSource(string text, out int start, out bool join)
    {
        foreach (var match in Source.EnumerateMatches(text))
        {
            if (text[match.Index] == '\'' || SqlGrammar.IsDistinctPrefix(text.AsSpan(0, match.Index)))
            {
                continue;
            }

            start = match.Index;
            join = text[start] is 'J' or 'j' or ',';
            return match.Index + match.Length - 1;
        }

        start = -1;
        join = false;
        return -1;
    }
}
