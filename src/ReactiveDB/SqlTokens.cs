// Copyright (c) 2019-2026 Chris Pulman and contributors. All rights reserved.
// Chris Pulman and contributors licenses this file to you under the MIT license.
// See the LICENSE file in the project root for full license information.

using System.Globalization;
using System.Runtime.CompilerServices;
using System.Text;

namespace ReactiveDB;

/// <summary>Splits comment-free SQL into tokens and applies span edits.</summary>
internal static class SqlTokens
{
    /// <summary>Splits SQL into tokens followed by an empty end marker.</summary>
    /// <param name="sql">Comment-free SQL.</param>
    /// <returns>Tokens in order.</returns>
    internal static List<SqlToken> Tokenize(string sql)
    {
        var tokens = new List<SqlToken>();
        Tokenize(sql, tokens);
        return tokens;
    }

    /// <summary>Reuses a statement-local buffer for another tokenization pass.</summary>
    /// <param name="sql">Comment-free SQL.</param>
    /// <param name="tokens">Destination buffer replaced with the tokens and end marker.</param>
    internal static void Tokenize(string sql, List<SqlToken> tokens)
    {
        tokens.Clear();
        var index = 0;
        while (index < sql.Length)
        {
            var start = index;
            if (char.IsWhiteSpace(sql[index]))
            {
                index++;
                continue;
            }

            var kind = Classify(sql[index]);
            index = kind switch
            {
                SqlTokenKind.Quoted or SqlTokenKind.Text => SkipQuoted(sql, index),
                SqlTokenKind.Word => SkipWord(sql, index),
                _ => index + 1,
            };
            tokens.Add(new(start, index - start, kind));
        }

        tokens.Add(new(sql.Length, 0, SqlTokenKind.Other));
    }

    /// <summary>Reads the text of one token.</summary>
    /// <param name="sql">Source text.</param>
    /// <param name="token">Token.</param>
    /// <returns>Token text.</returns>
    [MethodImpl(MethodImplOptions.AggressiveInlining)]
    internal static string Text(string sql, SqlToken token) => sql.Substring(token.Start, token.Length);

    /// <summary>Reads the upper-case text of one token.</summary>
    /// <param name="sql">Source text.</param>
    /// <param name="token">Token.</param>
    /// <returns>Upper-case token text.</returns>
    [MethodImpl(MethodImplOptions.AggressiveInlining)]
    internal static string Upper(string sql, SqlToken token) => Text(sql, token).ToUpperInvariant();

    /// <summary>Finds the parenthesis closing an opening parenthesis.</summary>
    /// <param name="tokens">Tokens.</param>
    /// <param name="open">Opening parenthesis.</param>
    /// <returns>Closing token index, or minus one when it is not closed.</returns>
    internal static int Matching(List<SqlToken> tokens, int open)
    {
        var depth = 0;
        for (var index = open; index < tokens.Count; index++)
        {
            depth += Depth(tokens[index].Kind);
            if (depth == 0)
            {
                return index;
            }
        }

        return -1;
    }

    /// <summary>Gets the nesting change of a token.</summary>
    /// <param name="kind">Token category.</param>
    /// <returns>One for an opening parenthesis, minus one for a closing one, otherwise zero.</returns>
    internal static int Depth(SqlTokenKind kind) => kind switch
    {
        SqlTokenKind.Open => 1,
        SqlTokenKind.Close => -1,
        _ => 0,
    };

    /// <summary>Applies non-overlapping edits in source order.</summary>
    /// <param name="sql">Original text.</param>
    /// <param name="edits">Replacements in ascending position.</param>
    /// <returns>Edited text.</returns>
    internal static string Apply(string sql, List<SqlEdit> edits)
    {
        if (edits.Count == 0)
        {
            return sql;
        }

        if (edits.Count == 1)
        {
            var edit = edits[0];
            return string.Concat(sql.AsSpan(0, edit.Start), edit.Text, sql.AsSpan(edit.Start + edit.Length));
        }

        var builder = new StringBuilder(sql.Length);
        var position = 0;
        foreach (var edit in edits)
        {
            _ = builder.Append(sql, position, edit.Start - position).Append(edit.Text);
            position = edit.Start + edit.Length;
        }

        return builder.Append(sql, position, sql.Length - position).ToString();
    }

    /// <summary>Classifies the first character of a token.</summary>
    /// <param name="c">Character.</param>
    /// <returns>Token category.</returns>
    private static SqlTokenKind Classify(char c) => c switch
    {
        '\'' => SqlTokenKind.Text,
        '"' => SqlTokenKind.Quoted,
        '.' => SqlTokenKind.Dot,
        '(' => SqlTokenKind.Open,
        ')' => SqlTokenKind.Close,
        ',' => SqlTokenKind.Comma,
        _ when IsWord(c) => SqlTokenKind.Word,
        _ => SqlTokenKind.Other,
    };

    /// <summary>Skips a quoted constant or identifier, including doubled quotes.</summary>
    /// <param name="sql">Source text.</param>
    /// <param name="index">Opening quote.</param>
    /// <returns>Index after the closing quote, or the end of an unterminated quote.</returns>
    private static int SkipQuoted(string sql, int index)
    {
        var quote = sql[index];
        index++;
        while (index < sql.Length)
        {
            var current = sql[index];
            index++;
            if (current != quote)
            {
                continue;
            }

            if (index == sql.Length || sql[index] != quote)
            {
                return index;
            }

            index++;
        }

        return index;
    }

    /// <summary>Skips identifier characters.</summary>
    /// <param name="sql">Source text.</param>
    /// <param name="index">First character.</param>
    /// <returns>Index after the word.</returns>
    private static int SkipWord(string sql, int index)
    {
        do
        {
            index++;
        }
        while (index < sql.Length && IsWord(sql[index]));

        return index;
    }

    /// <summary>Tests whether a character continues an identifier.</summary>
    /// <param name="c">Character.</param>
    /// <returns>Whether the character is a letter, digit or connector punctuation.</returns>
    private static bool IsWord(char c) => char.IsLetterOrDigit(c) || CharUnicodeInfo.GetUnicodeCategory(c) == UnicodeCategory.ConnectorPunctuation;
}
