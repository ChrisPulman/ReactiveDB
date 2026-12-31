// Copyright (c) 2019-2026 Chris Pulman and contributors. All rights reserved.
// Chris Pulman and contributors licenses this file to you under the MIT license.
// See the LICENSE file in the project root for full license information.

using System.Collections.Frozen;
using System.Text.RegularExpressions;

namespace ReactiveDB;

/// <summary>Prunes physical siblings for nested fields and supported SQL expressions.</summary>
public static partial class Parquet
{
    /// <summary>Bound source name in a stream query.</summary>
    private const string ProjectionInput = "input";

    /// <summary>Recognizes a direct field selection without other column dependencies.</summary>
    private static readonly Regex NestedProjectionQuery = new(
        @"\ASELECT\s+([A-Za-z_][A-Za-z_0-9]*(?:\.[A-Za-z_][A-Za-z_0-9]*)*)(?:\s+AS\s+[A-Za-z_][A-Za-z_0-9]*)?\s+FROM\s+input\s*\z",
        RegexOptions.IgnoreCase | RegexOptions.CultureInvariant | RegexOptions.NonBacktracking);

    /// <summary>Recognizes a field-only transform with one lambda parameter.</summary>
    private static readonly Regex NestedListProjection = new(
        @"\b(?:list_transform|array_transform|list_apply|array_apply)\s*\(\s*([A-Za-z_][A-Za-z_0-9]*)\s*,\s*lambda\s+([A-Za-z_][A-Za-z_0-9]*)\s*:"
        + @"\s*struct_extract\s*\(\s*([A-Za-z_][A-Za-z_0-9]*)\s*,\s*'([A-Za-z_][A-Za-z_0-9]*)'\s*\)\s*\)",
        RegexOptions.IgnoreCase | RegexOptions.CultureInvariant | RegexOptions.NonBacktracking);

    /// <summary>Skips string literals and retains complete unquoted identifier paths.</summary>
    private static readonly Regex ProjectionDependencyTokens = new(
        @"'(?:''|[^'])*'|[A-Za-z_][A-Za-z_0-9]*(?:\.[A-Za-z_][A-Za-z_0-9]*)*",
        RegexOptions.CultureInvariant | RegexOptions.NonBacktracking);

    /// <summary>Words of queries whose text does not name every column that they read.</summary>
    private static readonly FrozenSet<string> UnnamedColumnWords = FrozenSet.ToFrozenSet(["JOIN", "UNION", "WITH", "COLUMNS"], StringComparer.OrdinalIgnoreCase);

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
        foreach (var field in schema)
        {
            if (!SimpleProjectionName(field.Name))
            {
                return null;
            }
        }

        var match = NestedProjectionQuery.Match(sql);
        if (!match.Success)
        {
            return PlanExpressionProjection(schema, plan, sql);
        }

        var path = match.Groups[1].Value.Split('.');
        if (path.Length > 1 && path[0].Equals(ProjectionInput, StringComparison.OrdinalIgnoreCase))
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

    /// <summary>Collects conservative dependencies from expressions and residual clauses.</summary>
    /// <param name="schema">Validated schema.</param>
    /// <param name="plan">Original physical leaves.</param>
    /// <param name="sql">Bound SQL.</param>
    /// <returns>A reduced tree, or null for syntax requiring complete binding.</returns>
    private static NestedProjection? PlanExpressionProjection(List<ParquetSchemaRow> schema, ParquetNestedPlan plan, string sql)
    {
        if (!SupportsExpressionProjection(sql) || FindNestedProjectionField(schema, [ProjectionInput], 1) >= 0)
        {
            return null;
        }

        var include = new bool[schema.Count];
        var rewritten = NestedListProjection.Replace(sql, match => ProjectionLiteral(sql, match.Index) ? match.Value : SelectListProjection(schema, include, match));
        return CollectExpressionDependencies(schema, include, rewritten) ? MaterializeExpressionProjection(schema, plan, include) : null;
    }

    /// <summary>Marks one supported transform and hides its complete-list dependency.</summary>
    /// <param name="schema">Validated schema.</param>
    /// <param name="include">Retained nodes.</param>
    /// <param name="match">Matched list transform.</param>
    /// <returns>A constant placeholder, or the unchanged expression.</returns>
    private static string SelectListProjection(List<ParquetSchemaRow> schema, bool[] include, Match match)
    {
        var collection = FindNestedProjectionField(schema, [match.Groups[1].Value], 1);
        if (!match.Groups[2].Value.Equals(match.Groups[3].Value, StringComparison.OrdinalIgnoreCase)
            || collection < 0 || ParquetCollectionShape.Resolve(schema, collection) is not { ElementIndex: { } element }
            || !NestedProjectionStruct(schema[element]))
        {
            return match.Value;
        }

        var path = new List<string>(schema[element].Path) { match.Groups[4].Value };
        var selected = FindNestedProjectionField(schema, path.ToArray(), path.Count);
        if (selected < 0)
        {
            return match.Value;
        }

        IncludeProjectionSubtree(schema, include, selected);
        return "NULL";
    }

    /// <summary>Collects all ordinary field paths, retaining unknown syntax conservatively.</summary>
    /// <param name="schema">Validated schema.</param>
    /// <param name="include">Retained nodes.</param>
    /// <param name="sql">SQL with selected transforms removed.</param>
    /// <returns>Whether every path can be interpreted safely.</returns>
    private static bool CollectExpressionDependencies(List<ParquetSchemaRow> schema, bool[] include, string sql)
    {
        var tokens = ProjectionDependencyTokens.Matches(sql);
        for (var index = 0; index < tokens.Count; index++)
        {
            var token = tokens[index];
            if (token.Value[0] == '\'')
            {
                continue;
            }

            var path = token.Value.Split('.');
            if (path[0].Equals(ProjectionInput, StringComparison.OrdinalIgnoreCase) && path.Length > 1)
            {
                path = path[1..];
            }

            var root = FindNestedProjectionField(schema, path, 1);
            if (root < 0)
            {
                if (path.Length > 1)
                {
                    return false;
                }

                continue;
            }

            var selected = ResolveExpressionPath(schema, path);
            if (selected < 0)
            {
                return false;
            }

            IncludeProjectionSubtree(schema, include, selected);
        }

        return true;
    }

    /// <summary>Restricts lexical dependency collection to unambiguous ASCII queries.</summary>
    /// <param name="sql">Bound SQL.</param>
    /// <returns>Whether dependency collection can safely proceed.</returns>
    private static bool SupportsExpressionProjection(string sql)
    {
        foreach (var character in sql)
        {
            if (character > '\u007F' || character is '"' or '*')
            {
                return false;
            }
        }

        return NamesEveryColumn(ProjectionDependencyTokens.Matches(sql));
    }

    /// <summary>Requires one explicit select list, because subqueries, implicit stars and COLUMNS read columns without naming them.</summary>
    /// <param name="tokens">Literals and identifier paths of the query.</param>
    /// <returns>Whether the identifiers include every column that the query reads.</returns>
    private static bool NamesEveryColumn(MatchCollection tokens)
    {
        var selections = 0;
        var sources = 0;
        for (var index = 0; index < tokens.Count; index++)
        {
            var token = tokens[index].Value;
            if (UnnamedColumnWords.Contains(token))
            {
                return false;
            }

            selections += token.Equals("SELECT", StringComparison.OrdinalIgnoreCase) ? 1 : 0;
            sources += token.Equals("FROM", StringComparison.OrdinalIgnoreCase) ? 1 : 0;
        }

        return selections == 1 && sources == 1;
    }

    /// <summary>Identifies a match embedded in a quoted SQL literal.</summary>
    /// <param name="sql">Bound SQL.</param>
    /// <param name="offset">Candidate transform offset.</param>
    /// <returns>Whether the candidate lies inside a literal token.</returns>
    private static bool ProjectionLiteral(string sql, int offset)
    {
        var literal = false;
        for (var index = 0; index < offset; index++)
        {
            if (sql[index] == '\'')
            {
                literal = !literal;
            }
        }

        return literal;
    }

    /// <summary>Rejects traversal through semantic collection wrappers.</summary>
    /// <param name="schema">Validated schema.</param>
    /// <param name="path">SQL field path.</param>
    /// <returns>Selected field or minus one.</returns>
    private static int ResolveExpressionPath(List<ParquetSchemaRow> schema, string[] path)
    {
        for (var depth = 1; depth < path.Length; depth++)
        {
            var ancestor = FindNestedProjectionField(schema, path, depth);
            if (ancestor < 0 || !NestedProjectionStruct(schema[ancestor]))
            {
                return -1;
            }
        }

        return FindNestedProjectionField(schema, path, path.Length);
    }

    /// <summary>Retains ancestors and original annotations in a reduced reconstruction tree.</summary>
    /// <param name="schema">Original schema.</param>
    /// <param name="plan">Original leaves.</param>
    /// <param name="include">Retained nodes.</param>
    /// <returns>Reduced tree or null for an empty dependency set.</returns>
    private static NestedProjection? MaterializeExpressionProjection(List<ParquetSchemaRow> schema, ParquetNestedPlan plan, bool[] include)
    {
        var counts = new int[schema.Count];
        for (var index = schema.Count - 1; index > 0; index--)
        {
            if (!include[index])
            {
                continue;
            }

            var parent = index - 1;
            while (schema[parent].Depth >= schema[index].Depth)
            {
                parent--;
            }

            include[parent] = true;
            counts[parent]++;
        }

        if (!include[0])
        {
            return null;
        }

        var projected = new List<ParquetSchemaRow>();
        for (var index = 0; index < schema.Count; index++)
        {
            if (include[index])
            {
                projected.Add(schema[index] with { ChildCount = counts[index] });
            }
        }

        var leaves = new List<ParquetNestedLeaf>();
        foreach (var leaf in plan.Leaves)
        {
            if (include[leaf.SchemaIndex])
            {
                leaves.Add(leaf);
            }
        }

        return new(projected, leaves);
    }

    /// <summary>Marks the whole value selected by one dependency.</summary>
    /// <param name="schema">Preorder schema.</param>
    /// <param name="include">Retained nodes.</param>
    /// <param name="selected">Selected subtree root.</param>
    private static void IncludeProjectionSubtree(List<ParquetSchemaRow> schema, bool[] include, int selected)
    {
        include[selected] = true;
        for (var index = selected + 1; index < schema.Count && schema[index].Depth > schema[selected].Depth; index++)
        {
            include[index] = true;
        }
    }

    /// <summary>Requires an ordinary nonrepeated struct before traversing fields.</summary>
    /// <param name="field">Schema row.</param>
    /// <returns>Whether individual fields have ordinary struct semantics.</returns>
    private static bool NestedProjectionStruct(ParquetSchemaRow field) =>
        !field.PhysicalType.HasValue && field.Repetition != ReadValue2 && !field.LogicalType.HasValue && !field.ConvertedType.HasValue;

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
