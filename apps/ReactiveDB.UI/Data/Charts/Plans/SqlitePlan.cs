// Copyright (c) 2019-2026 Chris Pulman and contributors. All rights reserved.
// Chris Pulman and contributors licenses this file to you under the MIT license.
// See the LICENSE file in the project root for full license information.

namespace ReactiveDB.UI.Data.Charts.Plans;

/// <summary>Reads the rows that SQLite returns for EXPLAIN QUERY PLAN.</summary>
internal static class SqlitePlan
{
    /// <summary>Start of a full scan.</summary>
    private const string Scan = "SCAN ";

    /// <summary>Start of an index search.</summary>
    private const string Search = "SEARCH ";

    /// <summary>Text in front of the used index.</summary>
    private const string Using = " USING ";

    /// <summary>Start of a sort.</summary>
    private const string Temporary = "USE TEMP B-TREE FOR ";

    /// <summary>Reads a plan.</summary>
    /// <param name="rows">Identifier, parent and text of each step.</param>
    /// <returns>The plan.</returns>
    internal static PlanResult Read(IReadOnlyList<(long Id, long Parent, string Text)> rows)
    {
        var source = new System.Text.StringBuilder();
        var depths = new Dictionary<long, int> { [0] = 0 };
        foreach (var (id, parent, text) in rows)
        {
            var depth = depths.GetValueOrDefault(parent);
            depths[id] = depth + 1;
            _ = source.Append(' ', depth + depth).Append(text).Append('\n');
        }

        return new(Children(rows, 0), source.ToString().TrimEnd());
    }

    /// <summary>Creates the steps below a step.</summary>
    /// <param name="rows">All steps.</param>
    /// <param name="parent">Identifier of the upper step.</param>
    /// <returns>The lower steps.</returns>
    private static List<PlanNode> Children(IReadOnlyList<(long Id, long Parent, string Text)> rows, long parent)
    {
        var nodes = new List<PlanNode>();
        foreach (var row in rows)
        {
            if (row.Parent == parent && row.Id != parent)
            {
                nodes.Add(Node(row.Text) with { Children = Children(rows, row.Id) });
            }
        }

        return nodes;
    }

    /// <summary>Describes a step.</summary>
    /// <param name="text">Text of SQLite.</param>
    /// <returns>The step.</returns>
    private static PlanNode Node(string text)
    {
        if (text.StartsWith(Scan, StringComparison.Ordinal) || text.StartsWith(Search, StringComparison.Ordinal))
        {
            return Read(text);
        }

        if (text.StartsWith(Temporary, StringComparison.Ordinal))
        {
            var isGroup = text.EndsWith("GROUP BY", StringComparison.Ordinal) || text.EndsWith("DISTINCT", StringComparison.Ordinal);
            return isGroup ? new(PlanStep.Group, "Group the rows with a temporary index") : new PlanNode(PlanStep.Sort, "Sort the rows");
        }

        return new(PlanStep.Other, Other(text)) { Detail = text };
    }

    /// <summary>Describes other work.</summary>
    /// <param name="text">Text of SQLite.</param>
    /// <returns>A plain description.</returns>
    private static string Other(string text) => text switch
    {
        _ when text.StartsWith("COMPOUND", StringComparison.Ordinal) || text.StartsWith("MERGE", StringComparison.Ordinal) => "Combine the results of several queries",
        _ when text.StartsWith("UNION", StringComparison.Ordinal) || text.StartsWith("EXCEPT", StringComparison.Ordinal) || text.StartsWith("INTERSECT", StringComparison.Ordinal) =>
            "Add the next result",
        _ when text.StartsWith("LEFT-MOST", StringComparison.Ordinal) => "Read the first result",
        _ when text.StartsWith("CORRELATED", StringComparison.Ordinal) => "Run a subquery for each row",
        _ when text.StartsWith("SCALAR", StringComparison.Ordinal) || text.StartsWith("LIST", StringComparison.Ordinal) => "Run a subquery once",
        _ when text.StartsWith("MATERIALIZE", StringComparison.Ordinal) => "Store the result of a subquery",
        _ when text.StartsWith("CO-ROUTINE", StringComparison.Ordinal) => "Run a subquery while its rows are needed",
        _ when text.StartsWith("BLOOM", StringComparison.Ordinal) => "Remove rows without a partner early",
        _ => "Other work",
    };

    /// <summary>Describes a read.</summary>
    /// <param name="text">Text of SQLite.</param>
    /// <returns>The step.</returns>
    private static PlanNode Read(string text)
    {
        var isSearch = text.StartsWith(Search, StringComparison.Ordinal);
        var rest = text[(isSearch ? Search : Scan).Length..];
        var separator = rest.IndexOf(Using, StringComparison.Ordinal);
        var table = (separator < 0 ? rest : rest[..separator]).Replace("TABLE ", string.Empty, StringComparison.Ordinal);
        var alias = table.IndexOf(" AS ", StringComparison.Ordinal);
        table = (alias < 0 ? table : table[(alias + " AS ".Length)..]).Trim();
        var index = separator < 0 ? null : rest[(separator + Using.Length)..];
        var title = (isSearch, index) switch
        {
            (true, { } used) when used.StartsWith("AUTOMATIC", StringComparison.Ordinal) => $"Find the rows of {table} through a temporary index",
            (true, { } used) when used.Contains("PRIMARY KEY", StringComparison.Ordinal) => $"Find the rows of {table} through the primary key",
            (true, _) => $"Find the rows of {table} through an index",
            (_, null) => $"Read every row of {table}",
            _ => $"Read all entries of an index of {table}",
        };
        return new(isSearch ? PlanStep.Index : PlanStep.Scan, title) { Table = table, Detail = index, Condition = isSearch ? null : string.Empty };
    }
}
