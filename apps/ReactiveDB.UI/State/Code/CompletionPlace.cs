// Copyright (c) 2019-2026 Chris Pulman and contributors. All rights reserved.
// Chris Pulman and contributors licenses this file to you under the MIT license.
// See the LICENSE file in the project root for full license information.

namespace ReactiveDB.UI.State.Code;

/// <summary>What surrounds a place at which a name or word is written.</summary>
/// <param name="Start">Place of the typed letters.</param>
/// <param name="Prefix">Typed letters without quotes.</param>
/// <param name="Qualifier">Names before a dot, or an empty list.</param>
/// <param name="Before">Word that decides what follows, in capital letters, or null at the start of a statement.</param>
internal sealed record CompletionPlace(int Start, string Prefix, IReadOnlyList<string> Qualifier, string? Before)
{
    /// <summary>Gets the place of the table whose columns are listed in parentheses, or null.</summary>
    internal int? Target { get; private init; }

    /// <summary>Gets the start of the whole name with its qualifier.</summary>
    internal int NameStart { get; private init; }

    /// <summary>Gets the end of the word or symbol before the place, or -1 at the start of a statement and after a dot.</summary>
    internal int Previous { get; private init; }

    /// <summary>Gets a value indicating whether a new name is written, for which nothing can be proposed.</summary>
    internal bool IsName { get; private init; }

    /// <summary>Gets a value indicating whether rows are read.</summary>
    internal bool IsRead => Before is "JOIN" or "FROM";

    /// <summary>Examines a place.</summary>
    /// <param name="excerpt">Statement.</param>
    /// <returns>The place.</returns>
    internal static CompletionPlace Find(CodeExcerpt excerpt)
    {
        var (tokens, text, offset) = (excerpt.Tokens, excerpt.Text, excerpt.Offset);
        var index = tokens.FindLastIndex(token => token.Start < offset);
        var (start, prefix) = (offset, string.Empty);
        if (index >= 0 && tokens[index].End >= offset && IsLetters(tokens[index]))
        {
            start = tokens[index].Start;
            prefix = CodeNames.Unquote(text.AsSpan(start, offset - start)).TrimStart('"', '`', '[');
            index--;
        }

        var isNumber = End(tokens, index) == offset && tokens[index].Kind is CodeTokenKind.Number or CodeTokenKind.Parameter;
        var qualifier = Qualify(tokens, text, ref index);
        var before = Decide(tokens, text, index);
        return new(start, prefix, qualifier, before)
        {
            Target = qualifier.Count == 0 ? FindTarget(tokens, text, index) : null,
            NameStart = qualifier.Count == 0 ? start : tokens[index + 1].Start,
            Previous = qualifier.Count == 0 ? End(tokens, index) : -1,
            IsName = isNumber || before is "AS",
        };
    }

    /// <summary>Finds the end of a token.</summary>
    /// <param name="tokens">Tokens.</param>
    /// <param name="index">Token, or -1 before the first one.</param>
    /// <returns>The place after it, or -1.</returns>
    private static int End(List<CodeToken> tokens, int index) => index < 0 ? -1 : tokens[index].End;

    /// <summary>Reports whether a token is being written as a name or word.</summary>
    /// <param name="token">Token.</param>
    /// <returns>Whether it consists of letters.</returns>
    private static bool IsLetters(CodeToken token) => token.Kind is CodeTokenKind.Keyword || CodeNames.IsName(token);

    /// <summary>Reads the names before a dot.</summary>
    /// <param name="tokens">Tokens.</param>
    /// <param name="text">Statement.</param>
    /// <param name="index">Token before the typed letters. Receives the token before the names.</param>
    /// <returns>The names, the largest part first.</returns>
    private static List<string> Qualify(List<CodeToken> tokens, string text, ref int index)
    {
        var names = new List<string>();
        while (index > 0 && tokens[index].Is(text, ".") && IsLetters(tokens[index - 1]))
        {
            names.Insert(0, CodeNames.Unquote(tokens[index - 1].In(text)));
            index -= 1 + 1;
        }

        return names;
    }

    /// <summary>Finds the word that decides what follows.</summary>
    /// <param name="tokens">Tokens.</param>
    /// <param name="text">Statement.</param>
    /// <param name="index">Token before the place.</param>
    /// <returns>The word in capital letters. A comma after FROM stands for FROM, and other symbols and names for themselves.</returns>
    private static string? Decide(List<CodeToken> tokens, string text, int index)
    {
        if (index < 0)
        {
            return null;
        }

        var token = tokens[index];
        return token.Is(text, ",") ? DecideList(tokens, text, index) : token.In(text).ToString().ToUpperInvariant();
    }

    /// <summary>Finds the word before a list.</summary>
    /// <param name="tokens">Tokens.</param>
    /// <param name="text">Statement.</param>
    /// <param name="index">Comma of the list.</param>
    /// <returns>FROM for a list of tables, and a comma for others.</returns>
    private static string DecideList(List<CodeToken> tokens, string text, int index)
    {
        const string list = ",";
        const string from = "FROM";
        var depth = 0;
        for (var other = index - 1; other >= 0 && depth >= 0; other--)
        {
            var token = tokens[other];
            depth += token.Is(text, ")") ? 1 : 0;
            depth -= token.Is(text, "(") ? 1 : 0;
            if (depth == 0 && token.Kind is CodeTokenKind.Keyword && !token.Is(text, "AS"))
            {
                return token.Is(text, from) ? from : list;
            }
        }

        return list;
    }

    /// <summary>Finds the table whose columns are listed at a place, such as after INSERT INTO or CREATE INDEX.</summary>
    /// <param name="tokens">Tokens.</param>
    /// <param name="text">Statement.</param>
    /// <param name="index">Token before the place.</param>
    /// <returns>Place of its name, or null.</returns>
    private static int? FindTarget(List<CodeToken> tokens, string text, int index)
    {
        while (index >= 0 && !tokens[index].Is(text, "("))
        {
            if (!tokens[index].Is(text, ",") && !CodeNames.IsName(tokens[index]))
            {
                return null;
            }

            index--;
        }

        index--;
        while (index > 0 && tokens[index - 1].Is(text, "."))
        {
            index -= 1 + 1;
        }

        return index > 0 && CodeNames.IsName(tokens[index]) && tokens[index - 1].Is(text, "INTO") ? tokens[index].Start : null;
    }
}
