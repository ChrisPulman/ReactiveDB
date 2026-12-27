// Copyright (c) 2019-2026 Chris Pulman and contributors. All rights reserved.
// Chris Pulman and contributors licenses this file to you under the MIT license.
// See the LICENSE file in the project root for full license information.

using System.Text.Json;

namespace ReactiveDB;

/// <summary>Reads and writes Apache Avro object container files.</summary>
public static partial class AvroFile
{
    /// <summary>Materializes a reader default with independent mutable values.</summary>
    /// <param name="schema">Resolved reader schema.</param>
    /// <param name="value">JSON default.</param>
    /// <param name="depth">Current enclosing value depth.</param>
    /// <param name="source">Enclosing decoded block and its allocation allowance.</param>
    /// <returns>The physical default value.</returns>
    /// <exception cref="InvalidDataException">The default is invalid or exceeds the nesting or expansion limits.</exception>
    [System.Runtime.CompilerServices.MethodImpl(System.Runtime.CompilerServices.MethodImplOptions.AggressiveInlining)]
    private static object? DefaultValue(Node schema, JsonElement value, int depth, Stream source) =>
        DefaultValueCore(schema, value, depth, GetAllocationBudget(source));

    /// <summary>Materializes one default while sharing an expansion budget with all descendants.</summary>
    /// <param name="schema">Resolved schema.</param>
    /// <param name="value">JSON default.</param>
    /// <param name="depth">Current enclosing value depth.</param>
    /// <param name="budget">Remaining expansion budget.</param>
    /// <returns>The physical value.</returns>
    private static object? DefaultValueCore(Node schema, JsonElement value, int depth, AllocationBudget budget)
    {
        budget.Charge(RecordAllocationBytes);
        return schema.Kind switch
        {
            "union" => DefaultUnion(schema, value, depth, budget),
            "record" => DefaultRecord(schema, value, Enter(depth), budget),
            "array" => DefaultArray(schema, value, Enter(depth), budget),
            "map" => DefaultMap(schema, value, Enter(depth), budget),
            _ => DefaultScalar(schema, value, budget),
        };
    }

    /// <summary>Materializes a scalar and accounts for copied text and binary content.</summary>
    /// <param name="schema">Scalar schema.</param>
    /// <param name="value">JSON default.</param>
    /// <param name="budget">Remaining expansion budget.</param>
    /// <returns>The physical scalar.</returns>
    private static object? DefaultScalar(Node schema, JsonElement value, AllocationBudget budget)
    {
        var result = ScalarDefault(schema, value);
        if (result is byte[] bytes)
        {
            budget.Charge(bytes.Length);
        }
        else if (result is string text)
        {
            budget.Charge(text.Length);
        }

        return schema.Conversion is { } conversion ? conversion.ConvertValue(result!) : result;
    }

    /// <summary>Tries compatible union branches in declaration order.</summary>
    /// <param name="schema">Union schema.</param>
    /// <param name="value">JSON default.</param>
    /// <param name="depth">Current enclosing value depth.</param>
    /// <param name="budget">Remaining expansion budget.</param>
    /// <returns>The selected physical branch.</returns>
    /// <exception cref="InvalidDataException">No branch accepts the default.</exception>
    private static object? DefaultUnion(Node schema, JsonElement value, int depth, AllocationBudget budget)
    {
        var branches = UnionBranches(schema);
        for (var index = 0; index < branches.Length; index++)
        {
            if ((branches[index].Kind == "null") != (value.ValueKind == JsonValueKind.Null))
            {
                continue;
            }

            try
            {
                var result = DefaultValueCore(branches[index], value, depth, budget);
                return schema.Branches is null ? result : new AvroUnion(index, result);
            }
            catch (InvalidDataException)
            {
                // The next compatible branch may accept the same JSON shape.
            }
        }

        throw new InvalidDataException("Avro union default does not match a branch.");
    }

    /// <summary>Materializes an array default in source order.</summary>
    /// <param name="schema">Array schema.</param>
    /// <param name="value">JSON default.</param>
    /// <param name="depth">Current value depth.</param>
    /// <param name="budget">Remaining expansion budget.</param>
    /// <returns>A new array of physical values.</returns>
    /// <exception cref="InvalidDataException">The default shape or size is invalid.</exception>
    private static object?[] DefaultArray(Node schema, JsonElement value, int depth, AllocationBudget budget)
    {
        if (value.ValueKind != JsonValueKind.Array || value.GetArrayLength() > MaximumEntries)
        {
            throw new InvalidDataException("Invalid Avro array default.");
        }

        budget.Charge((long)value.GetArrayLength() * ArrayAllocationBytes);
        var result = new object?[value.GetArrayLength()];
        var index = 0;
        foreach (var element in value.EnumerateArray())
        {
            result[index] = DefaultValueCore(schema.Element!, element, depth, budget);
            index++;
        }

        return result;
    }

    /// <summary>Materializes a map default with unique keys.</summary>
    /// <param name="schema">Map schema.</param>
    /// <param name="value">JSON default.</param>
    /// <param name="depth">Current value depth.</param>
    /// <param name="budget">Remaining expansion budget.</param>
    /// <returns>A new map.</returns>
    /// <exception cref="InvalidDataException">The default shape, keys or size are invalid.</exception>
    private static Dictionary<string, object?> DefaultMap(Node schema, JsonElement value, int depth, AllocationBudget budget)
    {
        var result = new Dictionary<string, object?>(StringComparer.Ordinal);
        foreach (var entry in DefaultObject(value))
        {
            budget.Charge(entry.Name.Length);
            if (result.Count >= MaximumEntries || !result.TryAdd(entry.Name, DefaultValueCore(schema.Element!, entry.Value, depth, budget)))
            {
                throw new InvalidDataException("Invalid Avro map default.");
            }
        }

        return result;
    }

    /// <summary>Materializes a record using supplied fields and nested declared defaults.</summary>
    /// <param name="schema">Record schema.</param>
    /// <param name="value">JSON default.</param>
    /// <param name="depth">Current value depth.</param>
    /// <param name="budget">Remaining expansion budget.</param>
    /// <returns>A new record.</returns>
    /// <exception cref="InvalidDataException">Fields are missing, duplicated or invalid.</exception>
    private static Dictionary<string, object?> DefaultRecord(Node schema, JsonElement value, int depth, AllocationBudget budget)
    {
        var supplied = new Dictionary<string, JsonElement>(StringComparer.Ordinal);
        foreach (var property in DefaultObject(value))
        {
            if (!supplied.TryAdd(property.Name, property.Value))
            {
                throw new InvalidDataException("Duplicate Avro record default field.");
            }
        }

        budget.Charge((long)schema.Fields.Length * RecordAllocationBytes);
        var result = new Dictionary<string, object?>(schema.Fields.Length, StringComparer.Ordinal);
        for (var index = 0; index < schema.Fields.Length; index++)
        {
            var (name, fieldSchema) = schema.Fields[index];
            var fieldValue = supplied.Remove(name, out var provided) ? provided : NestedDefault(schema, index);
            result.Add(name, DefaultValueCore(fieldSchema, fieldValue, depth, budget));
        }

        return supplied.Count == 0 ? result : throw new InvalidDataException("Unknown Avro record default field.");
    }

    /// <summary>Finds a missing record field's declared default.</summary>
    /// <param name="schema">Record schema and declaration.</param>
    /// <param name="index">Field position.</param>
    /// <returns>Declared JSON default.</returns>
    /// <exception cref="InvalidDataException">The field has no default.</exception>
    private static JsonElement NestedDefault(Node schema, int index)
    {
        if (!schema.Declaration.GetProperty("fields")[index].TryGetProperty("default", out var value))
        {
            throw new InvalidDataException("Missing Avro record default field.");
        }

        return value;
    }

    /// <summary>Requires a JSON object for a record or map default.</summary>
    /// <param name="value">JSON default.</param>
    /// <returns>The object's properties.</returns>
    /// <exception cref="InvalidDataException">The default is not an object.</exception>
    private static JsonElement.ObjectEnumerator DefaultObject(JsonElement value) => value.ValueKind == JsonValueKind.Object
        ? value.EnumerateObject()
        : throw new InvalidDataException("Avro record or map default must be an object.");
}
