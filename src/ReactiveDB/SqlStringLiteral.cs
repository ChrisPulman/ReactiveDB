// Copyright (c) 2019-2026 Chris Pulman and contributors. All rights reserved.
// Chris Pulman and contributors licenses this file to you under the MIT license.
// See the LICENSE file in the project root for full license information.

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
        var body = token[1..^1];
        var quote = body.IndexOf('\'');
        if (quote < 0)
        {
            return body.ToString();
        }

        var length = body.Length;
        var remaining = body;
        do
        {
            remaining = remaining[quote..];
            var consumed = Separator(remaining);
            length -= consumed == EscapeWidth ? 1 : consumed;
            remaining = remaining[consumed..];
            quote = remaining.IndexOf('\'');
        }
        while (quote >= 0);

        return string.Create(length, body, static (destination, source) =>
        {
            var index = source.IndexOf('\'');
            while (index >= 0)
            {
                source[..index].CopyTo(destination);
                destination = destination[index..];
                source = source[index..];
                var consumed = Separator(source);
                if (consumed == EscapeWidth)
                {
                    destination[0] = '\'';
                    destination = destination[1..];
                }

                source = source[consumed..];
                index = source.IndexOf('\'');
            }

            source.CopyTo(destination);
        });
    }

    /// <summary>Measures a doubled apostrophe or a closing quote, separator and opening quote.</summary>
    /// <param name="source">Validated body starting at the first quote.</param>
    /// <returns>Number of source characters to consume.</returns>
    private static int Separator(ReadOnlySpan<char> source) => source[1..].IndexOf('\'') + EscapeWidth;
}
