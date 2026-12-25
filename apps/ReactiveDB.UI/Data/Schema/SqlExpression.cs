// Copyright (c) 2019-2026 Chris Pulman and contributors. All rights reserved.
// Chris Pulman and contributors licenses this file to you under the MIT license.
// See the LICENSE file in the project root for full license information.

using System.Diagnostics.CodeAnalysis;

namespace ReactiveDB.UI.Data.Schema;

/// <summary>Reads SQL expressions returned by catalogs.</summary>
internal static class SqlExpression
{
    /// <summary>Symbol between a schema and a name.</summary>
    private const string Dot = ".";

    /// <summary>Symbol that selects all columns.</summary>
    private const string Star = "*";

    /// <summary>Characters that are written twice inside a name.</summary>
    private const string Quotes = "\"`]";

    /// <summary>Removes parentheses that enclose a whole expression.</summary>
    /// <param name="expression">Expression, or null.</param>
    /// <returns>The same expression without redundant parentheses.</returns>
    internal static string? Unwrap(string? expression)
    {
        var text = expression?.Trim();
        while (text is ['(', _, .., ')'] && Encloses(text))
        {
            text = text[1..^1].Trim();
        }

        return text;
    }

    /// <summary>Reports whether an expression uses a name, inside or outside quotes.</summary>
    /// <param name="sql">Expression or statement, or null.</param>
    /// <param name="name">Exact name.</param>
    /// <returns>Whether the name appears as an identifier.</returns>
    internal static bool Mentions(string? sql, string name)
    {
        if (!Contains(sql, name))
        {
            return false;
        }

        foreach (var token in StoredToken.Read(sql))
        {
            if (token.IsName && token.Text.Equals(name, StringComparison.OrdinalIgnoreCase))
            {
                return true;
            }
        }

        return false;
    }

    /// <summary>Reports whether a query uses a table. A name without a schema means the main schema.</summary>
    /// <param name="sql">Query, or null.</param>
    /// <param name="schema">Schema of the table, or null for the main one.</param>
    /// <param name="name">Table name.</param>
    /// <returns>Whether the table appears.</returns>
    internal static bool MentionsRelation(string? sql, string? schema, string name)
    {
        if (!Contains(sql, name))
        {
            return false;
        }

        const int qualified = 2;
        var tokens = StoredToken.Read(sql);
        for (var index = 0; index < tokens.Count; index++)
        {
            if (!tokens[index].IsName || !tokens[index].Text.Equals(name, StringComparison.OrdinalIgnoreCase))
            {
                continue;
            }

            var found = index >= qualified && tokens[index - 1].IsSymbol(Dot) ? tokens[index - qualified].Text : NativeReader.MainSchema;
            if (found.Equals(schema ?? NativeReader.MainSchema, StringComparison.OrdinalIgnoreCase))
            {
                return true;
            }
        }

        return false;
    }

    /// <summary>Reports whether a query reads a column, by name or as part of <c>*</c>.</summary>
    /// <param name="sql">Query, or null.</param>
    /// <param name="column">Column name.</param>
    /// <returns>Whether the column can be part of the result or of a condition.</returns>
    internal static bool ReadsColumn(string? sql, string column) => Mentions(sql, column) || (sql is not null && sql.Contains(Star) && HasStar(StoredToken.Read(sql)));

    /// <summary>Reports quickly whether SQL can use a name.</summary>
    /// <param name="sql">SQL, or null.</param>
    /// <param name="name">Exact name.</param>
    /// <returns>Whether the text of the name appears, or can appear in another spelling.</returns>
    private static bool Contains([NotNullWhen(true)] string? sql, string name) =>
        sql is not null && (name.AsSpan().ContainsAny(Quotes) || sql.Contains(name, StringComparison.OrdinalIgnoreCase));

    /// <summary>Reports whether a query selects all columns, unlike a product or <c>count(*)</c>.</summary>
    /// <param name="tokens">Tokens of the query.</param>
    /// <returns>Whether a star follows SELECT, a comma or a dot.</returns>
    private static bool HasStar(List<StoredToken> tokens)
    {
        for (var index = 1; index < tokens.Count; index++)
        {
            var before = tokens[index - 1];
            if (tokens[index].IsSymbol(Star) && (before.Is("SELECT") || before.Is("DISTINCT") || before.IsSymbol(",") || before.IsSymbol(Dot)))
            {
                return true;
            }
        }

        return false;
    }

    /// <summary>Reports whether the first parenthesis closes at the end of the text.</summary>
    /// <param name="text">Expression that starts and ends with parentheses.</param>
    /// <returns>Whether one pair encloses everything.</returns>
    private static bool Encloses(string text)
    {
        var tokens = StoredToken.Read(text);
        return StoredToken.Closing(tokens, 0) == tokens.Count - 1;
    }
}
