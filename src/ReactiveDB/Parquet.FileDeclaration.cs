// Copyright (c) 2019-2026 Chris Pulman and contributors. All rights reserved.
// Chris Pulman and contributors licenses this file to you under the MIT license.
// See the LICENSE file in the project root for full license information.

using System.Runtime.CompilerServices;

namespace ReactiveDB;

/// <summary>Maps Parquet schema fields to optional SQL declarations.</summary>
public static partial class Parquet
{
    /// <summary>Derives a declaration for a top-level field without reading its values.</summary>
    /// <param name="schema">Validated preorder schema.</param>
    /// <param name="index">Field position.</param>
    /// <returns>SQL declaration, or null if the shape is not representable.</returns>
    [MethodImpl(MethodImplOptions.AggressiveInlining)]
    internal static string? FileDeclaration(IReadOnlyList<ParquetSchemaRow> schema, int index) => FileDeclaration(schema, index, false);

    /// <summary>Maps a schema subtree while accounting for repeated fields.</summary>
    /// <param name="schema">Preorder schema.</param>
    /// <param name="index">Field position.</param>
    /// <param name="element">Whether a surrounding collection already accounts for repetition.</param>
    /// <returns>The declaration, when representable.</returns>
    private static string? FileDeclaration(IReadOnlyList<ParquetSchemaRow> schema, int index, bool element)
    {
        const int repeated = 2;
        var row = schema[index];
        var result = FileValueDeclaration(schema, index);
        return result is not null && row.Repetition == repeated && !element ? $"{result}[]" : result;
    }

    /// <summary>Maps a scalar, collection or struct value.</summary>
    /// <param name="schema">Preorder schema.</param>
    /// <param name="index">Field position.</param>
    /// <returns>The declaration, when representable.</returns>
    private static string? FileValueDeclaration(IReadOnlyList<ParquetSchemaRow> schema, int index)
    {
        var row = schema[index];
        if (row.PhysicalType.HasValue)
        {
            return FileScalarDeclaration(row);
        }

        return ParquetCollectionShape.Resolve(schema, index) is { } shape
            ? FileCollectionDeclaration(schema, shape)
            : FileStructDeclaration(schema, index);
    }

    /// <summary>Matches temporal declarations to the values produced by the Parquet reader.</summary>
    /// <param name="row">Physical schema field.</param>
    /// <returns>The SQL declaration.</returns>
    private static string? FileScalarDeclaration(ParquetSchemaRow row)
    {
        const int timeLogical = 7;
        const int timestampMillis = 9;
        const int timestampMicros = 10;
        if (row.LogicalType == timeLogical)
        {
            return "TIME";
        }

        return row.LogicalType is null && (row.ConvertedType is timestampMillis or timestampMicros)
            ? "TIMESTAMP WITH TIME ZONE"
            : SchemaSqlType(row);
    }

    /// <summary>Maps a logical list or map.</summary>
    /// <param name="schema">Preorder schema.</param>
    /// <param name="shape">Validated collection shape.</param>
    /// <returns>The declaration, when representable.</returns>
    private static string? FileCollectionDeclaration(IReadOnlyList<ParquetSchemaRow> schema, ParquetCollectionShape shape)
    {
        if (shape.Kind == "list")
        {
            var element = FileDeclaration(schema, shape.ElementIndex!.Value, shape.ElementIndex == shape.RepeatedIndex);
            return element is null ? null : $"{element}[]";
        }

        if (!shape.ValueIndex.HasValue)
        {
            return null;
        }

        var key = FileDeclaration(schema, shape.KeyIndex!.Value, false);
        var value = FileDeclaration(schema, shape.ValueIndex.Value, false);
        return key is null || value is null ? null : $"MAP({key}, {value})";
    }

    /// <summary>Maps a struct with SQL-compatible child names.</summary>
    /// <param name="schema">Preorder schema.</param>
    /// <param name="index">Struct position.</param>
    /// <returns>The declaration, when representable.</returns>
    private static string? FileStructDeclaration(IReadOnlyList<ParquetSchemaRow> schema, int index)
    {
        var depth = schema[index].Depth;
        var fields = new List<string>();
        for (var child = index + 1; child < schema.Count && schema[child].Depth > depth; child++)
        {
            if (schema[child].Depth != depth + 1)
            {
                continue;
            }

            var name = schema[child].Name;
            var type = FileDeclaration(schema, child, false);
            if (!FileIdentifier(name) || type is null)
            {
                return null;
            }

            fields.Add($"{name} {type}");
        }

        return $"STRUCT({string.Join(", ", fields)})";
    }

    /// <summary>Tests whether a field name can appear unquoted in a SQL declaration.</summary>
    /// <param name="name">Field name.</param>
    /// <returns>Whether the name is representable.</returns>
    private static bool FileIdentifier(string name)
    {
        if (name.Length == 0 || !(char.IsAsciiLetter(name[0]) || name[0] == '_'))
        {
            return false;
        }

        foreach (var character in name)
        {
            if (!char.IsAsciiLetterOrDigit(character) && character != '_')
            {
                return false;
            }
        }

        return true;
    }
}
