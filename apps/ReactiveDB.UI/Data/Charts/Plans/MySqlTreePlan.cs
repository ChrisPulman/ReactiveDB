// Copyright (c) 2019-2026 Chris Pulman and contributors. All rights reserved.
// Chris Pulman and contributors licenses this file to you under the MIT license.
// See the LICENSE file in the project root for full license information.

using System.Globalization;

namespace ReactiveDB.UI.Data.Charts.Plans;

/// <summary>Reads the indented text that MySQL returns for EXPLAIN ANALYZE.</summary>
internal static class MySqlTreePlan
{
    /// <summary>Start of a step.</summary>
    private const string Arrow = "-> ";

    /// <summary>Start of the measured facts.</summary>
    private const string Measured = "(actual time=";

    /// <summary>Start of a full read.</summary>
    private const string TableScan = "Table scan on ";

    /// <summary>Start of a step with a condition.</summary>
    private const string Filter = "Filter: ";

    /// <summary>Reads a plan.</summary>
    /// <param name="text">Text of the server.</param>
    /// <returns>The plan.</returns>
    internal static PlanResult Read(string text)
    {
        var lines = new List<(int Depth, string Text)>();
        foreach (var line in text.Split('\n'))
        {
            var start = line.IndexOf(Arrow, StringComparison.Ordinal);
            if (start >= 0)
            {
                lines.Add((start, line[(start + Arrow.Length)..].Trim()));
            }
        }

        var position = 0;
        var nodes = new List<PlanNode>();
        while (position < lines.Count)
        {
            nodes.Add(Node(lines, ref position));
        }

        return new(nodes, text) { Milliseconds = nodes.Count == 0 ? null : nodes[0].Milliseconds, Returned = nodes.Count == 0 ? null : nodes[0].Returned };
    }

    /// <summary>Reads a step with the deeper lines below it.</summary>
    /// <param name="lines">All lines.</param>
    /// <param name="position">Position of the step, which moves behind its inputs.</param>
    /// <returns>The step.</returns>
    private static PlanNode Node(List<(int Depth, string Text)> lines, ref int position)
    {
        var (depth, text) = lines[position];
        position++;
        var node = Describe(text);
        var children = new List<PlanNode>();
        while (position < lines.Count && lines[position].Depth > depth)
        {
            // The server reports the condition of a read as a step above it.
            var child = Node(lines, ref position);
            children.Add(node.Condition is not null && child.Step is PlanStep.Scan ? child with { Condition = node.Condition, Returned = node.Returned } : child);
        }

        return node with { Children = children };
    }

    /// <summary>Describes a step.</summary>
    /// <param name="text">Line without its arrow.</param>
    /// <returns>The step without its inputs.</returns>
    private static PlanNode Describe(string text)
    {
        var end = text.IndexOf("  (", StringComparison.Ordinal);
        var title = end < 0 ? text : text[..end];
        var loops = Number(text, " loops=") ?? 1;
        var measured = text.IndexOf(Measured, StringComparison.Ordinal);
        var node = new PlanNode(Step(title), title)
        {
            Condition = title.StartsWith(Filter, StringComparison.Ordinal) ? title[Filter.Length..] : null,
            Expected = Number(text, " rows="),
            Returned = measured < 0 ? null : Number(text[measured..], " rows=") * loops,
            Loops = loops,
            Milliseconds = Number(text, "..") * loops,
        };
        if (node.Step is not PlanStep.Scan)
        {
            return node;
        }

        var table = title[TableScan.Length..];
        return node with { Title = $"Read every row of {table}", Table = table, Read = node.Returned };
    }

    /// <summary>Finds the kind of a step.</summary>
    /// <param name="title">Description of the server.</param>
    /// <returns>The kind.</returns>
    private static PlanStep Step(string title) => title switch
    {
        _ when title.StartsWith(TableScan, StringComparison.Ordinal) => PlanStep.Scan,
        _ when title.Contains("index", StringComparison.OrdinalIgnoreCase) => PlanStep.Index,
        _ when title.Contains("join", StringComparison.OrdinalIgnoreCase) => PlanStep.Join,
        _ when title.StartsWith("Sort", StringComparison.Ordinal) => PlanStep.Sort,
        _ when title.Contains("aggregate", StringComparison.OrdinalIgnoreCase) => PlanStep.Group,
        _ => PlanStep.Other,
    };

    /// <summary>Reads the number after a text.</summary>
    /// <param name="text">Line.</param>
    /// <param name="name">Text in front of the number.</param>
    /// <returns>The number, or null.</returns>
    private static double? Number(string text, string name)
    {
        var start = text.IndexOf(name, StringComparison.Ordinal);
        if (start < 0)
        {
            return null;
        }

        start += name.Length;
        var end = start;
        while (end < text.Length && (char.IsAsciiDigit(text[end]) || text[end] is '.' or 'e' or '+'))
        {
            end++;
        }

        return double.TryParse(text.AsSpan(start, end - start), NumberStyles.Float, CultureInfo.InvariantCulture, out var number) ? number : null;
    }
}
