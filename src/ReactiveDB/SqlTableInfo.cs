// Copyright (c) 2019-2026 Chris Pulman and contributors. All rights reserved.
// Chris Pulman and contributors licenses this file to you under the MIT license.
// See the LICENSE file in the project root for full license information.

using System.Text.RegularExpressions;

namespace ReactiveDB;

/// <summary>Column metadata exposed as a command or query relation.</summary>
/// <param name="entry">Object from the pinned catalog.</param>
internal sealed class SqlTableInfo(ITableState entry) : ISqlSource
{
    /// <summary>Recognizes a metadata command.</summary>
    private static readonly Regex Command = new(
        @"\A\s*PRAGMA\s+table_info\s*\(\s*(?:'(?<name>(?:[^']|'')+)'|(?<name>\w+))\s*\)\s*;?\s*\z",
        RegexOptions.IgnoreCase | RegexOptions.CultureInvariant | RegexOptions.NonBacktracking,
        TimeSpan.FromSeconds(1));

    /// <summary>Recognizes the metadata relation in a selection.</summary>
    private static readonly Regex Relation = new(
        @"'(?:[^']|'')*'|(?<source>\b(?:FROM|JOIN))\s+pragma_table_info\s*\(\s*'(?<name>(?:[^']|'')+)'\s*\)",
        RegexOptions.IgnoreCase | RegexOptions.CultureInvariant | RegexOptions.NonBacktracking,
        TimeSpan.FromSeconds(1));

    /// <summary>Result column layout.</summary>
    private static readonly SqlMetadata Fields = new("cid name type notnull dflt_value pk");

    /// <inheritdoc/>
    [System.Runtime.CompilerServices.MethodImpl(System.Runtime.CompilerServices.MethodImplOptions.AggressiveInlining)]
    public SqlResult Query(Match statement, SqlCatalog catalog, CancellationToken cancellationToken) =>
        Fields.Bind(Rows(entry, catalog.Resolve), statement, cancellationToken);

    /// <summary>Resolves metadata relations through ordinary SQL scope and join binding.</summary>
    /// <param name="sql">SQL text.</param>
    /// <param name="resolve">Captured catalog.</param>
    /// <returns>Normalized statement and query-local resolver.</returns>
    internal static (string Sql, Func<string, ISqlSource> Resolve) Prepare(string sql, Func<string, ISqlSource> resolve)
    {
        var command = Command.Match(sql);
        if (command.Success)
        {
            sql = $"SELECT * FROM pragma_table_info('{command.Groups["name"].Value}')";
        }

        var input = sql;
        var sources = new Dictionary<string, ISqlSource>(StringComparer.OrdinalIgnoreCase);
        var statement = Relation.Replace(input, Replace);
        return (statement, name => sources.TryGetValue(name, out var source) ? source : resolve(name));

        string Replace(Match match)
        {
            var field = match.Groups["name"];
            if (!field.Success)
            {
                return match.Value;
            }

            var name = SqlIdentifier.Decode(field.Value.Replace("''", "'", StringComparison.Ordinal));
            var candidate = sources.Count;
            var key = $"__table_info_{candidate}";
            while (input.Contains(key, StringComparison.OrdinalIgnoreCase) || sources.ContainsKey(key))
            {
                candidate++;
                key = $"__table_info_{candidate}";
            }

            if (name.StartsWith("main.", StringComparison.OrdinalIgnoreCase))
            {
                name = name["main.".Length..];
            }

            var table = resolve(name) as ITableState ?? throw new FormatException("Expected a user table or view.");
            sources.Add(key, new SqlTableInfo(table));
            return $"{match.Groups["source"].Value} {key}";
        }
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
