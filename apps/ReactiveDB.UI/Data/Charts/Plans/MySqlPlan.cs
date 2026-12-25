// Copyright (c) 2019-2026 Chris Pulman and contributors. All rights reserved.
// Chris Pulman and contributors licenses this file to you under the MIT license.
// See the LICENSE file in the project root for full license information.

using System.Collections.Frozen;
using System.Text.Json;

namespace ReactiveDB.UI.Data.Charts.Plans;

/// <summary>Reads a plan that MySQL or MariaDB returns as JSON.</summary>
internal static class MySqlPlan
{
    /// <summary>Name of the main step.</summary>
    private const string Root = "query_block";

    /// <summary>Name of the member that lists combined tables.</summary>
    private const string Loop = "nested_loop";

    /// <summary>Divisor of a percentage.</summary>
    private const double Hundred = 100;

    /// <summary>Member with the condition for the rows of a table.</summary>
    private const string AttachedCondition = "attached_condition";

    /// <summary>Kinds and descriptions of the steps that are not reads.</summary>
    private static readonly FrozenDictionary<string, (PlanStep Step, string Title)> Steps = new Dictionary<string, (PlanStep Step, string Title)>
    {
        ["ordering_operation"] = (PlanStep.Sort, "Sort the rows"),
        ["filesort"] = (PlanStep.Sort, "Sort the rows"),
        ["grouping_operation"] = (PlanStep.Group, "Group the rows"),
        ["temporary_table"] = (PlanStep.Group, "Collect the rows in a temporary table"),
        ["duplicates_removal"] = (PlanStep.Group, "Remove repeated rows"),
        ["union_result"] = (PlanStep.Other, "Combine the results of several queries"),
        ["block-nl-join"] = (PlanStep.Join, "Compare blocks of rows from memory"),
        ["materialized"] = (PlanStep.Other, "Store the result of a subquery"),
        ["materialized_from_subquery"] = (PlanStep.Other, "Store the result of a subquery"),
        ["window_functions_computation"] = (PlanStep.Group, "Calculate over neighboring rows"),
    }.ToFrozenDictionary();

    /// <summary>Members whose content belongs to the upper step.</summary>
    private static readonly FrozenSet<string> Containers =
    [
        Root,
        "read_sorted_file",
        "expression_cache",
        "buffer_result",
        "query_specifications",
        "subqueries",
        "attached_subqueries",
        "optimized_away_subqueries",
        "select_list_subqueries",
        "having_subqueries",
        "order_by_subqueries",
        "group_by_subqueries",
        "sorts",
    ];

    /// <summary>Reads a plan.</summary>
    /// <param name="json">Text of the server.</param>
    /// <returns>The plan.</returns>
    [System.Runtime.CompilerServices.MethodImpl(System.Runtime.CompilerServices.MethodImplOptions.AggressiveInlining)]
    internal static PlanResult Read(string json) => PlanJson.Read(json, root =>
    {
        var time = root.TryGetProperty(Root, out var block) ? PlanJson.Number(block, "r_total_time_ms") : null;
        return new(Children(root), json) { Milliseconds = time };
    });

    /// <summary>Creates the steps inside an object or a list.</summary>
    /// <param name="element">Object or list.</param>
    /// <returns>The steps.</returns>
    private static List<PlanNode> Children(JsonElement element)
    {
        var nodes = new List<PlanNode>();
        if (element.ValueKind is JsonValueKind.Array)
        {
            foreach (var entry in element.EnumerateArray())
            {
                nodes.AddRange(Children(entry));
            }

            return nodes;
        }

        if (element.ValueKind is not JsonValueKind.Object)
        {
            return nodes;
        }

        foreach (var member in element.EnumerateObject())
        {
            Add(member, nodes);
        }

        return nodes;
    }

    /// <summary>Adds the steps of a member.</summary>
    /// <param name="member">Member of a step.</param>
    /// <param name="nodes">Receives the steps.</param>
    private static void Add(JsonProperty member, List<PlanNode> nodes)
    {
        if (Containers.Contains(member.Name))
        {
            nodes.AddRange(Children(member.Value));
        }
        else if (member.Name == Loop)
        {
            var parts = Children(member.Value);
            if (parts.Count < 2)
            {
                nodes.AddRange(parts);
                return;
            }

            nodes.Add(new(PlanStep.Join, "Search the next table for each row") { Children = parts });
        }
        else if (member.Name == "table")
        {
            nodes.Add(Table(member.Value));
        }
        else if (Steps.TryGetValue(member.Name, out var step) && member.Value.ValueKind is JsonValueKind.Object)
        {
            var (detail, returned) = (PlanJson.Text(member.Value, "sort_key"), PlanJson.Number(member.Value, "r_output_rows"));
            nodes.Add(new(step.Step, step.Title) { Detail = detail, Returned = returned, Children = Children(member.Value) });
        }
    }

    /// <summary>Describes the read of a table.</summary>
    /// <param name="element">Table.</param>
    /// <returns>The step.</returns>
    private static PlanNode Table(JsonElement element)
    {
        var name = PlanJson.Text(element, "table_name") ?? "a result";
        var (step, title) = Describe(PlanJson.Text(element, "access_type"), name, PlanJson.Text(element, "key"), PlanJson.Text(element, "message"));
        var loops = PlanJson.Number(element, "r_loops", 1);
        var examined = PlanJson.Number(element, "rows") ?? PlanJson.Number(element, "rows_examined_per_scan");
        var read = PlanJson.Number(element, "r_rows") * loops;
        return new(step, title)
        {
            Table = name,
            Detail = PlanJson.First(element, AttachedCondition, "ref"),
            Condition = PlanJson.Text(element, AttachedCondition),
            Expected = Expected(element, examined),
            Returned = read * PlanJson.Number(element, "r_filtered", Hundred) / Hundred,
            Read = read ?? examined,
            Loops = loops,
            Milliseconds = PlanJson.Number(element, "r_table_time_ms") + PlanJson.Number(element, "r_other_time_ms", 0),
            Children = Children(element),
        };
    }

    /// <summary>Reads the expected number of matching rows.</summary>
    /// <param name="element">Table.</param>
    /// <param name="examined">Expected number of read rows.</param>
    /// <returns>The number, or null when the server knows nothing about the compared values and reports every row.</returns>
    private static double? Expected(JsonElement element, double? examined)
    {
        var share = PlanJson.Number(element, "filtered", Hundred);
        var isUnknown = share >= Hundred && element.TryGetProperty(AttachedCondition, out _);
        return isUnknown ? null : PlanJson.Number(element, "rows_produced_per_join") ?? (examined * share / Hundred);
    }

    /// <summary>Describes how the server finds the rows of a table.</summary>
    /// <param name="access">Name that the server uses, or null.</param>
    /// <param name="table">Table.</param>
    /// <param name="index">Index, or null.</param>
    /// <param name="message">Reason why no table is read, or null.</param>
    /// <returns>Kind and plain description.</returns>
    private static (PlanStep Step, string Title) Describe(string? access, string table, string? index, string? message) => access switch
    {
        "index" => (PlanStep.Scan, $"Read all entries of index {index} of {table}"),
        "range" or "index_merge" => (PlanStep.Index, $"Read a part of index {index} of {table}"),
        "const" or "system" or "eq_ref" => (PlanStep.Index, $"Find one row of {table} through index {index}"),
        "ref" or "ref_or_null" or "fulltext" => (PlanStep.Index, $"Find the rows of {table} through index {index}"),
        null => (PlanStep.Other, message ?? $"Read {table}"),
        _ => (PlanStep.Scan, $"Read every row of {table}"),
    };
}
