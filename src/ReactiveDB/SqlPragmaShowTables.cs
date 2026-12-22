// Copyright (c) 2019-2026 Chris Pulman and contributors. All rights reserved.
// Chris Pulman and contributors licenses this file to you under the MIT license.
// See the LICENSE file in the project root for full license information.

using System.Text.RegularExpressions;

namespace ReactiveDB;

/// <summary>Normalizes table-listing administration commands to pinned catalog discovery.</summary>
internal static class SqlPragmaShowTables
{
    /// <summary>Recognizes only supported no-argument table discovery commands.</summary>
    private static readonly Regex Command = new(
        @"\A\s*PRAGMA\s+(?<name>show_tables(?:_expanded)?|database_list|version|platform)\s*(?:\(\s*\))?\s*;?\s*\z",
        RegexOptions.IgnoreCase | RegexOptions.CultureInvariant | RegexOptions.NonBacktracking,
        TimeSpan.FromSeconds(1));

    /// <summary>Reuses ordinary table discovery without interpreting arguments as SQL.</summary>
    /// <param name="sql">Incoming statement.</param>
    /// <returns>The equivalent discovery command, or the original statement.</returns>
    internal static string Normalize(string sql)
    {
        if (!sql.AsSpan().TrimStart().StartsWith("PRAGMA", StringComparison.OrdinalIgnoreCase))
        {
            return sql;
        }

        var match = Command.Match(sql);
        if (!match.Success)
        {
            return sql;
        }

        var name = match.Groups["name"].Value;
        if (!name.StartsWith("show_tables", StringComparison.OrdinalIgnoreCase))
        {
            return $"SELECT * FROM pragma_{name.ToLowerInvariant()}()";
        }

        return name.EndsWith("_expanded", StringComparison.OrdinalIgnoreCase)
            ? "SHOW ALL TABLES"
            : "SHOW TABLES";
    }
}
