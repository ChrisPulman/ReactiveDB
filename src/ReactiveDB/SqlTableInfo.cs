// Copyright (c) 2019-2026 Chris Pulman and contributors. All rights reserved.
// Chris Pulman and contributors licenses this file to you under the MIT license.
// See the LICENSE file in the project root for full license information.

using System.Text.RegularExpressions;

namespace ReactiveDB;

/// <summary>Column metadata exposed as a command or query relation.</summary>
internal static class SqlTableInfo
{
    /// <summary>Recognizes a metadata command.</summary>
    private static readonly Regex Command = new(
        @"\A\s*PRAGMA\s+table_info\s*\(\s*'(?<name>(?:[^']|'')+)'\s*\)\s*;?\s*\z",
        RegexOptions.IgnoreCase | RegexOptions.CultureInvariant | RegexOptions.NonBacktracking,
        TimeSpan.FromSeconds(1));

    /// <summary>Recognizes the metadata relation in a selection.</summary>
    private static readonly Regex Relation = new(
        @"\bFROM\s+pragma_table_info\s*\(\s*'(?<name>(?:[^']|'')+)'\s*\)",
        RegexOptions.IgnoreCase | RegexOptions.CultureInvariant | RegexOptions.NonBacktracking,
        TimeSpan.FromSeconds(1));

    /// <summary>Result column layout.</summary>
    private static readonly SqlMetadata Fields = new("cid name type notnull dflt_value pk");

    /// <summary>Binds metadata using the captured catalog resolver.</summary>
    /// <param name="sql">SQL text.</param>
    /// <param name="resolve">Captured catalog.</param>
    /// <param name="token">Cancellation.</param>
    /// <returns>A metadata result or null.</returns>
    internal static SqlResult? Bind(string sql, Func<string, ISqlSource> resolve, CancellationToken token)
    {
        var command = Command.Match(sql);
        var relation = command.Success ? command : Relation.Match(sql);
        if (!relation.Success)
        {
            return null;
        }

        var entry = (ITableState)resolve(relation.Groups["name"].Value.Replace("''", "'", StringComparison.Ordinal));
        var statement = command.Success ? "SELECT * FROM table_info" : Relation.Replace(sql, "FROM table_info", 1);
        return Fields.Bind(Rows(entry, resolve), SqlGrammar.Parse(statement), token);
    }

    /// <summary>Converts shared schema descriptions to column metadata.</summary>
    /// <param name="entry">Catalog object.</param>
    /// <param name="resolve">View dependency resolver.</param>
    /// <returns>Ordered column rows.</returns>
    private static IEnumerable<object?[]> Rows(ITableState entry, Func<string, ISqlSource> resolve)
    {
        var index = 0;
        foreach (var row in SqlDescribe.Definition(entry, resolve))
        {
            yield return [index, row[0], row[1], Equals(row[2], SqlInformation.No), row[4], Equals(row[3], "PRI")];
            index++;
        }
    }
}
