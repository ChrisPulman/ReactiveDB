// Copyright (c) 2019-2026 Chris Pulman and contributors. All rights reserved.
// Chris Pulman and contributors licenses this file to you under the MIT license.
// See the LICENSE file in the project root for full license information.

using ReactiveDB.UI.Data.Native;

namespace ReactiveDB.UI.State.Code;

/// <summary>Divides scripts into statements without losing their places.</summary>
internal static class CodeStatements
{
    /// <summary>Line that ends a batch of SQL Server.</summary>
    private const string Go = "GO";

    /// <summary>Objects whose definition contains statements.</summary>
    private static readonly HashSet<string>.AlternateLookup<ReadOnlySpan<char>> Routines = NativeWords.Lookup("TRIGGER", "FUNCTION", "PROCEDURE", "PROC", "EVENT");

    /// <summary>Objects whose definition contains one statement at most.</summary>
    private static readonly HashSet<string>.AlternateLookup<ReadOnlySpan<char>> Relations = NativeWords.Lookup("TABLE", "VIEW", "INDEX", "(", ";");

    /// <summary>Divides a script.</summary>
    /// <param name="syntax">Language.</param>
    /// <param name="text">Script.</param>
    /// <returns>Statements in order, without empty ones.</returns>
    internal static List<CodeStatement> Split(CodeSyntax syntax, string text)
    {
        var result = new List<CodeStatement>();
        if (syntax.Language is CodeLanguage.Plain)
        {
            AddPlain(result, text);
            return result;
        }

        var tokens = Tokens(syntax, text);
        var index = 0;
        while (index < tokens.Count)
        {
            if (tokens[index].Is(text, ";") || (syntax.Language is CodeLanguage.SqlServer && IsBatchEnd(tokens, index, text)))
            {
                index++;
                continue;
            }

            var first = index;
            index = Last(syntax.Language, tokens, text, first);
            result.Add(new(tokens[first].Start, tokens[index].End));
            index++;
        }

        return result;
    }

    /// <summary>Finds the statement at a place.</summary>
    /// <param name="statements">Statements of a script.</param>
    /// <param name="offset">Offset of the caret.</param>
    /// <param name="text">Script.</param>
    /// <returns>The statement around the caret or before it on the same line, otherwise the next one, the last one or null.</returns>
    internal static CodeStatement? At(IReadOnlyList<CodeStatement> statements, int offset, string text)
    {
        CodeStatement? before = null;
        foreach (var statement in statements)
        {
            if (statement.End < offset)
            {
                before = statement;
                continue;
            }

            // At the end of a line the finished statement is meant, not the next one that starts further below.
            var isAfter = statement.Start > offset && before is { } previous && !text.AsSpan(previous.End, offset - previous.End).Contains('\n');
            return isAfter ? before : statement;
        }

        return before;
    }

    /// <summary>Lists the tokens of a script except comments.</summary>
    /// <param name="syntax">Language.</param>
    /// <param name="text">Script.</param>
    /// <returns>Tokens in order.</returns>
    internal static List<CodeToken> Tokens(CodeSyntax syntax, string text)
    {
        var tokens = new List<CodeToken>();
        var scanner = new CodeScanner(syntax, text);
        while (scanner.MoveNext())
        {
            if (scanner.Current.Kind is not CodeTokenKind.Comment)
            {
                tokens.Add(scanner.Current);
            }
        }

        return tokens;
    }

    /// <summary>Adds the whole text as one statement.</summary>
    /// <param name="statements">Destination.</param>
    /// <param name="text">Text without SQL.</param>
    private static void AddPlain(List<CodeStatement> statements, string text)
    {
        var trimmed = text.AsSpan().TrimStart();
        if (trimmed.IsEmpty)
        {
            return;
        }

        var start = text.Length - trimmed.Length;
        statements.Add(new(start, start + trimmed.TrimEnd().Length));
    }

    /// <summary>Reports whether a token is the word GO alone on its line, optionally with a number.</summary>
    /// <param name="tokens">Tokens.</param>
    /// <param name="index">Token.</param>
    /// <param name="text">Script.</param>
    /// <returns>Whether a batch ends there.</returns>
    private static bool IsBatchEnd(List<CodeToken> tokens, int index, string text)
    {
        var isNumber = tokens[index].Kind is CodeTokenKind.Number && index > 0 && tokens[index - 1].Is(text, Go);
        var token = isNumber ? tokens[index - 1] : tokens[index];
        if (!token.Is(text, Go) || !CodeBlocks.StartsLine(token, text))
        {
            return false;
        }

        var after = text.AsSpan(token.End);
        var end = after.IndexOf('\n');
        var rest = (end < 0 ? after : after[..end]).Trim();
        return rest.IsEmpty || !rest.ContainsAnyExceptInRange('0', '9');
    }

    /// <summary>Finds the last token of a statement.</summary>
    /// <param name="language">Language.</param>
    /// <param name="tokens">Tokens.</param>
    /// <param name="text">Script.</param>
    /// <param name="first">First token of the statement.</param>
    /// <returns>The semicolon, or the last token before the next separator.</returns>
    private static int Last(CodeLanguage language, List<CodeToken> tokens, string text, int first)
    {
        var isServer = language is CodeLanguage.SqlServer;
        var isRoutine = language is not CodeLanguage.Native && IsRoutine(tokens, text, first);

        // The body of a SQL Server routine reaches to the end of its batch.
        var end = isServer && isRoutine ? string.Empty : ";";
        var blocks = new CodeBlocks(language, tokens, text) { IsCounting = isRoutine || isServer };
        for (var index = first; index < tokens.Count; index++)
        {
            if (isServer && IsBatchEnd(tokens, index, text))
            {
                return index - 1;
            }

            blocks.Read(index);
            if (blocks.Depth == 0 && tokens[index].Is(text, end))
            {
                return index;
            }
        }

        return tokens.Count - 1;
    }

    /// <summary>Reports whether a statement defines an object that contains statements.</summary>
    /// <param name="tokens">Tokens.</param>
    /// <param name="text">Script.</param>
    /// <param name="first">First token of the statement.</param>
    /// <returns>Whether its body can contain semicolons.</returns>
    private static bool IsRoutine(List<CodeToken> tokens, string text, int first)
    {
        if (!tokens[first].Is(text, "CREATE") && !tokens[first].Is(text, "ALTER"))
        {
            return false;
        }

        for (var index = first + 1; index < tokens.Count; index++)
        {
            var word = tokens[index].In(text);
            if (Routines.Contains(word) || Relations.Contains(word))
            {
                return Routines.Contains(word);
            }
        }

        return false;
    }
}
