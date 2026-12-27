// Copyright (c) 2019-2026 Chris Pulman and contributors. All rights reserved.
// Chris Pulman and contributors licenses this file to you under the MIT license.
// See the LICENSE file in the project root for full license information.

using System.Buffers;
using System.Collections.Frozen;
using System.Globalization;
using System.Text;
using System.Text.Json;

namespace ReactiveDB;

/// <summary>Writes a versioned plan document. The published schema is docs/schemas/explain-v1.schema.json.</summary>
internal static class SqlExplainJson
{
    /// <summary>Document version, raised when an existing member changes its meaning or type.</summary>
    internal const int Version = 1;

    /// <summary>Estimate that every operator reports outside its properties.</summary>
    private const string Estimate = "scan_estimated_rows";

    /// <summary>Fields that repeat within one operator.</summary>
    private static readonly string[] Lists = ["scan_considered", "scan_rejected"];

    /// <summary>Fields with True or False.</summary>
    private static readonly FrozenSet<string> Flags = FrozenSet.ToFrozenSet(
        ["filter", "aggregate", "window", "statistics_fresh", "approximate"],
        StringComparer.Ordinal);

    /// <summary>Fields with a number, or with text such as none or unknown when there is no number.</summary>
    private static readonly FrozenSet<string> Numbers = FrozenSet.ToFrozenSet(
        [
            "order", "limit", "offset", "vectorized_batches", "aggregate_workers", "scan_candidate_rows", "statistics_version",
            "filter_estimated_rows", "declared_recall", "measured_recall", "search_breadth",
        ],
        StringComparer.Ordinal);

    /// <summary>Writes one plan.</summary>
    /// <param name="fields">Recorded fields and scope markers.</param>
    /// <param name="columns">Result columns as name and type.</param>
    /// <param name="execution">Measured metrics, or null when the statement was only bound.</param>
    /// <returns>JSON text.</returns>
    internal static string Write(List<object?[]> fields, List<object?[]> columns, SqlExplainMetrics? execution)
    {
        var root = SqlExplainTree.Build(fields, execution is not null);
        root.Rows = execution?.Rows;
        root.Role = "root";
        var buffer = new ArrayBufferWriter<byte>();
        using (var writer = new Utf8JsonWriter(buffer))
        {
            writer.WriteStartObject();
            writer.WriteString("format", "reactivedb-explain");
            writer.WriteNumber("version", Version);
            writer.WriteString("mode", execution is null ? "plan" : "analyze");
            writer.WriteStartObject("units");
            writer.WriteString("rows", "count");
            writer.WriteString("time", "milliseconds");
            writer.WriteString("memory", "bytes");
            writer.WriteEndObject();
            WriteColumns(writer, columns);
            WriteNodes(writer, root);
            WriteExecution(writer, execution);
            writer.WriteEndObject();
        }

        return Encoding.UTF8.GetString(buffer.WrittenSpan);
    }

    /// <summary>Writes the result schema.</summary>
    /// <param name="writer">Destination.</param>
    /// <param name="columns">Result columns as name and type.</param>
    private static void WriteColumns(Utf8JsonWriter writer, List<object?[]> columns)
    {
        writer.WriteStartArray("columns");
        foreach (var column in columns)
        {
            writer.WriteStartObject();
            writer.WriteString("name", (string?)column[0]);
            writer.WriteString("type", (string?)column[1]);
            writer.WriteEndObject();
        }

        writer.WriteEndArray();
    }

    /// <summary>Writes the operators as a flat list, parents first, so deep plans do not nest.</summary>
    /// <param name="writer">Destination.</param>
    /// <param name="root">Final operator.</param>
    private static void WriteNodes(Utf8JsonWriter writer, SqlExplainNode root)
    {
        writer.WriteStartArray("nodes");
        var pending = new Stack<(SqlExplainNode Node, int? Parent)>([(root, null)]);
        var id = 0;
        while (pending.TryPop(out var item))
        {
            WriteNode(writer, item.Node, id, item.Parent);
            for (var index = item.Node.Inputs.Count - 1; index >= 0; index--)
            {
                pending.Push((item.Node.Inputs[index], id));
            }

            id++;
        }

        writer.WriteEndArray();
    }

    /// <summary>Writes one operator.</summary>
    /// <param name="writer">Destination.</param>
    /// <param name="node">Operator.</param>
    /// <param name="id">Position in the plan.</param>
    /// <param name="parent">Position of the parent, or null for the root.</param>
    private static void WriteNode(Utf8JsonWriter writer, SqlExplainNode node, int id, int? parent)
    {
        writer.WriteStartObject();
        writer.WriteNumber("id", id);
        WriteNumber(writer, nameof(parent), parent);
        writer.WriteString("role", node.Role);
        writer.WriteString("operator", node.Operator);
        WriteNumber(writer, "estimated_rows", Number(node.Properties.Find(static property => property.Name == Estimate).Value));
        WriteNumber(writer, "actual_rows", node.Rows);
        writer.WriteStartObject("properties");
        foreach (var (name, value) in node.Properties)
        {
            if (name != Estimate && Array.IndexOf(Lists, name) < 0)
            {
                WriteProperty(writer, name, value);
            }
        }

        foreach (var name in Lists)
        {
            WriteList(writer, name, node.Properties.FindAll(property => property.Name == name));
        }

        writer.WriteEndObject();
        writer.WriteEndObject();
    }

    /// <summary>Writes a repeated field once, as an array.</summary>
    /// <param name="writer">Destination.</param>
    /// <param name="name">Field name.</param>
    /// <param name="values">All values.</param>
    private static void WriteList(Utf8JsonWriter writer, string name, List<(string Name, object? Value)> values)
    {
        if (values.Count == 0)
        {
            return;
        }

        writer.WriteStartArray(name);
        foreach (var (_, value) in values)
        {
            writer.WriteStringValue((string?)value);
        }

        writer.WriteEndArray();
    }

    /// <summary>Writes a field with its JSON type.</summary>
    /// <param name="writer">Destination.</param>
    /// <param name="name">Field name.</param>
    /// <param name="value">Recorded value.</param>
    private static void WriteProperty(Utf8JsonWriter writer, string name, object? value)
    {
        if (Flags.Contains(name))
        {
            writer.WriteBoolean(name, Equals(value, bool.TrueString));
        }
        else if (Numbers.Contains(name))
        {
            var number = Number(value);
            WriteNumber(writer, name, name == "limit" && number == int.MaxValue ? null : number);
        }
        else
        {
            writer.WriteString(name, (string?)value);
        }
    }

    /// <summary>Reads a recorded number.</summary>
    /// <param name="value">Counter, invariant text or null.</param>
    /// <returns>The number, or null when it is not known.</returns>
    private static decimal? Number(object? value) =>
        decimal.TryParse(Convert.ToString(value, CultureInfo.InvariantCulture), NumberStyles.Float, CultureInfo.InvariantCulture, out var number) ? number : null;

    /// <summary>Writes the measured metrics.</summary>
    /// <param name="writer">Destination.</param>
    /// <param name="execution">Metrics, or null when the statement was only bound.</param>
    private static void WriteExecution(Utf8JsonWriter writer, SqlExplainMetrics? execution)
    {
        if (execution is not { } metrics)
        {
            writer.WriteNull("execution");
            return;
        }

        writer.WriteStartObject("execution");
        writer.WriteNumber("output_rows", metrics.Rows);
        writer.WriteNumber("elapsed_ms", metrics.Milliseconds);
        WriteNumber(writer, "peak_reserved_bytes", metrics.PeakBytes);
        WriteNumber(writer, "spill_bytes_written", metrics.SpillBytes);
        writer.WriteEndObject();
    }

    /// <summary>Writes a number, or an explicit null when it is not known.</summary>
    /// <param name="writer">Destination.</param>
    /// <param name="name">Member name.</param>
    /// <param name="value">Value.</param>
    private static void WriteNumber(Utf8JsonWriter writer, string name, decimal? value)
    {
        if (value is { } number)
        {
            writer.WriteNumber(name, number);
        }
        else
        {
            writer.WriteNull(name);
        }
    }
}
