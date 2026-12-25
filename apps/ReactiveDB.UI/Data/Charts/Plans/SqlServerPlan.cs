// Copyright (c) 2019-2026 Chris Pulman and contributors. All rights reserved.
// Chris Pulman and contributors licenses this file to you under the MIT license.
// See the LICENSE file in the project root for full license information.

using System.Globalization;
using ReactiveDB.UI.Data.Schema;

namespace ReactiveDB.UI.Data.Charts.Plans;

/// <summary>Reads the rows that SQL Server returns with SHOWPLAN_ALL or STATISTICS PROFILE.</summary>
internal static class SqlServerPlan
{
    /// <summary>Reads a plan.</summary>
    /// <param name="columns">Column names.</param>
    /// <param name="rows">Steps.</param>
    /// <param name="counters">Measured numbers by the identifier of the step, or null when the query did not run.</param>
    /// <returns>The plan.</returns>
    internal static PlanResult Read(string[] columns, IReadOnlyList<object?[]> rows, IReadOnlyDictionary<long, SqlServerCounter>? counters = null)
    {
        var (id, parent, text) = (Array.IndexOf(columns, "NodeId"), Array.IndexOf(columns, "Parent"), Array.IndexOf(columns, "StmtText"));
        var (operation, argument, estimate) = (Array.IndexOf(columns, "PhysicalOp"), Array.IndexOf(columns, "Argument"), Array.IndexOf(columns, "EstimateRows"));
        var steps = new List<(long Id, long Parent, PlanNode Node, double? Own)>();
        foreach (var row in rows)
        {
            if (row[operation] is not string name)
            {
                continue;
            }

            var step = Node(name, row[argument] as string ?? string.Empty, row[estimate]);
            var counter = counters?.GetValueOrDefault(Whole(row[id])) is { } known && known.Operation == name ? known : null;
            steps.Add((Whole(row[id]), Whole(row[parent]), WithCounter(step, counter), counter is { IsOwnTime: true } ? counter.Milliseconds : null));
        }

        HashSet<long> numbers = [.. steps.ConvertAll(static step => step.Id)];
        var lines = SqlList.Map(rows, row => row[text] as string);
        var nodes = new List<PlanNode>();
        foreach (var step in steps)
        {
            if (!numbers.Contains(step.Parent))
            {
                nodes.Add(WithInputs(step.Node, step.Own, Children(steps, step.Id)));
            }
        }

        return new(nodes, string.Join('\n', lines));
    }

    /// <summary>Adds the measured numbers of a step.</summary>
    /// <param name="step">Step.</param>
    /// <param name="counter">Numbers, or null when the query did not run.</param>
    /// <returns>The step.</returns>
    private static PlanNode WithCounter(PlanNode step, SqlServerCounter? counter) => counter is null
        ? step
        : step with { Returned = counter.Rows, Read = counter.Read, Loops = Math.Max(1, counter.Loops), Milliseconds = counter.IsOwnTime ? null : counter.Milliseconds };

    /// <summary>Adds the inputs of a step.</summary>
    /// <param name="node">Step.</param>
    /// <param name="own">Time without the inputs, or null when the server measured another one.</param>
    /// <param name="inputs">Inputs.</param>
    /// <returns>The step. When the server measured no time that contains the inputs, their time is added.</returns>
    private static PlanNode WithInputs(PlanNode node, double? own, List<PlanNode> inputs)
    {
        var time = node.Milliseconds ?? own;
        if (node.Milliseconds is null)
        {
            foreach (var input in inputs)
            {
                time = input.Milliseconds is { } part ? (time ?? 0) + part : time;
            }
        }

        return node with { Children = inputs, Milliseconds = time };
    }

    /// <summary>Creates the inputs of a step.</summary>
    /// <param name="steps">All steps.</param>
    /// <param name="parent">Identifier of the step.</param>
    /// <returns>The inputs.</returns>
    private static List<PlanNode> Children(List<(long Id, long Parent, PlanNode Node, double? Own)> steps, long parent)
    {
        var nodes = new List<PlanNode>();
        foreach (var step in steps)
        {
            if (step.Parent == parent && step.Id != parent)
            {
                nodes.Add(WithInputs(step.Node, step.Own, Children(steps, step.Id)));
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
        var names = new List<string>();
        foreach (var token in StoredToken.Read(text))
        {
            if (token.IsSymbol(StoredToken.Close))
            {
                text = text[..token.Start];
                break;
            }

            if (token.Is("AS"))
            {
                names.Clear();
            }
            else if (token.Kind is StoredTokenKind.Quoted)
            {
                names.Add(token.Text);
            }
        }

        // An alias is the only name after AS.
        return names switch
        {
            [var alias] => alias,
            _ => names.Count > tablePart ? names[tablePart] : text,
        };
    }

    /// <summary>Reads an identifier.</summary>
    /// <param name="value">Number of any type.</param>
    /// <returns>The identifier.</returns>
    [System.Runtime.CompilerServices.MethodImpl(System.Runtime.CompilerServices.MethodImplOptions.AggressiveInlining)]
    private static long Whole(object? value) => Convert.ToInt64(value ?? 0, CultureInfo.InvariantCulture);
}
