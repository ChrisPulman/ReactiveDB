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
    /// <summary>Maximum total substituted UTF-16 code units per expansion pass.</summary>
    internal const int MaximumCharacters = 1_048_576;

    /// <summary>Offset of the leaf name after a schema and dot.</summary>
    private const int QualifiedLeaf = 2;

    /// <summary>Offset of the opening parenthesis after a two-part name.</summary>
    private const int QualifiedOpen = 3;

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
    /// <param name="macros">Persistent macros.</param>
    /// <param name="temporary">Database-local overrides.</param>
    /// <param name="path">Schema search path; null selects main.</param>
    /// <returns>Expanded statement.</returns>
    /// <exception cref="FormatException">Wrong arity, a misplaced table macro, an unclosed call or recursive expansion.</exception>
    internal static string Expand(string sql, ImmutableDictionary<string, SqlMacro> macros, ImmutableDictionary<string, SqlMacro>? temporary = null, string[]? path = null)
    {
        if (macros.IsEmpty && temporary is not { IsEmpty: false })
        {
            return sql;
        }

        var edits = new List<SqlEdit>();
        var tokens = SqlTokens.Tokenize(sql);
        Expansions(sql, macros, temporary, path, tokens, edits);
        for (var pass = 0; edits.Count != 0; pass++)
        {
            if (pass == Budget)
            {
                throw new FormatException("Macro expansion is recursive or nested too deeply.");
            }

            sql = SqlTokens.Apply(sql, edits);
            edits.Clear();
            SqlTokens.Tokenize(sql, tokens);
            Expansions(sql, macros, temporary, path, tokens, edits);
        }

        return sql;
    }

    /// <summary>Tests whether a macro body calls the named macro directly.</summary>
    /// <param name="body">Macro body.</param>
    /// <param name="name">Macro name.</param>
    /// <returns>Whether the body contains a direct call.</returns>
    internal static bool Calls(string body, string name)
    {
        var (schema, leaf) = SqlSchemaNames.Split(name);
        var tokens = SqlTokens.Tokenize(body);
        for (var index = 0; index < tokens.Count - 1; index++)
        {
            if (!IsCall(tokens, index))
            {
                continue;
            }

            if (tokens[index + 1].Kind == SqlTokenKind.Dot)
            {
                if (!Identifier(body, tokens[index]).Equals(schema, StringComparison.OrdinalIgnoreCase))
                {
                    continue;
                }

                index += QualifiedLeaf;
            }

            if (Identifier(body, tokens[index]).Equals(leaf, StringComparison.OrdinalIgnoreCase))
            {
                return true;
            }
        }

        return false;
    }

    /// <summary>Tests whether an identifier starts a one- or two-part call.</summary>
    /// <param name="tokens">Statement tokens.</param>
    /// <param name="index">Word index, before the end marker.</param>
    /// <returns>Whether the word is followed by an opening parenthesis.</returns>
    internal static bool IsCall(List<SqlToken> tokens, int index) =>
        IsIdentifier(tokens[index]) && (index == 0 || tokens[index - 1].Kind != SqlTokenKind.Dot)
        && (tokens[index + 1].Kind == SqlTokenKind.Open
            || (index + QualifiedOpen < tokens.Count && tokens[index + 1].Kind == SqlTokenKind.Dot
                && IsIdentifier(tokens[index + QualifiedLeaf]) && tokens[index + QualifiedOpen].Kind == SqlTokenKind.Open));

    /// <summary>Reads the same call name for dependency discovery and expansion.</summary>
    /// <param name="sql">Statement text.</param>
    /// <param name="tokens">Statement tokens.</param>
    /// <param name="index">Start of the name, advanced to its leaf.</param>
    /// <param name="macros">Persistent macros.</param>
    /// <param name="temporary">Temporary macros.</param>
    /// <param name="path">Session search path.</param>
    /// <returns>Visible macro, if any.</returns>
    internal static SqlMacro? ResolveCall(
        string sql,
        List<SqlToken> tokens,
        ref int index,
        ImmutableDictionary<string, SqlMacro> macros,
        ImmutableDictionary<string, SqlMacro>? temporary,
        string[]? path)
    {
        string? schema = null;
        if (tokens[index + 1].Kind == SqlTokenKind.Dot)
        {
            schema = Identifier(sql, tokens[index]);
            index += QualifiedLeaf;
        }

        return Resolve(macros, temporary, path, schema, Identifier(sql, tokens[index]));
    }

    /// <summary>Finds the outermost macro calls in one pass.</summary>
    /// <param name="sql">Statement text.</param>
    /// <param name="macros">Persistent macros.</param>
    /// <param name="temporary">Database-local overrides.</param>
    /// <param name="path">Schema search path; null selects main.</param>
    /// <param name="tokens">Current pass tokens.</param>
    /// <param name="edits">Edits for this pass.</param>
    private static void Expansions(
        string sql,
        ImmutableDictionary<string, SqlMacro> macros,
        ImmutableDictionary<string, SqlMacro>? temporary,
        string[]? path,
        List<SqlToken> tokens,
        List<SqlEdit> edits)
    {
        var remaining = MaximumCharacters;
        for (var index = 0; index < tokens.Count - 1; index++)
        {
            if (!IsCall(tokens, index))
            {
                continue;
            }

            var start = index;
            var macro = ResolveCall(sql, tokens, ref index, macros, temporary, path);
            if (macro is null)
            {
                continue;
            }

            SqlPermissionContext.Current?.Macro(macro, macros);
            index = Expand(sql, tokens, index, start, macro, edits, ref remaining);
        }
    }

    /// <summary>Resolves an explicit namespace or searches temporary and session namespaces.</summary>
    /// <param name="macros">Permanent definitions.</param>
    /// <param name="temporary">Session definitions.</param>
    /// <param name="path">Ordered schemas, defaulting to main.</param>
    /// <param name="schema">Explicit qualifier, if supplied.</param>
    /// <param name="name">Unqualified identifier.</param>
    /// <returns>The visible definition or null for a non-macro call.</returns>
    private static SqlMacro? Resolve(
        ImmutableDictionary<string, SqlMacro> macros,
        ImmutableDictionary<string, SqlMacro>? temporary,
        string[]? path,
        string? schema,
        string name)
    {
        if (schema is not null)
        {
            return schema.Equals(SqlSchemaNames.Temporary, StringComparison.OrdinalIgnoreCase)
                ? temporary?.GetValueOrDefault(name)
                : macros.GetValueOrDefault(SqlSchemaNames.Key(schema, name));
        }

        if (temporary?.TryGetValue(name, out var macro) == true)
        {
            return macro;
        }

        if (path is null)
        {
            return macros.GetValueOrDefault(name);
        }

        foreach (var candidate in path)
        {
            if (macros.TryGetValue(SqlSchemaNames.Key(candidate, name), out macro))
            {
                return macro;
            }
        }

        return null;
    }

    /// <summary>Expands one call.</summary>
    /// <param name="sql">Statement text.</param>
    /// <param name="tokens">Statement tokens.</param>
    /// <param name="index">Macro name token.</param>
    /// <param name="start">First qualified name token.</param>
    /// <param name="macro">Called macro.</param>
    /// <param name="edits">Destination edits.</param>
    /// <param name="remaining">Remaining replacement budget in this pass.</param>
    /// <returns>Index of the closing parenthesis.</returns>
    /// <exception cref="FormatException">An unclosed call, wrong arity or a misplaced table macro.</exception>
    private static int Expand(string sql, List<SqlToken> tokens, int index, int start, SqlMacro macro, List<SqlEdit> edits, ref int remaining)
    {
        var close = SqlTokens.Matching(tokens, index + 1);
        if (close < 0)
        {
            throw new FormatException($"Macro call '{macro.Name}' is not closed.");
        }

        var arguments = SqlMacroSyntax.Split(sql[(tokens[index + 1].Start + 1)..tokens[close].Start]);
        var signature = SqlMacroArguments.Bind(macro, arguments, out var ordered);
        if (signature.HasSubquery)
        {
            QualifyCaller(sql, tokens, start, ordered);
        }

        var text = signature.Substitute(ordered, remaining);
        remaining -= text.Length;
        if (macro.Table)
        {
            text = Relation(sql, tokens, start, close, macro, text);
        }

        edits.Add(new(tokens[start].Start, tokens[close].Start + 1 - tokens[start].Start, text));
        return close;
    }

    /// <summary>Uses explicit correlation for caller columns passed into scalar subqueries.</summary>
    /// <param name="sql">Caller's statement.</param>
    /// <param name="tokens">Statement tokens.</param>
    /// <param name="start">Start of the call.</param>
    /// <param name="arguments">Ordered caller expressions.</param>
    private static void QualifyCaller(string sql, List<SqlToken> tokens, int start, string[] arguments)
    {
        var depth = 0;
        for (var index = start - 1; index >= 0; index--)
        {
            depth = Math.Max(0, depth - SqlTokens.Depth(tokens[index].Kind));
            if (depth != 0 || SqlTokens.Upper(sql, tokens[index]) != "SELECT")
            {
                continue;
            }

            var owner = SqlMacroQueryScope.Source(sql, tokens, index, out _);
            if (owner.Length != 0)
            {
                for (var position = 0; position < arguments.Length; position++)
                {
                    arguments[position] = SqlMacroSignature.Qualify(arguments[position], owner);
                }
            }

            return;
        }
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
        return IsIdentifier(next) && !Clauses.Contains(SqlTokens.Text(sql, next)) ? text : $"{text} AS {macro.Name}";
    }

    /// <summary>Recognizes SQL identifier tokens.</summary>
    /// <param name="token">Candidate token.</param>
    /// <returns>Whether the token names an object.</returns>
    private static bool IsIdentifier(SqlToken token) => token.Kind is SqlTokenKind.Word or SqlTokenKind.Quoted;

    /// <summary>Reads an identifier and removes SQL quoting.</summary>
    /// <param name="sql">Statement text.</param>
    /// <param name="token">Identifier token.</param>
    /// <returns>Unescaped identifier.</returns>
    /// <exception cref="FormatException">The identifier contains the internal catalog separator.</exception>
    private static string Identifier(string sql, SqlToken token)
    {
        var text = SqlTokens.Text(sql, token);
        if (text.Contains(SqlSchemaNames.Separator))
        {
            throw new FormatException("A macro call cannot contain the reserved schema separator.");
        }

        return token.Kind == SqlTokenKind.Quoted ? text[1..^1].Replace("\"\"", "\"", StringComparison.Ordinal) : text;
    }
}
