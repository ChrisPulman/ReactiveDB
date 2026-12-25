// Copyright (c) 2019-2026 Chris Pulman and contributors. All rights reserved.
// Chris Pulman and contributors licenses this file to you under the MIT license.
// See the LICENSE file in the project root for full license information.

using System.Text;

namespace ReactiveDB.UI.Data.Schema;

/// <summary>Writes the script that recreates a relation from its catalog facts.</summary>
internal static class DefinitionWriter
{
    /// <summary>End of a statement.</summary>
    private const char End = ';';

    /// <summary>Writes the definition, its indexes and its comments.</summary>
    /// <param name="draft">Table or view.</param>
    /// <param name="indexes">Indexes that do not belong to keys.</param>
    /// <param name="quote">Quotes a name, or null when the source writes its constraints itself.</param>
    /// <returns>The script, or null when the source gives no definition.</returns>
    internal static string? Write(TableDraft draft, List<IndexModel> indexes, Func<string, string>? quote)
    {
        if (draft.Definition is null && draft.Opening is null)
        {
            return null;
        }

        var sql = new StringBuilder();
        Append(sql, draft.Definition ?? Table(draft, quote));
        if (draft.HasCompleteDefinition)
        {
            return sql.ToString();
        }

        foreach (var index in indexes)
        {
            Append(sql, index.Definition, draft.Separator);
        }

        foreach (var statement in draft.Statements)
        {
            Append(sql, statement, draft.Separator);
        }

        return sql.ToString();
    }

    /// <summary>Writes one complete table statement.</summary>
    /// <param name="draft">Table.</param>
    /// <param name="quote">Quotes a name, or null.</param>
    /// <returns>The statement.</returns>
    private static string Table(TableDraft draft, Func<string, string>? quote)
    {
        List<string> parts = [.. draft.Clauses, .. draft.Constraints];
        if (quote is not null)
        {
            AddConstraints(parts, draft, quote);
        }

        var body = parts.Count == 0 ? " ()" : $" (\n    {string.Join(",\n    ", parts)}\n)";
        return $"{draft.Opening}{body}{draft.Closing}";
    }

    /// <summary>Writes the constraints of a source that lists only their parts.</summary>
    /// <param name="parts">Destination.</param>
    /// <param name="draft">Table.</param>
    /// <param name="quote">Quotes a name.</param>
    private static void AddConstraints(List<string> parts, TableDraft draft, Func<string, string> quote)
    {
        foreach (var key in draft.Keys)
        {
            var method = key.Method is null ? null : $" {key.Method}";
            parts.Add($"{Name(key.Name, quote)}{(key.IsPrimary ? "PRIMARY KEY" : "UNIQUE")}{method} ({NameList.Write(key.Columns, quote)})");
        }

        foreach (var check in draft.Checks)
        {
            parts.Add($"{Name(check.Name, quote)}CHECK ({check.Expression})");
        }

        foreach (var key in draft.ForeignKeys)
        {
            var target = key.Target.Schema is { } schema ? $"{quote(schema)}.{quote(key.Target.Name)}" : quote(key.Target.Name);
            var delete = key.OnDelete is null ? null : $" ON DELETE {key.OnDelete}";
            var update = key.OnUpdate is null ? null : $" ON UPDATE {key.OnUpdate}";
            parts.Add($"{Name(key.Name, quote)}FOREIGN KEY ({NameList.Write(key.Columns, quote)}) REFERENCES {target} ({NameList.Write(key.TargetColumns, quote)}){delete}{update}");
        }
    }

    /// <summary>Writes the name of a constraint.</summary>
    /// <param name="name">Name, or null.</param>
    /// <param name="quote">Quotes a name.</param>
    /// <returns>The prefix, or null for an unnamed constraint.</returns>
    private static string? Name(string? name, Func<string, string> quote) => name is null ? null : $"CONSTRAINT {quote(name)} ";

    /// <summary>Appends a statement on a new line.</summary>
    /// <param name="sql">Script.</param>
    /// <param name="statement">Statement with or without its semicolon, or null.</param>
    /// <param name="separator">Line before the statement, or null.</param>
    private static void Append(StringBuilder sql, string? statement, string? separator = null)
    {
        if (statement is null)
        {
            return;
        }

        if (sql.Length != 0)
        {
            _ = sql.Append('\n');
        }

        if (separator is not null)
        {
            _ = sql.Append(separator).Append('\n');
        }

        var text = statement.AsSpan().Trim();
        _ = sql.Append(text);
        if (!text.EndsWith([End]))
        {
            _ = sql.Append(End);
        }
    }
}
