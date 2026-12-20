// Copyright (c) 2019-2026 Chris Pulman and contributors. All rights reserved.
// Chris Pulman and contributors licenses this file to you under the MIT license.
// See the LICENSE file in the project root for full license information.

using System.Text.RegularExpressions;

namespace ReactiveDB;

/// <summary>Finds the parameter scope following a bracketed projection.</summary>
internal static class SqlComprehension
{
    /// <summary>Declaration of the element and optional one-based position.</summary>
    internal static readonly Regex Header = new(
        @"\AFOR\s+(?<args>[a-z_]\w*(?:\s*,\s*[a-z_]\w*)?)\s+IN\b",
        RegexOptions.IgnoreCase | RegexOptions.CultureInvariant | RegexOptions.NonBacktracking,
        TimeSpan.FromSeconds(1));

    /// <summary>Skips quoted strings as single tokens and tracks nested arguments and lists.</summary>
    private static readonly Regex Delimiters = new(
        @"'(?:[^']|'')*'|""(?:[^""]|"""")*""|[\[\](),]|\bFOR\b",
        RegexOptions.IgnoreCase | RegexOptions.CultureInvariant | RegexOptions.NonBacktracking,
        TimeSpan.FromSeconds(1));

    /// <summary>Looks for a top-level FOR before the first list separator.</summary>
    /// <param name="body">Text immediately after the opening bracket.</param>
    /// <returns>Offset of the declaration or a negative value for a list constructor.</returns>
    internal static int Find(ReadOnlySpan<char> body)
    {
        if (!body.Contains("FOR", StringComparison.OrdinalIgnoreCase))
        {
            return -1;
        }

        var depth = 0;
        foreach (var token in Delimiters.EnumerateMatches(body))
        {
            var symbol = body[token.Index];
            if (depth == 0)
            {
                if (symbol is ']' or ',')
                {
                    return -1;
                }

                if (token.Index > 0 && symbol is 'F' or 'f')
                {
                    return token.Index;
                }
            }

            depth += Change(symbol);
        }

        return -1;

        static int Change(char symbol) => symbol is '(' or '[' ? 1 : Closing(symbol);

        static int Closing(char symbol) => symbol is ')' or ']' ? -1 : 0;
    }
}
