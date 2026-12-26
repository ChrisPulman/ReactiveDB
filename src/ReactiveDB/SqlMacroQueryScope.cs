// Copyright (c) 2019-2026 Chris Pulman and contributors. All rights reserved.
// Chris Pulman and contributors licenses this file to you under the MIT license.
// See the LICENSE file in the project root for full license information.

namespace ReactiveDB;

/// <summary>Locates relation aliases in a macro body or its enclosing query.</summary>
internal static class SqlMacroQueryScope
{
    /// <summary>Finds the first direct input of a SELECT without crossing a subquery boundary.</summary>
    /// <param name="sql">Statement or macro body.</param>
    /// <param name="tokens">Tokenized text.</param>
    /// <param name="select">Opening SELECT.</param>
    /// <param name="aliases">Declared column names.</param>
    /// <returns>Source qualifier, or empty for a standalone projection.</returns>
    internal static string Source(string sql, List<SqlToken> tokens, int select, out string aliases)
    {
        var depth = 0;
        aliases = string.Empty;
        for (var index = select + 1; index < tokens.Count - 1; index++)
        {
            depth += SqlTokens.Depth(tokens[index].Kind);
            if (depth < 0)
            {
                break;
            }

            if (depth == 0 && SqlTokens.Upper(sql, tokens[index]) == "FROM")
            {
                return Relation(sql, tokens, index + 1, out aliases);
            }
        }

        return string.Empty;
    }

    /// <summary>Checks explicit column alias lists in enclosing SELECTs.</summary>
    /// <param name="body">Macro body.</param>
    /// <param name="tokens">Body tokens.</param>
    /// <param name="index">Candidate reference.</param>
    /// <param name="name">Parameter spelling.</param>
    /// <returns>Whether a local column binds this name.</returns>
    internal static bool Shadows(string body, List<SqlToken> tokens, int index, string name)
    {
        for (var open = 0; open < index; open++)
        {
            if (tokens[open].Kind != SqlTokenKind.Open || SqlTokens.Upper(body, tokens[open + 1]) != "SELECT" || SqlTokens.Matching(tokens, open) <= index)
            {
                continue;
            }

            _ = Source(body, tokens, open + 1, out var aliases);
            foreach (var alias in aliases.Split(',', StringSplitOptions.TrimEntries | StringSplitOptions.RemoveEmptyEntries))
            {
                if (SqlIdentifier.Decode(alias).Equals(name, StringComparison.OrdinalIgnoreCase))
                {
                    return true;
                }
            }
        }

        return false;
    }

    /// <summary>Reads a table, derived input or table function followed by its optional alias.</summary>
    /// <param name="sql">SQL text.</param>
    /// <param name="tokens">Statement tokens.</param>
    /// <param name="index">Start of the relation.</param>
    /// <param name="aliases">Column aliases.</param>
    /// <returns>Qualifier for column references.</returns>
    private static string Relation(string sql, List<SqlToken> tokens, int index, out string aliases)
    {
        var name = string.Empty;
        if (tokens[index].Kind is SqlTokenKind.Word or SqlTokenKind.Quoted)
        {
            name = SqlTokens.Text(sql, tokens[index]);
            index++;
        }

        var last = tokens[index - 1];
        var end = tokens[index].Kind == SqlTokenKind.Open ? SqlNesting.Close(sql, tokens[index].Start + 1) + 1 : last.Start + last.Length;
        _ = SqlNesting.SkipAlias(sql[end..], out aliases, out var owner);
        return owner.Length == 0 ? name : owner;
    }
}
