// Copyright (c) 2019-2026 Chris Pulman and contributors. All rights reserved.
// Chris Pulman and contributors licenses this file to you under the MIT license.
// See the LICENSE file in the project root for full license information.

using System.Globalization;

namespace ReactiveDB.UI.Data.Charts.Plans;

/// <summary>Reads the keys and values that ReactiveDB returns for EXPLAIN.</summary>
internal static class NativePlan
{
    /// <summary>Number that stands for a missing limit.</summary>
    private const string NoLimit = "2147483647";

    /// <summary>Key of the kind of a read.</summary>
    private const string ScanKey = "scan";

    /// <summary>Key of the last fact of a step, except for the number of batches.</summary>
    private const string LastKey = "vectorized";

    /// <summary>Description of a later step without a table. The engine reports a function that supplies rows in the same way as the work with the rows of all earlier steps.</summary>
    private const string LaterRows = "Work with these rows, or get others from a function or file";

    /// <summary>Value of a fact that applies.</summary>
    private const string Yes = "True";

    /// <summary>Reads a plan.</summary>
    /// <param name="rows">Keys and values.</param>
    /// <param name="tables">Tables in the order of the statement.</param>
    /// <returns>The plan.</returns>
    internal static PlanResult Read(IReadOnlyList<(string Key, string Value)> rows, IReadOnlyList<PlanTable> tables)
    {
        var steps = Separate(rows, out var summary);
        var scans = steps.FindAll(static step => step.ContainsKey(ScanKey)).Count;
        var nodes = new List<PlanNode>(steps.Count);
        var scan = 0;
        foreach (var step in steps)
        {
            // Without a name in the plan, tables can only be matched when each one is read once.
            var table = step.ContainsKey(ScanKey) && scans == tables.Count ? tables[scan] : null;
            scan += step.ContainsKey(ScanKey) ? 1 : 0;
            var node = Node(step, table, tables.Count == 1 ? $"a table behind {tables[0].Name}" : "a table", nodes.Count == 0);

            // A later step without a table that only passes the rows on explains nothing.
            if (node.Title != LaterRows || node.Detail is not null)
            {
                nodes.Add(node);
            }
        }

        var returned = Number(summary, "actual_rows");
        var elapsed = Number(summary, "elapsed_ms");
        if (steps.Count == 1)
        {
            nodes[0] = nodes[0] with { Returned = returned, Milliseconds = elapsed };
        }

        var source = new System.Text.StringBuilder();
        foreach (var (key, value) in rows)
        {
            _ = source.Append(key).Append(": ").Append(value).Append('\n');
        }

        return new(nodes, source.ToString().TrimEnd())
        {
            Returned = returned,
            Milliseconds = elapsed,
            Note = steps.Count > 1 ? "ReactiveDB reads the tables like this. Its plan does not show how it combines, groups and sorts their rows afterwards." : null,
        };
    }

    /// <summary>Divides the facts into steps.</summary>
    /// <param name="rows">Keys and values.</param>
    /// <param name="summary">Receives the facts of the whole query.</param>
    /// <returns>The facts of each step.</returns>
    private static List<Dictionary<string, string>> Separate(IReadOnlyList<(string Key, string Value)> rows, out Dictionary<string, string> summary)
    {
        var steps = new List<Dictionary<string, string>>();
        summary = [];
        Dictionary<string, string>? step = null;
        foreach (var (key, value) in rows)
        {
            if (key is "result" or "actual_rows" or "elapsed_ms")
            {
                summary[key] = value;
                continue;
            }

            if (step is null || (step.ContainsKey(LastKey) && key is not "vectorized_batches"))
            {
                step = [];
                steps.Add(step);
            }

            step[key] = value;
        }

        return steps;
    }

    /// <summary>Describes a step.</summary>
    /// <param name="step">Facts.</param>
    /// <param name="table">Table, or null when it is not known.</param>
    /// <param name="unknown">Description of an unknown table.</param>
    /// <param name="isFirst">Whether no step comes before it.</param>
    /// <returns>The step.</returns>
    private static PlanNode Node(Dictionary<string, string> step, PlanTable? table, string unknown, bool isFirst)
    {
        var (kind, title) = Describe(step.GetValueOrDefault(ScanKey), table?.Name ?? unknown, step.GetValueOrDefault("scan_index"), isFirst);
        var isFiltered = step.GetValueOrDefault("filter") == Yes && step.GetValueOrDefault("scan_residual") is not "none";
        return new(kind, title)
        {
            Table = table?.Alias,
            Schema = table?.Schema,
            Detail = Detail(step, isFiltered),
            IsSentence = true,
            IsCounted = true,
            Condition = isFiltered ? string.Empty : null,
            Expected = Number(step, "filter_estimated_rows") ?? Number(step, isFiltered ? string.Empty : "scan_estimated_rows"),
            Read = Number(step, "source_rows") ?? Number(step, "scan_candidate_rows"),
        };
    }

    /// <summary>Describes a read.</summary>
    /// <param name="scan">Name that the engine uses, or null.</param>
    /// <param name="table">Table.</param>
    /// <param name="index">Index, or null.</param>
    /// <param name="isFirst">Whether no step comes before it.</param>
    /// <returns>Kind and plain description.</returns>
    private static (PlanStep Step, string Title) Describe(string? scan, string table, string? index, bool isFirst) => scan switch
    {
        null when !isFirst => (PlanStep.Other, LaterRows),

        // The engine reports nothing about the files and functions that supply rows.
        null => (PlanStep.Other, "Calculate the rows or read them from files"),
        "sequential" => (PlanStep.Scan, $"Read every row of {table}"),
        "primary index" => (PlanStep.Index, $"Find the rows of {table} through the primary key"),
        _ => (PlanStep.Index, $"Find the rows of {table} through index {index}"),
    };

    /// <summary>Lists the work after the read.</summary>
    /// <param name="step">Facts.</param>
    /// <param name="isFiltered">Whether the read returns rows that do not match.</param>
    /// <returns>A sentence, or null.</returns>
    private static string? Detail(Dictionary<string, string> step, bool isFiltered)
    {
        var parts = new List<string>();
        AddIf(isFiltered, "keep the matching rows");
        AddIf(step.GetValueOrDefault("aggregate") == Yes, "calculate totals");
        AddIf(step.GetValueOrDefault("window") == Yes, "calculate over neighboring rows");
        AddIf(step.GetValueOrDefault("order") is not (null or "0"), "sort");
        AddIf(step.GetValueOrDefault("offset") is not (null or "0"), $"skip {step.GetValueOrDefault("offset")}");
        AddIf(step.GetValueOrDefault("limit") is not (null or NoLimit), $"stop after {step.GetValueOrDefault("limit")}");
        return parts.Count == 0 ? null : $"Then {string.Join(", ", parts)}";

        void AddIf(bool applies, string text)
        {
            if (applies)
            {
                parts.Add(text);
            }
        }
    }

    /// <summary>Reads a number.</summary>
    /// <param name="facts">Facts.</param>
    /// <param name="key">Name of the fact.</param>
    /// <returns>The number, or null.</returns>
    private static double? Number(Dictionary<string, string> facts, string key) =>
        facts.TryGetValue(key, out var text) && double.TryParse(text, NumberStyles.Float, CultureInfo.InvariantCulture, out var number) ? number : null;
}
