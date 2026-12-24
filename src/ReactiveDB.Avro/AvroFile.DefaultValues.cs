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
    /// <returns>The physical default value.</returns>
    /// <exception cref="InvalidDataException">The default is invalid or exceeds the nesting or expansion limits.</exception>
    [System.Runtime.CompilerServices.MethodImpl(System.Runtime.CompilerServices.MethodImplOptions.AggressiveInlining)]
    private static object? DefaultValue(Node schema, JsonElement value, int depth) =>
        DefaultValueCore(schema, value, depth, new());

    /// <summary>Materializes one default while sharing an expansion budget with all descendants.</summary>
    /// <param name="schema">Resolved schema.</param>
    /// <param name="value">JSON default.</param>
    /// <param name="depth">Current enclosing value depth.</param>
    /// <param name="budget">Remaining expansion budget.</param>
    /// <returns>The physical value.</returns>
    private static object? DefaultValueCore(Node schema, JsonElement value, int depth, DefaultBudget budget)
    {
        budget.Value();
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
    private static object? DefaultScalar(Node schema, JsonElement value, DefaultBudget budget)
    {
        var result = ScalarDefault(schema, value);
        if (result is byte[] bytes)
        {
            budget.Bytes(bytes.Length);
        }
        else if (result is string text)
        {
            budget.Bytes(text.Length);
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
    private static object? DefaultUnion(Node schema, JsonElement value, int depth, DefaultBudget budget)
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
    private static object?[] DefaultArray(Node schema, JsonElement value, int depth, DefaultBudget budget)
    {
        if (value.ValueKind != JsonValueKind.Array || value.GetArrayLength() > MaximumEntries)
        {
            throw new InvalidDataException("Invalid Avro array default.");
        }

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
    private static Dictionary<string, object?> DefaultMap(Node schema, JsonElement value, int depth, DefaultBudget budget)
    {
        var result = new Dictionary<string, object?>(StringComparer.Ordinal);
        foreach (var entry in DefaultObject(value))
        {
            budget.Bytes(entry.Name.Length);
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
    private static Dictionary<string, object?> DefaultRecord(Node schema, JsonElement value, int depth, DefaultBudget budget)
    {
        var supplied = new Dictionary<string, JsonElement>(StringComparer.Ordinal);
        foreach (var property in DefaultObject(value))
        {
            if (!supplied.TryAdd(property.Name, property.Value))
            {
                throw new InvalidDataException("Duplicate Avro record default field.");
            }
        }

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

    /// <summary>Bounds total work and copied scalar data while expanding defaults.</summary>
    private sealed class DefaultBudget
    {
        /// <summary>Remaining materialized values and branch attempts.</summary>
        private int _values = MaximumEntries;

        /// <summary>Remaining copied text and byte data.</summary>
        private int _bytes = MaximumBytes;

        /// <summary>Charges one value or branch attempt.</summary>
        /// <exception cref="InvalidDataException">The expansion limit is exceeded.</exception>
        [System.Runtime.CompilerServices.MethodImpl(System.Runtime.CompilerServices.MethodImplOptions.AggressiveInlining)]
        internal void Value() => Charge(ref _values, 1);

        /// <summary>Charges copied scalar bytes or characters.</summary>
        /// <param name="count">Amount of data.</param>
        [System.Runtime.CompilerServices.MethodImpl(System.Runtime.CompilerServices.MethodImplOptions.AggressiveInlining)]
        internal void Bytes(int count) => Charge(ref _bytes, count);

        /// <summary>Rejects expansion past either independent limit.</summary>
        /// <param name="remaining">Remaining allowance.</param>
        /// <param name="count">Amount of work or data.</param>
        /// <exception cref="InvalidDataException">The expansion limit has been exceeded.</exception>
        private static void Charge(ref int remaining, int count)
        {
            if (count > remaining)
            {
                throw new InvalidDataException("Avro default exceeds the expansion limit.");
            }

            remaining -= count;
        }
    }
}
