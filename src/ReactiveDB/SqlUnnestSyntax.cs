// Copyright (c) 2019-2026 Chris Pulman and contributors. All rights reserved.
// Chris Pulman and contributors licenses this file to you under the MIT license.
// See the LICENSE file in the project root for full license information.

using System.Globalization;
using System.Text;
using System.Text.RegularExpressions;

namespace ReactiveDB;

/// <summary>Matches expanding projection functions outside quoted strings.</summary>
internal static class SqlUnnestSyntax
{
    /// <summary>List expansion or positional enumeration.</summary>
    internal static readonly Regex Calls = new(
        """'(?:[^']|'')*'|"(?:[^"]|"")*"|\b(?:UNNEST|GENERATE_SUBSCRIPTS)\s*\(""",
        RegexOptions.IgnoreCase | RegexOptions.CultureInvariant | RegexOptions.NonBacktracking,
        TimeSpan.FromSeconds(1));

    /// <summary>Default list element label.</summary>
    private const string ValuesFunction = "unnest";

    /// <summary>Default subscript label.</summary>
    private const string PositionFunction = "generate_subscripts";

    /// <summary>Group containing the order clause.</summary>
    private const string OrderClause = "order";

    /// <summary>Group containing the limit clause.</summary>
    private const string LimitClause = "limit";

    /// <summary>Group containing the offset clause.</summary>
    private const string OffsetClause = "offset";

    /// <summary>Table calls outside string literals.</summary>
    private static readonly Regex Relations = new(
        """'(?:[^']|'')*'|"(?:[^"]|"")*"|(?:\b(?:FROM|JOIN)\s+|,\s*)(?:LATERAL\s+)?(?:UNNEST|GENERATE_SUBSCRIPTS)\s*\(""",
        RegexOptions.IgnoreCase | RegexOptions.CultureInvariant | RegexOptions.NonBacktracking,
        TimeSpan.FromSeconds(1));

    /// <summary>Turns each table call into a derived list projection.</summary>
    /// <param name="sql">Statement text.</param>
    /// <returns>Statement with table aliases and column lists preserved.</returns>
    internal static string Tables(string sql)
    {
        if (!sql.Contains(ValuesFunction, StringComparison.OrdinalIgnoreCase) && !sql.Contains(PositionFunction, StringComparison.OrdinalIgnoreCase))
        {
            return sql;
        }

        var offset = 0;
        StringBuilder? result = null;
        foreach (var token in Relations.EnumerateMatches(sql))
        {
            if (token.Index < offset || !IsRelation(sql, token.Index))
            {
                continue;
            }

            var end = SqlNesting.Close(sql, token.Index + token.Length);
            var prefix = sql.AsSpan(token.Index, token.Length);
            var unnest = prefix.IndexOf("UNNEST", StringComparison.OrdinalIgnoreCase);
            var name = unnest >= 0 ? ValuesFunction : PositionFunction;
            var call = token.Index + (unnest >= 0 ? unnest : prefix.IndexOf("GENERATE_SUBSCRIPTS", StringComparison.OrdinalIgnoreCase));
            result ??= new();
            _ = result.Append(sql, offset, call - offset).Append("(SELECT ").Append(sql, call, end - call + 1).Append(" AS ").Append(name).Append(')');
            offset = end + 1;
        }

        return result is null ? sql : result.Append(sql.AsSpan(offset)).ToString();
    }

    /// <summary>Checks whether projection binding needs an expansion stage.</summary>
    /// <param name="text">Select list.</param>
    /// <returns>Whether a call occurs outside a literal.</returns>
    internal static bool Required(string text)
    {
        if (text.Contains(ValuesFunction, StringComparison.OrdinalIgnoreCase) || text.Contains(PositionFunction, StringComparison.OrdinalIgnoreCase))
        {
            foreach (var call in Calls.EnumerateMatches(text))
            {
                if (text[call.Index] is not ('\'' or '"'))
                {
                    return true;
                }
            }
        }

        return false;
    }

    /// <summary>Resolves recursion depth, using zero for position generation.</summary>
    /// <param name="args">Arguments including list.</param>
    /// <param name="positions">Generate one-based indices.</param>
    /// <returns>Traversal depth.</returns>
    /// <exception cref="FormatException">Invalid enumeration option.</exception>
    internal static int Depth(string[] args, bool positions)
    {
        const int pair = 2;
        if (positions)
        {
            return args.Length == pair && args[1] == "1" ? 0 : throw new FormatException("Expected list and dimension 1.");
        }

        if (args.Length == 1)
        {
            return 1;
        }

        var option = args[1].Split(":=", StringSplitOptions.TrimEntries);
        if (args.Length != pair || option.Length != pair)
        {
            throw new FormatException("Expected one named UNNEST option.");
        }

        return option[0].ToUpperInvariant() switch
        {
            "RECURSIVE" when bool.TryParse(option[1], out var all) => all ? int.MaxValue : 1,
            "MAX_DEPTH" when int.TryParse(option[1], NumberStyles.None, CultureInfo.InvariantCulture, out var limit) && limit > 0 => limit,
            _ => throw new FormatException("Expected recursive := boolean or max_depth := positive integer."),
        };
    }

    /// <summary>Checks whether output rows can be returned directly.</summary>
    /// <param name="groups">Original query clauses.</param>
    /// <param name="distinct">Optional distinct keys.</param>
    /// <returns>Whether no further operations are required.</returns>
    internal static bool Streaming(GroupCollection groups, string[]? distinct) =>
        distinct is null && !groups[OrderClause].Success && !groups[LimitClause].Success && !groups[OffsetClause].Success;

    /// <summary>Rebinds ordering and paging over expanded rows.</summary>
    /// <param name="groups">Original statement clauses.</param>
    /// <param name="distinct">Optional key list.</param>
    /// <returns>Post-expansion query.</returns>
    internal static Match Tail(GroupCollection groups, string[]? distinct)
    {
        var modifier = distinct switch
        {
            null => string.Empty,
            [] => "DISTINCT ",
            _ => $"DISTINCT ON ({string.Join(',', distinct)}) ",
        };
        var order = groups[OrderClause].Success ? $" ORDER BY {groups[OrderClause].Value}" : string.Empty;
        var limit = groups[LimitClause].Success ? $" LIMIT {groups[LimitClause].Value}" : string.Empty;
        var offset = groups[OffsetClause].Success ? $" OFFSET {groups[OffsetClause].Value}" : string.Empty;
        return SqlGrammar.Parse($"SELECT {modifier}* FROM expanded{order}{limit}{offset}");
    }

    /// <summary>Distinguishes FROM-list commas from commas in expressions.</summary>
    /// <param name="sql">SQL statement.</param>
    /// <param name="index">Matched token start.</param>
    /// <returns>Whether the match begins a relation.</returns>
    private static bool IsRelation(string sql, int index) =>
        sql[index] is not ('\'' or '"') && (sql[index] != ',' || SqlNesting.InSourceList(sql.AsSpan(0, index)));
}
