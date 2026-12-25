// Copyright (c) 2019-2026 Chris Pulman and contributors. All rights reserved.
// Chris Pulman and contributors licenses this file to you under the MIT license.
// See the LICENSE file in the project root for full license information.

using System.Text.Json;

namespace ReactiveDB.UI.Data.Charts.Plans;

/// <summary>Reads a plan that PostgreSQL returns as JSON.</summary>
internal static class PostgreSqlPlan
{
    /// <summary>Members with the condition or the keys of a step, with the most useful one first.</summary>
    private static readonly string[] Details = ["Hash Cond", "Merge Cond", "Join Filter", "Index Cond", "Recheck Cond", "Sort Key", "Group Key", "Filter"];

    /// <summary>Reads a plan.</summary>
    /// <param name="json">Text of PostgreSQL.</param>
    /// <returns>The plan.</returns>
    [System.Runtime.CompilerServices.MethodImpl(System.Runtime.CompilerServices.MethodImplOptions.AggressiveInlining)]
    internal static PlanResult Read(string json) => PlanJson.Read(json, plans =>
    {
        var root = plans[0];
        var node = Node(root.GetProperty("Plan"), 1);
        return new([node], json) { Milliseconds = PlanJson.Number(root, "Execution Time"), Returned = node.Returned };
    });

    /// <summary>Describes a step.</summary>
    /// <param name="element">Step.</param>
    /// <param name="processes">Number of processes that run the step at the same time.</param>
    /// <returns>The step with its inputs.</returns>
    private static PlanNode Node(JsonElement element, double processes)
    {
        var children = new List<PlanNode>();
        if (element.TryGetProperty("Plans", out var plans))
        {
            // The process that collects the rows of the workers works too.
            var inner = (PlanJson.Number(element, "Workers Launched") + 1) ?? processes;
            foreach (var plan in plans.EnumerateArray())
            {
                children.Add(Node(plan, inner));
            }
        }

        var type = PlanJson.Text(element, "Node Type") ?? string.Empty;
        var table = PlanJson.First(element, "Relation Name", "CTE Name", "Function Name") ?? "a result";
        var loops = PlanJson.Number(element, "Actual Loops", 1);
        var returned = PlanJson.Number(element, "Actual Rows") * loops;
        var repeats = Math.Max(1, loops / processes);
        var (step, title) = Describe(type, table, PlanJson.Text(element, "Index Name"), PlanJson.Text(element, "Strategy") is "Plain");
        return new(step, title)
        {
            Table = PlanJson.First(element, "Alias", "Relation Name"),
            Schema = PlanJson.Text(element, "Schema"),
            Detail = PlanJson.First(element, Details),
            Condition = PlanJson.Text(element, "Filter"),
            Expected = PlanJson.Number(element, "Plan Rows") * Math.Max(1, loops / repeats),
            Returned = returned,
            Read = step is PlanStep.Scan or PlanStep.Index ? returned + (PlanJson.Number(element, "Rows Removed by Filter", 0) * loops) : null,
            Loops = repeats,
            Milliseconds = PlanJson.Number(element, "Actual Total Time") * repeats,
            UsesDisk = PlanJson.Text(element, "Sort Space Type") is "Disk" || PlanJson.Number(element, "Hash Batches", 1) > 1,
            Children = children,
        };
    }

    /// <summary>Describes the kind of a step.</summary>
    /// <param name="type">Name that PostgreSQL uses.</param>
    /// <param name="table">Table or other source of rows.</param>
    /// <param name="index">Index, or null.</param>
    /// <param name="isPlain">Whether a group step returns one row.</param>
    /// <returns>Kind and plain description.</returns>
    private static (PlanStep Step, string Title) Describe(string type, string table, string? index, bool isPlain) => type switch
    {
        "Seq Scan" => (PlanStep.Scan, $"Read every row of {table}"),
        "Index Scan" => (PlanStep.Index, $"Find the rows of {table} through index {index}"),
        "Index Only Scan" => (PlanStep.Index, $"Read the values of {table} from index {index} alone"),
        "Bitmap Heap Scan" => (PlanStep.Index, $"Read the pages of {table} that an index found"),
        "Bitmap Index Scan" => (PlanStep.Other, $"Search index {index}"),
        "Hash Join" => (PlanStep.Join, "Combine rows with a table of keys in memory"),
        "Merge Join" => (PlanStep.Join, "Combine two sorted inputs"),
        "Nested Loop" => (PlanStep.Join, "Search the second input for each row of the first one"),
        "Hash" => (PlanStep.Other, "Keep the rows in memory by key"),
        "Aggregate" => (PlanStep.Group, isPlain ? "Calculate totals of all rows" : "Group the rows"),
        "Sort" or "Incremental Sort" => (PlanStep.Sort, "Sort the rows"),
        "Unique" => (PlanStep.Group, "Remove repeated rows"),
        "Limit" => (PlanStep.Other, "Stop after enough rows"),
        "Gather" or "Gather Merge" => (PlanStep.Other, "Collect the rows of parallel workers"),
        "Append" or "Merge Append" => (PlanStep.Other, "Join several inputs end to end"),
        "Materialize" or "Memoize" => (PlanStep.Other, "Keep rows for later use"),
        "WindowAgg" => (PlanStep.Group, "Calculate over neighboring rows"),
        "CTE Scan" or "Subquery Scan" or "Function Scan" or "Values Scan" => (PlanStep.Other, $"Read the rows of {table}"),
        "Result" => (PlanStep.Other, "Calculate a row"),
        _ => (PlanStep.Other, type),
    };
}
