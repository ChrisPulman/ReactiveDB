// Copyright (c) 2019-2026 Chris Pulman and contributors. All rights reserved.
// Chris Pulman and contributors licenses this file to you under the MIT license.
// See the LICENSE file in the project root for full license information.

namespace ReactiveDB.UI.Data.Schema;

/// <summary>One word, quoted name, literal or symbol of a stored SQL definition.</summary>
/// <param name="Kind">Token kind.</param>
/// <param name="Text">Name without quotes, or the exact characters. The letter before a national text is left out.</param>
/// <param name="Start">Offset of the first character.</param>
/// <param name="End">Offset after the last character.</param>
internal readonly record struct StoredToken(StoredTokenKind Kind, string Text, int Start, int End)
{
    /// <summary>Opening parenthesis.</summary>
    internal const string Open = "(";

    /// <summary>Closing parenthesis.</summary>
    internal const string Close = ")";

    /// <summary>Length of a comment delimiter.</summary>
    private const int CommentLength = 2;

    /// <summary>Characters that start a quoted name or text.</summary>
    private const string Quotes = "'\"`[";

    /// <summary>Gets a value indicating whether the token can be a name.</summary>
    internal bool IsName => Kind is StoredTokenKind.Word or StoredTokenKind.Quoted;

    /// <summary>Splits a definition, skipping spaces and comments.</summary>
    /// <param name="sql">Definition.</param>
    /// <returns>The tokens.</returns>
    internal static List<StoredToken> Read(string sql)
    {
        var tokens = new List<StoredToken>();
        var position = 0;
        while (position < sql.Length)
        {
            var end = TokenEnd(sql, position, out var kind);
            if (kind is not StoredTokenKind.Space)
            {
                var start = kind is StoredTokenKind.Literal && sql[position] is not '\'' ? position + 1 : position;
                tokens.Add(new(kind, kind is StoredTokenKind.Quoted ? Unquote(sql, position, end) : sql[start..end], position, end));
            }

            position = end;
        }

        return tokens;
    }

    /// <summary>Finds the parenthesis that closes another.</summary>
    /// <param name="tokens">All tokens.</param>
    /// <param name="open">Index of the opening parenthesis.</param>
    /// <returns>Index of the closing parenthesis, or of the last token when it is missing.</returns>
    internal static int Closing(IReadOnlyList<StoredToken> tokens, int open)
    {
        var depth = 0;
        for (var index = open; index < tokens.Count; index++)
        {
            depth += tokens[index].Depth();
            if (depth == 0)
            {
                return index;
            }
        }

        return tokens.Count - 1;
    }

    /// <summary>Compares an unquoted word with a keyword.</summary>
    /// <param name="keyword">Keyword in capitals.</param>
    /// <returns>Whether the token is that keyword.</returns>
    internal bool Is(string keyword) => Kind is StoredTokenKind.Word && Text.Equals(keyword, StringComparison.OrdinalIgnoreCase);

    /// <summary>Compares a symbol.</summary>
    /// <param name="symbol">One character.</param>
    /// <returns>Whether the token is that symbol.</returns>
    internal bool IsSymbol(string symbol) => Kind is StoredTokenKind.Symbol && Text == symbol;

    /// <summary>Finds the end of the token at a position.</summary>
    /// <param name="sql">Definition.</param>
    /// <param name="start">First character.</param>
    /// <param name="kind">Kind of the token.</param>
    /// <returns>Offset after the token.</returns>
    private static int TokenEnd(string sql, int start, out StoredTokenKind kind)
    {
        var character = sql[start];
        if (IsNational(sql, start))
        {
            kind = StoredTokenKind.Literal;
            return QuoteEnd(sql, start + 1, '\'');
        }

        if (IsWord(character))
        {
            kind = StoredTokenKind.Word;
            return WordEnd(sql, start);
        }

        if (Quotes.Contains(character, StringComparison.Ordinal))
        {
            kind = character is '\'' ? StoredTokenKind.Literal : StoredTokenKind.Quoted;
            return QuoteEnd(sql, start, character is '[' ? ']' : character);
        }

        var comment = CommentEnd(sql, start);
        kind = comment > start || char.IsWhiteSpace(character) ? StoredTokenKind.Space : StoredTokenKind.Symbol;
        return Math.Max(comment, start + 1);
    }

    /// <summary>Recognizes a text of SQL Server that starts with the letter for any alphabet.</summary>
    /// <param name="sql">Definition.</param>
    /// <param name="start">First character.</param>
    /// <returns>Whether a quote follows the letter.</returns>
    private static bool IsNational(string sql, int start) => sql[start] is 'N' or 'n' && start + 1 < sql.Length && sql[start + 1] is '\'';

    /// <summary>Recognizes the characters of words and numbers.</summary>
    /// <param name="character">Input character.</param>
    /// <returns>Whether it belongs to a word.</returns>
    private static bool IsWord(char character) => char.IsLetterOrDigit(character) || character is '_' or '$';

    /// <summary>Finds the end of a word.</summary>
    /// <param name="sql">Definition.</param>
    /// <param name="start">First character.</param>
    /// <returns>Offset after the word.</returns>
    private static int WordEnd(string sql, int start)
    {
        var end = start + 1;
        while (end < sql.Length && IsWord(sql[end]))
        {
            end++;
        }

        return end;
    }

    /// <summary>Finds the end of quoted text, in which a doubled quote stands for itself.</summary>
    /// <param name="sql">Definition.</param>
    /// <param name="start">Opening quote.</param>
    /// <param name="closing">Closing quote.</param>
    /// <returns>Offset after the closing quote.</returns>
    private static int QuoteEnd(string sql, int start, char closing)
    {
        for (var index = start + 1; index < sql.Length; index++)
        {
            if (sql[index] != closing)
            {
                continue;
            }

            if (index + 1 == sql.Length || sql[index + 1] != closing)
            {
                return index + 1;
            }

            index++;
        }

        return sql.Length;
    }

    /// <summary>Finds the end of a comment.</summary>
    /// <param name="sql">Definition.</param>
    /// <param name="start">First character.</param>
    /// <returns>Offset after the comment, or the start when there is none.</returns>
    private static int CommentEnd(string sql, int start)
    {
        var rest = sql.AsSpan(start);
        var isLine = rest.StartsWith("--", StringComparison.Ordinal);
        if (!isLine && !rest.StartsWith("/*", StringComparison.Ordinal))
        {
            return start;
        }

        var end = isLine ? rest.IndexOf('\n') : rest[CommentLength..].IndexOf("*/", StringComparison.Ordinal);
        if (end < 0)
        {
            return sql.Length;
        }

        return start + end + (isLine ? 1 : CommentLength + CommentLength);
    }

    /// <summary>Removes quotes from a name.</summary>
    /// <param name="sql">Definition.</param>
    /// <param name="start">Opening quote.</param>
    /// <param name="end">Offset after the closing quote.</param>
    /// <returns>The exact name.</returns>
    private static string Unquote(string sql, int start, int end)
    {
        var closing = sql[start] is '[' ? ']' : sql[start];
        return sql[(start + 1)..Math.Max(start + 1, end - 1)].Replace($"{closing}{closing}", closing.ToString(), StringComparison.Ordinal);
    }

    /// <summary>Measures how a token changes the nesting.</summary>
    /// <returns>One for an opening and minus one for a closing parenthesis.</returns>
    private int Depth()
    {
        const int none = 0;
        return Kind is not StoredTokenKind.Symbol ? none : Text switch { Open => 1, Close => -1, _ => none };
    }
}
