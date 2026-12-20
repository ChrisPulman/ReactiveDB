// Copyright (c) 2019-2026 Chris Pulman and contributors. All rights reserved.
// Chris Pulman and contributors licenses this file to you under the MIT license.
// See the LICENSE file in the project root for full license information.

using System.Runtime.CompilerServices;

namespace ReactiveDB;

/// <summary>Recognizes local bindings in list comprehensions.</summary>
internal static class SqlMacroComprehensionScope
{
    /// <summary>Determines whether a candidate belongs to a comprehension local binding.</summary>
    /// <param name="body">Macro SQL.</param>
    /// <param name="tokens">Tokens of the macro SQL.</param>
    /// <param name="index">Candidate token index.</param>
    /// <param name="name">Parameter name.</param>
    /// <returns>Whether a declaration, projection, or filter shadows the parameter.</returns>
    internal static bool Shadows(string body, List<SqlToken> tokens, int index, string name)
    {
        for (var open = 0; open < index; open++)
        {
            if (Is(body, tokens[open], "[") && ContainsBinding(body, tokens, open, index, name))
            {
                return true;
            }
        }

        return false;
    }

    /// <summary>Tests the scope and declarations of one bracketed expression.</summary>
    /// <param name="body">SQL text.</param>
    /// <param name="tokens">SQL tokens.</param>
    /// <param name="open">Opening bracket index.</param>
    /// <param name="index">Candidate index.</param>
    /// <param name="name">Parameter name.</param>
    /// <returns>Whether the expression binds the candidate.</returns>
    private static bool ContainsBinding(string body, List<SqlToken> tokens, int open, int index, string name)
    {
        var depth = 0;
        var declaration = -1;
        var source = -1;
        var filter = -1;
        for (var cursor = open + 1; cursor < tokens.Count; cursor++)
        {
            var token = tokens[cursor];
            if (Is(body, token, "]") && depth == 0)
            {
                return cursor > index && Binds(body, tokens, declaration, source, name)
                    && InScope(index, declaration, source, filter);
            }

            if (depth == 0 && token.Kind == SqlTokenKind.Word)
            {
                ReadKeyword(body, token, cursor, ref declaration, ref source, ref filter);
            }

            depth += DelimiterDepth(body, token);
        }

        return false;
    }

    /// <summary>Records comprehension clause boundaries.</summary>
    /// <param name="body">SQL text.</param>
    /// <param name="token">Current token.</param>
    /// <param name="cursor">Current index.</param>
    /// <param name="declaration">FOR position.</param>
    /// <param name="source">IN position.</param>
    /// <param name="filter">IF position.</param>
    private static void ReadKeyword(string body, SqlToken token, int cursor, ref int declaration, ref int source, ref int filter)
    {
        if (declaration < 0 && Is(body, token, "FOR"))
        {
            declaration = cursor;
        }
        else if (declaration >= 0 && source < 0 && Is(body, token, "IN"))
        {
            source = cursor;
        }
        else if (source >= 0 && filter < 0 && Is(body, token, "IF"))
        {
            filter = cursor;
        }
    }

    /// <summary>Checks a one-variable or indexed declaration.</summary>
    /// <param name="body">SQL text.</param>
    /// <param name="tokens">SQL tokens.</param>
    /// <param name="declaration">FOR position.</param>
    /// <param name="source">IN position.</param>
    /// <param name="name">Parameter name.</param>
    /// <returns>Whether a declared name matches.</returns>
    private static bool Binds(string body, List<SqlToken> tokens, int declaration, int source, string name)
    {
        if (declaration < 0 || source < 0)
        {
            return false;
        }

        var first = declaration + 1;
        var comma = first + 1;
        var second = comma + 1;
        return source == comma
            ? IsName(body, tokens[first], name)
            : source == second + 1 && tokens[comma].Kind == SqlTokenKind.Comma
                && (IsName(body, tokens[first], name) || IsName(body, tokens[second], name));
    }

    /// <summary>Checks projection, declaration, and filter regions.</summary>
    /// <param name="index">Candidate position.</param>
    /// <param name="declaration">FOR position.</param>
    /// <param name="source">IN position.</param>
    /// <param name="filter">IF position.</param>
    /// <returns>Whether the local is visible.</returns>
    private static bool InScope(int index, int declaration, int source, int filter) =>
        index < declaration || (index > declaration && index < source) || (filter >= 0 && index > filter);

    /// <summary>Gets the nesting change for a delimiter.</summary>
    /// <param name="body">SQL text.</param>
    /// <param name="token">Current token.</param>
    /// <returns>The nesting change.</returns>
    private static int DelimiterDepth(string body, SqlToken token) => SqlTokens.Text(body, token) switch
    {
        "[" or "(" or "{" => 1,
        "]" or ")" or "}" => -1,
        _ => 0,
    };

    /// <summary>Compares a token with a SQL symbol or keyword.</summary>
    /// <param name="body">SQL text.</param>
    /// <param name="token">Token to compare.</param>
    /// <param name="value">Expected text.</param>
    /// <returns>Whether the token matches.</returns>
    [MethodImpl(MethodImplOptions.AggressiveInlining)]
    private static bool Is(string body, SqlToken token, string value) =>
        body.AsSpan(token.Start, token.Length).Equals(value.AsSpan(), StringComparison.OrdinalIgnoreCase);

    /// <summary>Compares a local identifier with a parameter name.</summary>
    /// <param name="body">SQL text.</param>
    /// <param name="token">Local identifier.</param>
    /// <param name="name">Parameter name.</param>
    /// <returns>Whether the identifier matches.</returns>
    private static bool IsName(string body, SqlToken token, string name) => token.Kind switch
    {
        SqlTokenKind.Word => Is(body, token, name),
        SqlTokenKind.Quoted => SqlTokens.Text(body, token)[1..^1].Replace("\"\"", "\"", StringComparison.Ordinal).Equals(name, StringComparison.OrdinalIgnoreCase),
        _ => false,
    };
}
