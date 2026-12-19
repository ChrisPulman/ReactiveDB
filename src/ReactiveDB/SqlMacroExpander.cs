// Copyright (c) 2019-2026 Chris Pulman and contributors. All rights reserved.
// Chris Pulman and contributors licenses this file to you under the MIT license.
// See the LICENSE file in the project root for full license information.

using System.Collections.Frozen;
using System.Collections.Immutable;

namespace ReactiveDB;

/// <summary>Expands SQL macro calls by substituting parenthesized arguments into parameter tokens.</summary>
/// <remarks>Only identifier tokens that are not qualified are substituted, so constants, quoted text and <c>t.x</c> column references are unchanged.</remarks>
internal static class SqlMacroExpander
{
    /// <summary>Maximum number of expansion passes before a macro is treated as recursive.</summary>
    private const int Budget = 32;

    /// <summary>Words ending a table macro call that carries no alias.</summary>
    private static readonly FrozenSet<string> Clauses = FrozenSet.ToFrozenSet(
        [
            "WHERE", "GROUP", "ORDER", "LIMIT", "OFFSET", "FETCH", "HAVING", "QUALIFY", "WINDOW", "JOIN", "INNER", "LEFT", "RIGHT", "FULL",
            "CROSS", "NATURAL", "POSITIONAL", "ASOF", "SEMI", "ANTI", "ON", "USING", "UNION", "EXCEPT", "INTERSECT", "TABLESAMPLE",
        ],
        StringComparer.OrdinalIgnoreCase);

    /// <summary>Replaces macro calls until none remain.</summary>
    /// <param name="sql">Comment-free statement.</param>
    /// <param name="macros">Visible macros.</param>
    /// <returns>Expanded statement.</returns>
    /// <exception cref="FormatException">Wrong arity, a misplaced table macro, an unclosed call or recursive expansion.</exception>
    internal static string Expand(string sql, ImmutableDictionary<string, SqlMacro> macros)
    {
        if (macros.IsEmpty)
        {
            return sql;
        }

        var edits = Expansions(sql, macros);
        for (var pass = 0; edits.Count != 0; pass++)
        {
            if (pass == Budget)
            {
                throw new FormatException("Macro expansion is recursive or nested too deeply.");
            }

            sql = SqlTokens.Apply(sql, edits);
            edits = Expansions(sql, macros);
        }

        return sql;
    }

    /// <summary>Tests whether a macro body calls the named macro directly.</summary>
    /// <param name="body">Macro body.</param>
    /// <param name="name">Macro name.</param>
    /// <returns>Whether the body contains a direct call.</returns>
    internal static bool Calls(string body, string name)
    {
        var tokens = SqlTokens.Tokenize(body);
        for (var index = 0; index < tokens.Count - 1; index++)
        {
            if (IsCall(tokens, index) && SqlTokens.Text(body, tokens[index]).Equals(name, StringComparison.OrdinalIgnoreCase))
            {
                return true;
            }
        }

        return false;
    }

    /// <summary>Finds the outermost macro calls in one pass.</summary>
    /// <param name="sql">Statement text.</param>
    /// <param name="macros">Visible macros.</param>
    /// <returns>Replacement edits.</returns>
    private static List<SqlEdit> Expansions(string sql, ImmutableDictionary<string, SqlMacro> macros)
    {
        var tokens = SqlTokens.Tokenize(sql);
        var edits = new List<SqlEdit>();
        for (var index = 0; index < tokens.Count - 1; index++)
        {
            if (IsCall(tokens, index) && macros.TryGetValue(SqlTokens.Text(sql, tokens[index]), out var macro))
            {
                index = Expand(sql, tokens, index, macro, edits);
            }
        }

        return edits;
    }

    /// <summary>Expands one call.</summary>
    /// <param name="sql">Statement text.</param>
    /// <param name="tokens">Statement tokens.</param>
    /// <param name="index">Macro name token.</param>
    /// <param name="macro">Called macro.</param>
    /// <param name="edits">Destination edits.</param>
    /// <returns>Index of the closing parenthesis.</returns>
    /// <exception cref="FormatException">An unclosed call, wrong arity or a misplaced table macro.</exception>
    private static int Expand(string sql, List<SqlToken> tokens, int index, SqlMacro macro, List<SqlEdit> edits)
    {
        var close = SqlTokens.Matching(tokens, index + 1);
        if (close < 0)
        {
            throw new FormatException($"Macro call '{macro.Name}' is not closed.");
        }

        var text = Substitute(macro, Arguments(sql, tokens, index + 1, close));
        if (macro.Table)
        {
            text = Relation(sql, tokens, index, close, macro, text);
        }

        edits.Add(new(tokens[index].Start, tokens[close].Start + 1 - tokens[index].Start, text));
        return close;
    }

    /// <summary>Places a table macro expansion as a derived table.</summary>
    /// <param name="sql">Statement text.</param>
    /// <param name="tokens">Statement tokens.</param>
    /// <param name="index">Macro name token.</param>
    /// <param name="close">Closing parenthesis.</param>
    /// <param name="macro">Called macro.</param>
    /// <param name="text">Parenthesized query.</param>
    /// <returns>Derived table with an alias.</returns>
    /// <exception cref="FormatException">The call is not a FROM or JOIN relation.</exception>
    private static string Relation(string sql, List<SqlToken> tokens, int index, int close, SqlMacro macro, string text)
    {
        var previous = index == 0 ? string.Empty : SqlTokens.Upper(sql, tokens[index - 1]);
        if (previous is not ("FROM" or "JOIN"))
        {
            throw new FormatException($"Table macro '{macro.Name}' must be used as a FROM relation.");
        }

        var next = tokens[close + 1];
        return next.Kind is SqlTokenKind.Word or SqlTokenKind.Quoted && !Clauses.Contains(SqlTokens.Text(sql, next)) ? text : $"{text} AS {macro.Name}";
    }

    /// <summary>Substitutes parenthesized arguments for parameter references in a macro body.</summary>
    /// <param name="macro">Macro definition.</param>
    /// <param name="arguments">Call arguments.</param>
    /// <returns>Parenthesized expansion.</returns>
    /// <exception cref="FormatException">The argument count differs from the parameter count.</exception>
    private static string Substitute(SqlMacro macro, List<string> arguments)
    {
        if (arguments.Count != macro.Parameters.Length)
        {
            throw new FormatException($"Macro '{macro.Name}' expects {macro.Parameters.Length} argument(s) but received {arguments.Count}.");
        }

        var body = macro.Body;
        var tokens = SqlTokens.Tokenize(body);
        var edits = new List<SqlEdit>();
        for (var index = 0; index < tokens.Count; index++)
        {
            var position = Parameter(macro, body, tokens, index);
            if (position >= 0)
            {
                edits.Add(new(tokens[index].Start, tokens[index].Length, $"({arguments[position]})"));
            }
        }

        return $"({SqlTokens.Apply(body, edits)})";
    }

    /// <summary>Finds the parameter referenced by a body token.</summary>
    /// <param name="macro">Macro definition.</param>
    /// <param name="body">Body text.</param>
    /// <param name="tokens">Body tokens.</param>
    /// <param name="index">Token index.</param>
    /// <returns>Parameter position, or minus one.</returns>
    private static int Parameter(SqlMacro macro, string body, List<SqlToken> tokens, int index)
    {
        var token = tokens[index];
        if (token.Kind is not (SqlTokenKind.Word or SqlTokenKind.Quoted) || (index > 0 && tokens[index - 1].Kind == SqlTokenKind.Dot))
        {
            return -1;
        }

        var name = SqlIdentifier.Decode(SqlTokens.Text(body, token));
        return Array.FindIndex(macro.Parameters, parameter => parameter.Equals(name, StringComparison.OrdinalIgnoreCase));
    }

    /// <summary>Splits call arguments at top-level commas.</summary>
    /// <param name="sql">Statement text.</param>
    /// <param name="tokens">Statement tokens.</param>
    /// <param name="open">Opening parenthesis.</param>
    /// <param name="close">Matching closing parenthesis.</param>
    /// <returns>Trimmed argument texts.</returns>
    private static List<string> Arguments(string sql, List<SqlToken> tokens, int open, int close)
    {
        var arguments = new List<string>();
        if (close == open + 1)
        {
            return arguments;
        }

        var start = tokens[open].Start + 1;
        var depth = 0;
        for (var index = open + 1; index < close; index++)
        {
            depth += SqlTokens.Depth(tokens[index].Kind);
            if (depth != 0 || tokens[index].Kind != SqlTokenKind.Comma)
            {
                continue;
            }

            arguments.Add(sql[start..tokens[index].Start].Trim());
            start = tokens[index].Start + 1;
        }

        arguments.Add(sql[start..tokens[close].Start].Trim());
        return arguments;
    }

    /// <summary>Tests whether a word starts an unqualified call.</summary>
    /// <param name="tokens">Statement tokens.</param>
    /// <param name="index">Word index, before the end marker.</param>
    /// <returns>Whether the word is followed by an opening parenthesis.</returns>
    private static bool IsCall(List<SqlToken> tokens, int index) =>
        tokens[index].Kind == SqlTokenKind.Word && tokens[index + 1].Kind == SqlTokenKind.Open && (index == 0 || tokens[index - 1].Kind != SqlTokenKind.Dot);
}
