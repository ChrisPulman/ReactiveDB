// Copyright (c) 2019-2026 Chris Pulman and contributors. All rights reserved.
// Chris Pulman and contributors licenses this file to you under the MIT license.
// See the LICENSE file in the project root for full license information.

namespace ReactiveDB;

/// <summary>Separates a balanced prepared type list from its SQL template.</summary>
internal static class SqlPreparedDeclaration
{
    /// <summary>Reads an optional nested type list followed by the AS keyword and SQL body.</summary>
    /// <param name="text">Declaration following the prepared statement name.</param>
    /// <returns>SQL body and optional complete type-list contents.</returns>
    /// <exception cref="FormatException">Parentheses or the AS clause are malformed.</exception>
    internal static (string Body, string? Types) Read(string text)
    {
        var remaining = text.AsSpan().Trim();
        string? types = null;
        if (remaining.StartsWith("(", StringComparison.Ordinal))
        {
            var close = SqlNesting.Close(remaining, 1);
            types = remaining[1..close].ToString();
            remaining = remaining[(close + 1)..].TrimStart();
        }

        const int keywordLength = 2;
        if (remaining.Length <= keywordLength || !remaining.StartsWith("AS", StringComparison.OrdinalIgnoreCase) || !char.IsWhiteSpace(remaining[keywordLength]))
        {
            throw new FormatException("Expected AS and a SQL body after the prepared type declaration.");
        }

        return (remaining[keywordLength..].Trim().ToString(), types);
    }
}
