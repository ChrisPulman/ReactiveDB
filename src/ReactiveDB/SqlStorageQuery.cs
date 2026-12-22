// Copyright (c) 2019-2026 Chris Pulman and contributors. All rights reserved.
// Chris Pulman and contributors licenses this file to you under the MIT license.
// See the LICENSE file in the project root for full license information.

using System.Text.RegularExpressions;

namespace ReactiveDB;

/// <summary>Normalizes read-only storage commands and query sources.</summary>
internal static class SqlStorageQuery
{
    /// <summary>Recognizes a complete storage summary command.</summary>
    private static readonly Regex Command = new(
        @"\A\s*PRAGMA\s+(?<name>database_size|metadata_info)\s*(?:\(\s*\))?\s*;?\s*\z",
        RegexOptions.IgnoreCase | RegexOptions.CultureInvariant | RegexOptions.NonBacktracking,
        TimeSpan.FromSeconds(1));

    /// <summary>Recognizes storage functions outside quoted SQL.</summary>
    private static readonly Regex Relation = new(
        """'(?:[^']|'')*'|"(?:[^"]|"")*"|`(?:[^`]|``)*`|\[(?:[^\]]|\]\])*\]|(?<source>\b(?:FROM|JOIN))\s+"""
        + @"(?:(?<name>pragma_(?:database_size|metadata_info))|reactivedb_database_size)\s*\(\s*\)",
        RegexOptions.IgnoreCase | RegexOptions.CultureInvariant | RegexOptions.NonBacktracking,
        TimeSpan.FromSeconds(1));

    /// <summary>Skips preparation for ordinary queries.</summary>
    /// <param name="sql">Statement text.</param>
    /// <returns>Whether storage metadata may be referenced.</returns>
    internal static bool Applies(string sql) =>
        sql.Contains("storage_info", StringComparison.OrdinalIgnoreCase)
        || sql.Contains("database_size", StringComparison.OrdinalIgnoreCase)
        || sql.Contains("metadata_info", StringComparison.OrdinalIgnoreCase);

    /// <summary>Rewrites recognized sources without executing an argument as SQL.</summary>
    /// <param name="sql">Statement text.</param>
    /// <param name="resolve">Statement resolver.</param>
    /// <returns>Bound query text and resolver.</returns>
    internal static (string Sql, Func<string, ISqlSource> Resolve) Prepare(string sql, Func<string, ISqlSource> resolve)
    {
        sql = SqlComments.Normalize(sql).TrimEnd();
        var command = Command.Match(sql);
        if (command.Success)
        {
            sql = $"SELECT * FROM pragma_{command.Groups["name"].Value}()";
        }

        sql = Relation.Replace(sql, static match =>
        {
            if (!match.Groups["source"].Success)
            {
                return match.Value;
            }

            var name = match.Groups["name"];
            return $"{match.Groups["source"].Value} information_schema.{(name.Success ? name.Value : "storage_bytes")}";
        });
        return sql.Contains("storage_info", StringComparison.OrdinalIgnoreCase) ? SqlStorageInfo.Prepare(sql, resolve) : (sql, resolve);
    }
}
