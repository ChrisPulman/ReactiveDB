// Copyright (c) 2019-2026 Chris Pulman and contributors. All rights reserved.
// Chris Pulman and contributors licenses this file to you under the MIT license.
// See the LICENSE file in the project root for full license information.

using ReactiveDB.UI.Data.Schema;

namespace ReactiveDB.UI.State.Design;

/// <summary>Finds words in statements.</summary>
internal static class TokenSearch
{
    /// <summary>Moves to the next of some words outside parentheses.</summary>
    /// <param name="tokens">Tokens.</param>
    /// <param name="words">Words.</param>
    /// <returns>Whether the statement has one of the words.</returns>
    internal static bool Reach(ref SqlTokens tokens, params ReadOnlySpan<string> words)
    {
        while (tokens.MoveNext())
        {
            if (tokens.Depth == 0 && IsAny(ref tokens, words))
            {
                return true;
            }
        }

        return false;
    }

    /// <summary>Moves to the next token that is none of some words.</summary>
    /// <param name="tokens">Tokens.</param>
    /// <param name="words">Words to leave out.</param>
    /// <returns>Whether there is another token.</returns>
    internal static bool Skip(ref SqlTokens tokens, params ReadOnlySpan<string> words)
    {
        while (tokens.MoveNext())
        {
            if (!IsAny(ref tokens, words))
            {
                return true;
            }
        }

        return false;
    }

    /// <summary>Compares the current token with words.</summary>
    /// <param name="tokens">Tokens.</param>
    /// <param name="words">Words.</param>
    /// <returns>Whether it is one of them.</returns>
    private static bool IsAny(ref SqlTokens tokens, scoped ReadOnlySpan<string> words)
    {
        foreach (var word in words)
        {
            if (tokens.Is(word))
            {
                return true;
            }
        }

        return false;
    }
}
