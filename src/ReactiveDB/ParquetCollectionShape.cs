// Copyright (c) 2019-2026 Chris Pulman and contributors. All rights reserved.
// Chris Pulman and contributors licenses this file to you under the MIT license.
// See the LICENSE file in the project root for full license information.

namespace ReactiveDB;

/// <summary>Describes a collection using full preorder schema indices.</summary>
/// <param name="Kind">The collection kind.</param>
/// <param name="RepeatedIndex">The repeated field.</param>
/// <param name="ElementIndex">The list element, when applicable.</param>
/// <param name="KeyIndex">The map key, when applicable.</param>
/// <param name="ValueIndex">The optional map value.</param>
internal sealed record ParquetCollectionShape(string Kind, int RepeatedIndex, int? ElementIndex, int? KeyIndex, int? ValueIndex)
{
    /// <summary>The repeated repetition identifier.</summary>
    private const int Repeated = 2;

    /// <summary>The map field count.</summary>
    private const int PairSize = 2;

    /// <summary>Resolves an annotated collection, or returns null for an ordinary field.</summary>
    /// <param name="schema">The preorder schema.</param>
    /// <param name="groupIndex">The collection group index.</param>
    /// <returns>The resolved shape.</returns>
    /// <exception cref="FormatException">The collection is malformed.</exception>
    internal static ParquetCollectionShape? Resolve(IReadOnlyList<ParquetSchemaRow> schema, int groupIndex)
    {
        ArgumentNullException.ThrowIfNull(schema);
        ArgumentOutOfRangeException.ThrowIfNegative(groupIndex);
        ArgumentOutOfRangeException.ThrowIfGreaterThanOrEqual(groupIndex, schema.Count);
        var group = schema[groupIndex];
        if (IsMapEntry(schema, groupIndex))
        {
            return null;
        }

        var list = IsList(group);
        var map = IsMap(group);
        if (!list && !map)
        {
            return null;
        }

        var children = Children(schema, groupIndex);
        if ((list && map) || group.PhysicalType.HasValue || children.Count != 1)
        {
            throw Invalid(group);
        }

        var repeatedIndex = children[0];
        var repeated = schema[repeatedIndex];
        if (repeated.Repetition != Repeated)
        {
            throw Invalid(repeated);
        }

        var fields = Children(schema, repeatedIndex);
        return list ? ResolveList(schema, group, repeatedIndex, fields) : ResolveMap(schema, repeatedIndex, fields);
    }

    /// <summary>Recognizes a historical map entry annotation inside a map.</summary>
    /// <param name="schema">The schema.</param>
    /// <param name="index">The entry index.</param>
    /// <returns>Whether the row is a map entry.</returns>
    private static bool IsMapEntry(IReadOnlyList<ParquetSchemaRow> schema, int index)
    {
        const int entryType = 2;
        var row = schema[index];
        if (row.ConvertedType != entryType)
        {
            return false;
        }

        for (var parent = index - 1; parent >= 0; parent--)
        {
            if (schema[parent].Depth < row.Depth)
            {
                return IsMap(schema[parent]);
            }
        }

        return false;
    }

    /// <summary>Identifies list annotations.</summary>
    /// <param name="row">The row.</param>
    /// <returns>Whether it is a list.</returns>
    private static bool IsList(ParquetSchemaRow row)
    {
        const int listType = 3;
        const int vectorType = 20;
        return row.LogicalType is listType or vectorType || row.ConvertedType == listType;
    }

    /// <summary>Identifies map annotations.</summary>
    /// <param name="row">The row.</param>
    /// <returns>Whether it is a map.</returns>
    private static bool IsMap(ParquetSchemaRow row)
    {
        const int mapType = 2;
        return row.LogicalType == mapType || row.ConvertedType is 1 or mapType;
    }

    /// <summary>Resolves list compatibility wrappers.</summary>
    /// <param name="schema">The schema.</param>
    /// <param name="group">The outer group.</param>
    /// <param name="repeatedIndex">The wrapper.</param>
    /// <param name="fields">The wrapper children.</param>
    /// <returns>The list shape.</returns>
    private static ParquetCollectionShape ResolveList(IReadOnlyList<ParquetSchemaRow> schema, ParquetSchemaRow group, int repeatedIndex, List<int> fields)
    {
        var repeated = schema[repeatedIndex];
        var element = repeatedIndex;
        if (!repeated.PhysicalType.HasValue && fields.Count == 1 && schema[fields[0]].Repetition != Repeated && repeated.Name != "array" && repeated.Name != $"{group.Name}_tuple")
        {
            element = fields[0];
        }
        else if (!repeated.PhysicalType.HasValue && fields.Count == 0)
        {
            throw Invalid(repeated);
        }

        return new("list", repeatedIndex, element, null, null);
    }

    /// <summary>Resolves map fields.</summary>
    /// <param name="schema">The schema.</param>
    /// <param name="repeatedIndex">The entries.</param>
    /// <param name="fields">The entry fields.</param>
    /// <returns>The map shape.</returns>
    private static ParquetCollectionShape ResolveMap(IReadOnlyList<ParquetSchemaRow> schema, int repeatedIndex, List<int> fields)
    {
        var repeated = schema[repeatedIndex];
        if (repeated.PhysicalType.HasValue || fields.Count is < 1 or > PairSize || schema[fields[0]].Repetition != 0)
        {
            throw Invalid(repeated);
        }

        int? value = null;
        if (fields.Count == PairSize)
        {
            value = fields[1];
            if (schema[value.Value].Repetition is not (0 or 1))
            {
                throw Invalid(schema[value.Value]);
            }
        }

        return new("map", repeatedIndex, null, fields[0], value);
    }

    /// <summary>Finds immediate children and checks declared arity.</summary>
    /// <param name="schema">The schema.</param>
    /// <param name="index">The parent.</param>
    /// <returns>Immediate child indices.</returns>
    private static List<int> Children(IReadOnlyList<ParquetSchemaRow> schema, int index)
    {
        var row = schema[index];
        var result = new List<int>();
        for (var next = index + 1; next < schema.Count && schema[next].Depth > row.Depth; next++)
        {
            if (schema[next].Depth == row.Depth + 1)
            {
                result.Add(next);
            }
        }

        if (result.Count != row.ChildCount)
        {
            throw Invalid(row);
        }

        return result;
    }

    /// <summary>Creates a path-aware schema error.</summary>
    /// <param name="row">The invalid row.</param>
    /// <returns>The error.</returns>
    private static FormatException Invalid(ParquetSchemaRow row) => new($"Invalid collection shape at '{string.Join(".", row.Path)}'.");
}
