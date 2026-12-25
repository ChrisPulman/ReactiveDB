// Copyright (c) 2019-2026 Chris Pulman and contributors. All rights reserved.
// Chris Pulman and contributors licenses this file to you under the MIT license.
// See the LICENSE file in the project root for full license information.

using System.Text;
using ReactiveDB.UI.Data.Schema;

namespace ReactiveDB.UI.Data.Hub;

/// <summary>Replaces the combined tables in a statement with reads of their sources that return only what the statement needs.</summary>
/// <param name="find">Finds a combined table by name.</param>
/// <param name="register">Remembers a read and returns its number.</param>
/// <param name="list">Lists every table with the source of its rows.</param>
internal sealed class HubBinder(Func<string, HubTable?> find, Func<HubScan, long> register, Func<IReadOnlyList<(string Name, string Source)>> list)
{
    /// <summary>Rewrites a statement. Line breaks stay where they are.</summary>
    /// <param name="sql">Statement.</param>
    /// <param name="canAttach">Whether attached databases can be read directly.</param>
    /// <returns>Statement for the engine.</returns>
    /// <exception cref="InvalidOperationException">The statement cannot use combined tables.</exception>
    internal string Bind(string sql, bool canAttach)
    {
        var parser = HubParser.Read(sql, find);
        if (HubGuard.ListsTables(parser.Tokens, out var hasSources))
        {
            return List(list(), hasSources);
        }

        HubGuard.Check(parser, find);
        if (parser.Uses.Count == 0)
        {
            return sql;
        }

        var result = new StringBuilder(sql.Length);
        var position = 0;
        foreach (var use in parser.Uses)
        {
            var isShort = HubGuard.IsShort(parser.Tokens, use);
            var start = isShort ? parser.Tokens[use.FirstToken - 1].Start : use.Start;
            var prefix = isShort || HubGuard.NeedsQuery(parser.Tokens, use) ? "SELECT * FROM " : string.Empty;
            var suffix = use.HasAlias ? string.Empty : $" AS {use.Alias}";
            _ = result.Append(sql, position, start - position).Append(prefix).Append(Relation(parser, use, canAttach)).Append(suffix);
            position = use.End;
        }

        return result.Append(sql, position, sql.Length - position).ToString();
    }

    /// <summary>Writes a query that returns a complete table.</summary>
    /// <param name="table">Table.</param>
    /// <param name="progress">Receives the number of rows read.</param>
    /// <returns>A query.</returns>
    internal string Everything(HubTable table, IProgress<long> progress)
    {
        var scan = new HubScan(table, table.Columns, []) { Progress = progress };
        return scan.Sql(register(scan));
    }

    /// <summary>Writes a query that lists tables.</summary>
    /// <param name="tables">Names and sources.</param>
    /// <param name="hasSources">Whether the sources are listed too.</param>
    /// <returns>A query in the order of the names.</returns>
    private static string List(IReadOnlyList<(string Name, string Source)> tables, bool hasSources)
    {
        // The first row is not returned. It keeps the query valid without tables.
        var rows = new string[tables.Count + 1];
        rows[0] = "(NULL, NULL)";
        for (var index = 0; index < tables.Count; index++)
        {
            rows[index + 1] = $"({SqlName.Literal(tables[index].Name)}, {SqlName.Literal(tables[index].Source)})";
        }

        return $"SELECT {(hasSources ? "name, source" : "name")} FROM (VALUES {string.Join(SqlList.Comma, rows)}) AS t(name, source) WHERE name IS NOT NULL ORDER BY name";
    }

    /// <summary>Writes a table of an attached database.</summary>
    /// <param name="table">Table.</param>
    /// <param name="attachment">Name of the attached database.</param>
    /// <returns>A relation.</returns>
    private static string Attached(HubTable table, string attachment)
    {
        var relation = SqlDialects.Native.Relation(table.Origin.Item with { Database = attachment });
        var isRenamed = false;
        var columns = new string[table.Columns.Count];
        for (var index = 0; index < columns.Length; index++)
        {
            var column = table.Columns[index];
            isRenamed |= column.Name != column.Origin.Name;
            columns[index] = $"{NativeNames.Column(column.Origin.Name)} AS {NativeNames.Column(column.Name)}";
        }

        return isRenamed ? $"(SELECT {string.Join(SqlList.Comma, columns)} FROM {relation})" : relation;
    }

    /// <summary>Writes what stands for a table in the statement.</summary>
    /// <param name="parser">Statement.</param>
    /// <param name="use">Place that reads the table.</param>
    /// <param name="canAttach">Whether attached databases can be read directly.</param>
    /// <returns>A relation.</returns>
    private string Relation(HubParser parser, HubUse use, bool canAttach)
    {
        if (canAttach && use.Table.Attachment is { } attachment)
        {
            return Attached(use.Table, attachment);
        }

        var scan = new HubScan(use.Table, parser.Columns(use), parser.NeedsEveryRow ? [] : HubFilters.Find(parser.Tokens, use));
        return $"({scan.Sql(register(scan))})";
    }
}
