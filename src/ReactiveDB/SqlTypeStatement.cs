// Copyright (c) 2019-2026 Chris Pulman and contributors. All rights reserved.
// Chris Pulman and contributors licenses this file to you under the MIT license.
// See the LICENSE file in the project root for full license information.

using System.Text.RegularExpressions;

namespace ReactiveDB;

/// <summary>Recognizes named type definitions without rewriting their declaration text.</summary>
internal static class SqlTypeStatement
{
    /// <summary>One plain or quoted identifier component.</summary>
    private const string Part = "(?:\"\\w+\"|\\w+)";

    /// <summary>Creation and removal grammar, preserving string literals in enum declarations.</summary>
    private static readonly Regex Statement = new(
        @"\A\s*(?:CREATE\s+TYPE\s+(?:IF\s+NOT\s+(?<preserve>EXISTS)\s+)?(?<name>" + Part + @"(?:\s*\.\s*" + Part + @"){0,2})\s+AS\s+(?<body>(?:[^;']|'(?:[^']|'')*')+)"
        + @"|(?<drop>DROP)\s+TYPE\s+(?:IF\s+(?<optional>EXISTS)\s+)?(?<name>" + Part + @"(?:\s*\.\s*" + Part + @"){0,2})(?:\s+(?:(?<cascade>CASCADE)|RESTRICT))?)\s*;?\s*\z",
        RegexOptions.IgnoreCase | RegexOptions.CultureInvariant | RegexOptions.NonBacktracking,
        TimeSpan.FromSeconds(1));

    /// <summary>Matches a complete type statement.</summary>
    /// <param name="sql">SQL text.</param>
    /// <returns>Successful match, or null for other grammar.</returns>
    internal static Match? Match(string sql)
    {
        var text = sql.AsSpan().TrimStart();
        if (!text.StartsWith("CREATE", StringComparison.OrdinalIgnoreCase) && !text.StartsWith("DROP", StringComparison.OrdinalIgnoreCase))
        {
            return null;
        }

        var match = Statement.Match(sql.TrimEnd());
        return match.Success ? match : null;
    }
}
