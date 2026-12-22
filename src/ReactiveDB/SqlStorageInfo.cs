// Copyright (c) 2019-2026 Chris Pulman and contributors. All rights reserved.
// Chris Pulman and contributors licenses this file to you under the MIT license.
// See the LICENSE file in the project root for full license information.

using System.Text.RegularExpressions;

namespace ReactiveDB;

/// <summary>Normalizes storage metadata commands and query relations.</summary>
internal static class SqlStorageInfo
{
    /// <summary>Recognizes a storage metadata command.</summary>
    private static readonly Regex Command = new(
        @"\A\s*PRAGMA\s+storage_info\s*\(\s*(?:'(?<name>(?:[^']|'')*)'|(?<name>[A-Za-z_][A-Za-z0-9_]*))\s*\)\s*;?\s*\z",
        RegexOptions.IgnoreCase | RegexOptions.CultureInvariant | RegexOptions.NonBacktracking,
        TimeSpan.FromSeconds(1));

    /// <summary>Skips SQL literals and identifiers while locating metadata relations.</summary>
    private static readonly Regex Relation = new(
        "'(?:[^']|'')*'|\"(?:[^\"]|\"\")*\"|`(?:[^`]|``)*`|\\[(?:[^\\]]|\\]\\])*\\]|(?<source>\\b(?:FROM|JOIN))\\s+pragma_storage_info\\s*\\(\\s*'(?<name>(?:[^']|'')*)'\\s*(?:,\\s*(?:include_segment_info\\s*:=\\s*)?(?<detailed>true|false)\\s*)?\\)",
        RegexOptions.IgnoreCase | RegexOptions.CultureInvariant | RegexOptions.NonBacktracking,
        TimeSpan.FromSeconds(1));

    /// <summary>Resolves storage relations within the captured catalog.</summary>
    /// <param name="sql">Normalized SQL text.</param>
    /// <param name="resolve">Captured catalog resolver.</param>
    /// <returns>Rewritten SQL and its query-local resolver.</returns>
    internal static (string Sql, Func<string, ISqlSource> Resolve) Prepare(string sql, Func<string, ISqlSource> resolve)
    {
        var command = Command.Match(sql);
        if (command.Success)
        {
            sql = $"SELECT * FROM pragma_storage_info('{command.Groups["name"].Value}')";
        }

        var input = sql;
        var sources = new Dictionary<string, ISqlSource>(StringComparer.OrdinalIgnoreCase);
        var statement = Relation.Replace(input, Replace);
        return (statement, name => sources.TryGetValue(name, out var source) ? source : resolve(name));

        string Replace(Match match)
        {
            if (!match.Groups["name"].Success)
            {
                return match.Value;
            }

            var name = match.Groups["name"].Value.Replace("''", "'", StringComparison.Ordinal);
            var detailed = string.Equals(match.Groups["detailed"].Value, "true", StringComparison.OrdinalIgnoreCase);
            var candidate = sources.Count;
            var key = $"__storage_info_{candidate}";
            while (input.Contains(key, StringComparison.OrdinalIgnoreCase) || sources.ContainsKey(key))
            {
                candidate++;
                key = $"__storage_info_{candidate}";
            }

            sources.Add(key, SqlStorageBinding.Resolve(name, detailed, resolve));
            return $"{match.Groups["source"].Value} {key}";
        }
    }
}
