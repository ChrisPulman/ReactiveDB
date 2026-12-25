// Copyright (c) 2019-2026 Chris Pulman and contributors. All rights reserved.
// Chris Pulman and contributors licenses this file to you under the MIT license.
// See the LICENSE file in the project root for full license information.

using System.Globalization;

namespace ReactiveDB.UI.Data.Charts.Plans;

/// <summary>Reads the rows that SQL Server returns with SHOWPLAN_ALL.</summary>
internal static class SqlServerPlan
{
    /// <summary>Reads a plan.</summary>
    /// <param name="columns">Column names.</param>
    /// <param name="rows">Steps.</param>
    /// <returns>The plan.</returns>
    internal static PlanResult Read(string[] columns, IReadOnlyList<object?[]> rows)
    {
        var (id, parent, text) = (Array.IndexOf(columns, "NodeId"), Array.IndexOf(columns, "Parent"), Array.IndexOf(columns, "StmtText"));
        var (operation, argument, estimate) = (Array.IndexOf(columns, "PhysicalOp"), Array.IndexOf(columns, "Argument"), Array.IndexOf(columns, "EstimateRows"));
        var steps = new List<(long Id, long Parent, PlanNode Node)>();
        foreach (var row in rows)
        {
            if (row[operation] is string name)
            {
                steps.Add((Whole(row[id]), Whole(row[parent]), Node(name, row[argument] as string ?? string.Empty, row[estimate])));
            }
        }

        var known = new HashSet<long>();
        foreach (var step in steps)
        {
            _ = known.Add(step.Id);
        }

        var lines = new List<string?>(rows.Count);
        foreach (var row in rows)
        {
            lines.Add(row[text] as string);
        }

        var nodes = new List<PlanNode>();
        foreach (var step in steps)
        {
            if (!known.Contains(step.Parent))
            {
                nodes.Add(step.Node with { Children = Children(steps, step.Id) });
            }
        }

        return new(nodes, string.Join('\n', lines));
    }

    /// <summary>Creates the inputs of a step.</summary>
    /// <param name="steps">All steps.</param>
    /// <param name="parent">Identifier of the step.</param>
    /// <returns>The inputs.</returns>
    private static List<PlanNode> Children(List<(long Id, long Parent, PlanNode Node)> steps, long parent)
    {
        var nodes = new List<PlanNode>();
        foreach (var step in steps)
        {
            if (step.Parent == parent && step.Id != parent)
            {
                nodes.Add(step.Node with { Children = Children(steps, step.Id) });
            }
        }

        return nodes;
    }

    /// <summary>Describes a step.</summary>
    /// <param name="operation">Name that SQL Server uses.</param>
    /// <param name="argument">Object and condition.</param>
    /// <param name="estimate">Expected rows.</param>
    /// <returns>The step.</returns>
    private static PlanNode Node(string operation, string argument, object? estimate)
    {
        var table = Table(argument);
        var name = table ?? "a table";
        var (step, title) = operation switch
        {
            "Table Scan" or "Clustered Index Scan" => (PlanStep.Scan, $"Read every row of {name}"),
            "Index Scan" => (PlanStep.Scan, $"Read all entries of an index of {name}"),
            "Index Seek" or "Clustered Index Seek" => (PlanStep.Index, $"Find the rows of {name} through an index"),
            "Key Lookup" or "RID Lookup" => (PlanStep.Index, $"Read the other columns of {name}"),
            "Hash Match" => (PlanStep.Join, "Combine or group rows with a table of keys in memory"),
            "Merge Join" => (PlanStep.Join, "Combine two sorted inputs"),
            "Nested Loops" => (PlanStep.Join, "Search the second input for each row of the first one"),
            "Sort" => (PlanStep.Sort, "Sort the rows"),
            "Stream Aggregate" => (PlanStep.Group, "Group the rows"),
            "Top" => (PlanStep.Other, "Stop after enough rows"),
            "Compute Scalar" => (PlanStep.Other, "Calculate values"),
            "Parallelism" => (PlanStep.Other, "Collect the rows of parallel workers"),
            _ => (PlanStep.Other, operation),
        };
        var condition = argument.IndexOf("WHERE:(", StringComparison.Ordinal);
        return new(step, title)
        {
            Table = table,
            Detail = argument.Length == 0 ? null : argument,
            Condition = condition < 0 ? null : argument[(condition + "WHERE:".Length)..],
            Expected = estimate is null ? null : Convert.ToDouble(estimate, CultureInfo.InvariantCulture),
        };
    }

    /// <summary>Finds the table in <c>OBJECT:([database].[schema].[table].[index] AS [alias])</c>.</summary>
    /// <param name="argument">Argument of the step.</param>
    /// <returns>The table, or null.</returns>
    private static string? Table(string argument)
    {
        const string start = "OBJECT:(";
        const int tablePart = 2;
        var position = argument.IndexOf(start, StringComparison.Ordinal);
        if (position < 0)
        {
            return null;
        }

        var text = argument[(position + start.Length)..];
        var end = text.IndexOf(')', StringComparison.Ordinal);
        text = end < 0 ? text : text[..end];
        var alias = text.IndexOf(" AS ", StringComparison.Ordinal);
        if (alias >= 0)
        {
            return text[(alias + " AS ".Length)..].Trim('[', ']');
        }

        var parts = text.Split("].[");
        return parts.Length > tablePart ? parts[tablePart].Trim('[', ']') : text;
    }

    /// <summary>Reads an identifier.</summary>
    /// <param name="value">Number of any type.</param>
    /// <returns>The identifier.</returns>
    [System.Runtime.CompilerServices.MethodImpl(System.Runtime.CompilerServices.MethodImplOptions.AggressiveInlining)]
    private static long Whole(object? value) => Convert.ToInt64(value ?? 0, CultureInfo.InvariantCulture);
}
