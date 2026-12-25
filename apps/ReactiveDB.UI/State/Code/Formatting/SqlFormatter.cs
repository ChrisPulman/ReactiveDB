// Copyright (c) 2019-2026 Chris Pulman and contributors. All rights reserved.
// Chris Pulman and contributors licenses this file to you under the MIT license.
// See the LICENSE file in the project root for full license information.

using System.Text;
using ReactiveDB.UI.Data.Native;

namespace ReactiveDB.UI.State.Code.Formatting;

/// <summary>Arranges SQL over lines. Only the space between words and symbols changes, so that the meaning stays the same.</summary>
internal static class SqlFormatter
{
    /// <summary>Statements that are arranged. Others, such as routines, keep their text.</summary>
    private static readonly HashSet<string>.AlternateLookup<ReadOnlySpan<char>> Known = NativeWords.Lookup("SELECT", "WITH", "INSERT", "UPDATE", "DELETE", "MERGE", "VALUES", "EXPLAIN");

    /// <summary>Objects whose definitions are arranged.</summary>
    private static readonly HashSet<string>.AlternateLookup<ReadOnlySpan<char>> Defined = NativeWords.Lookup("TABLE", "VIEW");

    /// <summary>Arranges a script.</summary>
    /// <param name="syntax">Language.</param>
    /// <param name="text">Script.</param>
    /// <returns>The arranged script, or the same text when nothing can be arranged.</returns>
    internal static string Format(CodeSyntax syntax, string text)
    {
        var result = new StringBuilder(text.Length);
        var end = 0;
        foreach (var statement in CodeStatements.Split(syntax, text))
        {
            AddGap(result, text[end..statement.Start]);
            var sql = text[statement.Start..statement.End];
            _ = result.Append(FormatStatement(syntax, sql));
            end = statement.End;
        }

        return result.Append(text.AsSpan(end)).ToString();
    }

    /// <summary>Counts the characters that are not blank before a place.</summary>
    /// <param name="text">Text.</param>
    /// <param name="offset">Place.</param>
    /// <returns>The number, which stays equal when a script is arranged.</returns>
    internal static int Written(string text, int offset)
    {
        var count = 0;
        foreach (var character in text.AsSpan(0, offset))
        {
            count += char.IsWhiteSpace(character) ? 0 : 1;
        }

        return count;
    }

    /// <summary>Finds the place after a number of characters that are not blank.</summary>
    /// <param name="text">Text.</param>
    /// <param name="written">Characters to pass.</param>
    /// <returns>The place.</returns>
    internal static int Place(string text, int written)
    {
        var offset = 0;
        while (written > 0 && offset < text.Length)
        {
            written -= char.IsWhiteSpace(text[offset]) ? 0 : 1;
            offset++;
        }

        return offset;
    }

    /// <summary>Adds the text between two statements. A blank line divides them unless something else stands there.</summary>
    /// <param name="result">Destination.</param>
    /// <param name="gap">Text between the statements.</param>
    private static void AddGap(StringBuilder result, string gap)
    {
        if (!string.IsNullOrWhiteSpace(gap))
        {
            _ = result.Append(gap);
        }
        else if (result.Length != 0)
        {
            _ = result.Append(CodeText.Break).Append(CodeText.Break);
        }
    }

    /// <summary>Arranges a statement.</summary>
    /// <param name="syntax">Language.</param>
    /// <param name="sql">Statement.</param>
    /// <returns>The arranged statement.</returns>
    private static string FormatStatement(CodeSyntax syntax, string sql)
    {
        var tokens = Read(syntax, sql);
        if (!IsKnown(tokens, sql))
        {
            return sql;
        }

        var formatted = new SqlArranger(sql, tokens).Arrange();
        return IsEqual(sql, tokens, formatted, Read(syntax, formatted)) ? formatted : sql;
    }

    /// <summary>Reads every token, also comments.</summary>
    /// <param name="syntax">Language.</param>
    /// <param name="sql">Statement.</param>
    /// <returns>The tokens.</returns>
    private static List<CodeToken> Read(CodeSyntax syntax, string sql)
    {
        var tokens = new List<CodeToken>();
        var scanner = new CodeScanner(syntax, sql);
        while (scanner.MoveNext())
        {
            tokens.Add(scanner.Current);
        }

        return tokens;
    }

    /// <summary>Reports whether the structure of a statement is understood.</summary>
    /// <param name="tokens">Tokens.</param>
    /// <param name="sql">Statement.</param>
    /// <returns>Whether it can be arranged.</returns>
    private static bool IsKnown(List<CodeToken> tokens, string sql)
    {
        const string create = "CREATE";
        const int definition = 6;
        var first = tokens.FindIndex(static token => token.Kind is not CodeTokenKind.Comment);
        if (first < 0)
        {
            return false;
        }

        if (!tokens[first].Is(sql, create))
        {
            return tokens[first].Is(sql, "(") || Known.Contains(tokens[first].In(sql));
        }

        // CREATE is followed by a few words such as OR REPLACE TEMPORARY before the kind of the object.
        for (var index = first + 1; index < Math.Min(tokens.Count, first + definition); index++)
        {
            if (tokens[index].Kind is CodeTokenKind.Keyword or CodeTokenKind.Type or CodeTokenKind.Word && Defined.Contains(tokens[index].In(sql)))
            {
                return true;
            }
        }

        return false;
    }

    /// <summary>Compares the tokens of two texts.</summary>
    /// <param name="left">First text.</param>
    /// <param name="leftTokens">Its tokens.</param>
    /// <param name="right">Arranged text.</param>
    /// <param name="rightTokens">Tokens of the arranged text.</param>
    /// <returns>Whether both have the same words and symbols, and symbols that belong together stayed together.</returns>
    private static bool IsEqual(string left, List<CodeToken> leftTokens, string right, List<CodeToken> rightTokens)
    {
        if (leftTokens.Count != rightTokens.Count)
        {
            return false;
        }

        for (var index = 0; index < leftTokens.Count; index++)
        {
            if (!leftTokens[index].In(left).SequenceEqual(rightTokens[index].In(right)) || leftTokens[index].Kind != rightTokens[index].Kind)
            {
                return false;
            }
        }

        return true;
    }
}
