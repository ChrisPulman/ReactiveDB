// Copyright (c) 2019-2026 Chris Pulman and contributors. All rights reserved.
// Chris Pulman and contributors licenses this file to you under the MIT license.
// See the LICENSE file in the project root for full license information.

using System.Text.RegularExpressions;

namespace ReactiveDB;

/// <summary>Prunes physical siblings for direct nested field projections.</summary>
public static partial class Parquet
{
    /// <summary>Recognizes a direct field selection without other column dependencies.</summary>
    private static readonly Regex NestedProjectionQuery = new(
        @"\ASELECT\s+([A-Za-z_][A-Za-z_0-9]*(?:\.[A-Za-z_][A-Za-z_0-9]*)*)(?:\s+AS\s+[A-Za-z_][A-Za-z_0-9]*)?\s+FROM\s+input\s*\z",
        RegexOptions.IgnoreCase | RegexOptions.CultureInvariant | RegexOptions.NonBacktracking,
        TimeSpan.FromSeconds(1));

    /// <summary>Exposes ordinary struct fields to SQL binding without materializing rows.</summary>
    /// <param name="schema">Complete preorder schema.</param>
    /// <param name="index">Selected field index.</param>
    /// <param name="read">Reader for the selected field.</param>
    /// <returns>A reader carrying the nested struct schema.</returns>
    internal static Func<IReadOnlyDictionary<string, object?>, object?> BindNestedParquetField(
        List<ParquetSchemaRow> schema,
        int index,
        Func<IReadOnlyDictionary<string, object?>, object?> read)
    {
        var field = schema[index];
        if (!NestedProjectionStruct(field))
        {
            return read;
        }

        var names = new List<string>();
        var readers = new List<Func<IReadOnlyDictionary<string, object?>, object?>>();
        var child = index + 1;
        while (child < schema.Count && schema[child].Depth > field.Depth)
        {
            var current = schema[child];
            object? ReadField(IReadOnlyDictionary<string, object?> row) => SqlStruct.Extract(read(row), current.Name);
            names.Add(current.Name);
            readers.Add(BindNestedParquetField(schema, child, ReadField));
            child++;
            while (child < schema.Count && schema[child].Depth > current.Depth)
            {
                child++;
            }
        }

        return new SqlStructReader<IReadOnlyDictionary<string, object?>>(names, readers, read).Read;
    }

    /// <summary>Retains a selected subtree and its ancestors with original physical leaf ordinals.</summary>
    /// <param name="schema">Validated schema rows.</param>
    /// <param name="plan">Original physical plan.</param>
    /// <param name="sql">Bound query.</param>
    /// <returns>A reduced plan, or null when conservative fallback is required.</returns>
    internal static NestedProjection? PlanNestedProjection(List<ParquetSchemaRow> schema, ParquetNestedPlan plan, string sql)
    {
        var match = NestedProjectionQuery.Match(sql);
        if (!match.Success)
        {
            return null;
        }

        var path = match.Groups[1].Value.Split('.');
        if (path.Length > 1 && NestedProjectionQualified(schema, path))
        {
            return null;
        }

        var projected = new List<ParquetSchemaRow> { schema[0] with { ChildCount = 1 } };
        for (var depth = 1; depth < path.Length; depth++)
        {
            var ancestor = FindNestedProjectionField(schema, path, depth);
            if (ancestor < 0)
            {
                return null;
            }

            if (!NestedProjectionStruct(schema[ancestor]))
            {
                return null;
            }

            projected.Add(schema[ancestor] with { ChildCount = 1 });
        }

        var selected = FindNestedProjectionField(schema, path, path.Length);
        return selected < 0 ? null : CreateNestedProjection(schema, plan, projected, selected);
    }

    /// <summary>Requires an ordinary nonrepeated struct before traversing fields.</summary>
    /// <param name="field">Schema row.</param>
    /// <returns>Whether individual fields have ordinary struct semantics.</returns>
    private static bool NestedProjectionStruct(ParquetSchemaRow field) =>
        !field.PhysicalType.HasValue && field.Repetition != ReadValue2 && !field.LogicalType.HasValue && !field.ConvertedType.HasValue;

    /// <summary>Detects source qualification and literal dotted root names.</summary>
    /// <param name="schema">Complete schema.</param>
    /// <param name="path">Requested path.</param>
    /// <returns>Whether SQL can prefer a root binding over nested field traversal.</returns>
    private static bool NestedProjectionQualified(List<ParquetSchemaRow> schema, string[] path)
    {
        if (path[0].Equals("input", StringComparison.OrdinalIgnoreCase))
        {
            return true;
        }

        foreach (var field in schema)
        {
            if (field.Depth == 1 && field.Name.Contains('.', StringComparison.Ordinal))
            {
                return true;
            }
        }

        return false;
    }

    /// <summary>Resolves one unambiguous path prefix.</summary>
    /// <param name="schema">Validated schema.</param>
    /// <param name="path">SQL field path.</param>
    /// <param name="depth">Prefix length.</param>
    /// <returns>The schema position, or minus one.</returns>
    private static int FindNestedProjectionField(List<ParquetSchemaRow> schema, string[] path, int depth)
    {
        var selected = -1;
        for (var index = 1; index < schema.Count; index++)
        {
            var row = schema[index];
            if (row.Depth != depth || !NestedProjectionPath(row.Path, path, depth))
            {
                continue;
            }

            if (selected >= 0)
            {
                return -1;
            }

            selected = index;
        }

        return selected;
    }

    /// <summary>Compares individual names without flattening dotted identifiers.</summary>
    /// <param name="stored">Physical path.</param>
    /// <param name="path">Requested path.</param>
    /// <param name="depth">Prefix length.</param>
    /// <returns>Whether names match.</returns>
    private static bool NestedProjectionPath(IReadOnlyList<string> stored, string[] path, int depth)
    {
        for (var index = 0; index < depth; index++)
        {
            if (!stored[index].Equals(path[index], StringComparison.OrdinalIgnoreCase))
            {
                return false;
            }
        }

        return true;
    }

    /// <summary>Copies the subtree and selects original leaf positions.</summary>
    /// <param name="schema">Complete schema.</param>
    /// <param name="plan">Original leaves.</param>
    /// <param name="projected">Selected ancestors.</param>
    /// <param name="selected">Selected subtree root.</param>
    /// <returns>Projected schema and physical leaves.</returns>
    private static NestedProjection CreateNestedProjection(List<ParquetSchemaRow> schema, ParquetNestedPlan plan, List<ParquetSchemaRow> projected, int selected)
    {
        var end = selected + 1;
        while (end < schema.Count && schema[end].Depth > schema[selected].Depth)
        {
            end++;
        }

        projected.AddRange(schema.GetRange(selected, end - selected));
        var leaves = new List<ParquetNestedLeaf>();
        foreach (var leaf in plan.Leaves)
        {
            if (leaf.SchemaIndex >= selected && leaf.SchemaIndex < end)
            {
                leaves.Add(leaf);
            }
        }

        return new(projected, leaves);
    }

    /// <summary>A projected schema and original physical leaf locations.</summary>
    /// <param name="Schema">Reduced preorder schema.</param>
    /// <param name="Leaves">Original leaf positions and levels.</param>
    [System.Diagnostics.DebuggerDisplay("Leaves = {Leaves.Count}")]
    internal sealed record NestedProjection(List<ParquetSchemaRow> Schema, IReadOnlyList<ParquetNestedLeaf> Leaves);
}
