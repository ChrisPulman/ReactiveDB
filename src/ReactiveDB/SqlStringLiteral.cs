// Copyright (c) 2019-2026 Chris Pulman and contributors. All rights reserved.
// Chris Pulman and contributors licenses this file to you under the MIT license.
// See the LICENSE file in the project root for full license information.

using System.Text;

namespace ReactiveDB;

/// <summary>Recognizes and decodes newline-separated SQL string segments.</summary>
internal static class SqlStringLiteral
{
    /// <summary>Single-quoted strings joined by whitespace containing a line break.</summary>
    internal const string Pattern = @"'(?:[^']|'')*'(?:\s*[\r\n]\s*'(?:[^']|'')*')*";

    /// <summary>Width of a doubled single quote escape.</summary>
    private const int EscapeWidth = 2;

    /// <summary>Decodes a validated literal without copying separators into its value.</summary>
    /// <param name="token">Complete recognized string token.</param>
    /// <returns>Unescaped concatenated text.</returns>
    internal static string Read(ReadOnlySpan<char> token)
    {
        var end = End(token);
        if (end == token.Length)
        {
            return token[1..^1].ToString().Replace("''", "'", StringComparison.Ordinal);
        }

        var result = new StringBuilder(token.Length);
        while (true)
        {
            _ = result.Append(token[1..(end - 1)].ToString().Replace("''", "'", StringComparison.Ordinal));
            token = token[end..].TrimStart();
            if (token.IsEmpty)
            {
                return result.ToString();
            }

            end = End(token);
        }
    }

    /// <summary>Finds the end of one validated segment, respecting doubled quotes.</summary>
    /// <param name="token">Input beginning with a single quote.</param>
    /// <returns>Position following the closing quote.</returns>
    private static int End(ReadOnlySpan<char> token)
    {
        var index = 1;
        while (true)
        {
            if (token[index] != '\'')
            {
                index++;
                continue;
            }

            if (index + 1 == token.Length || token[index + 1] != '\'')
            {
                return index + 1;
            }

            index += EscapeWidth;
        }
    }
}
