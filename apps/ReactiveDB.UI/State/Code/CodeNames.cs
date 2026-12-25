// Copyright (c) 2019-2026 Chris Pulman and contributors. All rights reserved.
// Chris Pulman and contributors licenses this file to you under the MIT license.
// See the LICENSE file in the project root for full license information.

namespace ReactiveDB.UI.State.Code;

/// <summary>Reads names from tokens.</summary>
internal static class CodeNames
{
    /// <summary>Removes quotes around a name.</summary>
    /// <param name="name">Name as it is written.</param>
    /// <returns>The name in the catalog.</returns>
    internal static string Unquote(ReadOnlySpan<char> name)
    {
        if (name.Length < 1 + 1 || name[0] is not ('"' or '`' or '['))
        {
            return name.ToString();
        }

        var closing = name[0] is '[' ? "]" : name[..1].ToString();
        var end = name[^1] == closing[0] ? name.Length - 1 : name.Length;
        return name[1..end].ToString().Replace(closing + closing, closing, StringComparison.Ordinal);
    }

    /// <summary>Reports whether a token can be a name.</summary>
    /// <param name="token">Token.</param>
    /// <returns>Whether it is a word or quoted name.</returns>
    internal static bool IsName(CodeToken token) => token.Kind is CodeTokenKind.Word or CodeTokenKind.Name or CodeTokenKind.Function or CodeTokenKind.Type;

    /// <summary>Reads a name with its schema and database.</summary>
    /// <param name="tokens">Tokens of a statement.</param>
    /// <param name="text">Text of the tokens.</param>
    /// <param name="index">First token. Receives the token after the name.</param>
    /// <returns>Parts from the largest to the smallest one, or an empty list.</returns>
    internal static List<string> Read(IReadOnlyList<CodeToken> tokens, string text, ref int index)
    {
        var parts = new List<string>();
        while (index < tokens.Count && (IsName(tokens[index]) || (parts.Count > 0 && tokens[index].Kind is CodeTokenKind.Keyword)))
        {
            parts.Add(Unquote(tokens[index].In(text)));
            index++;
            if (index >= tokens.Count || !tokens[index].Is(text, "."))
            {
                break;
            }

            index++;
        }

        return parts;
    }
}
