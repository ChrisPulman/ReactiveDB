// Copyright (c) 2019-2026 Chris Pulman and contributors. All rights reserved.
// Chris Pulman and contributors licenses this file to you under the MIT license.
// See the LICENSE file in the project root for full license information.

using System.Collections.Frozen;
using System.Globalization;
using System.Text.Json;

namespace ReactiveDB;

/// <summary>Logical type of one schema field.</summary>
/// <param name="Kind">Value kind.</param>
/// <param name="Size">Decimal precision or fixed length.</param>
/// <param name="Scale">Decimal scale.</param>
/// <param name="Fields">Record fields, one list element, or a map key and value.</param>
internal sealed record IcebergType(IcebergTypeKind Kind, int Size, int Scale, IcebergField[] Fields)
{
    /// <summary>Largest decimal precision.</summary>
    private const int MaximumPrecision = 38;

    /// <summary>Property with the type of a field or nested type.</summary>
    private const string TypeProperty = "type";

    /// <summary>Property with a non-null value for older files.</summary>
    private const string DefaultProperty = "initial-default";

    /// <summary>Types without parameters.</summary>
    private static readonly FrozenDictionary<string, IcebergTypeKind> Primitives = new Dictionary<string, IcebergTypeKind>(StringComparer.Ordinal)
    {
        ["unknown"] = IcebergTypeKind.Unknown,
        ["boolean"] = IcebergTypeKind.Boolean,
        ["int"] = IcebergTypeKind.Int,
        ["long"] = IcebergTypeKind.Long,
        ["float"] = IcebergTypeKind.Float,
        ["double"] = IcebergTypeKind.Double,
        ["date"] = IcebergTypeKind.Date,
        ["time"] = IcebergTypeKind.Time,
        ["timestamp"] = IcebergTypeKind.Timestamp,
        ["timestamp_ns"] = IcebergTypeKind.Timestamp,
        ["timestamptz"] = IcebergTypeKind.TimestampUtc,
        ["timestamptz_ns"] = IcebergTypeKind.TimestampUtc,
        ["string"] = IcebergTypeKind.Text,
        ["uuid"] = IcebergTypeKind.Uuid,
        ["binary"] = IcebergTypeKind.Binary,
        ["variant"] = IcebergTypeKind.Variant,
    }.ToFrozenDictionary(StringComparer.Ordinal);

    /// <summary>Reads the fields of a table schema or nested record.</summary>
    /// <param name="schema">Record type object.</param>
    /// <param name="ids">Identifiers already used by the schema.</param>
    /// <returns>Fields in schema order.</returns>
    /// <exception cref="FormatException">The record is malformed, or a name or identifier repeats.</exception>
    internal static IcebergField[] ParseFields(JsonElement schema, HashSet<int> ids)
    {
        if (!schema.TryGetProperty("fields", out var fields) || fields.ValueKind != JsonValueKind.Array)
        {
            throw new FormatException("An Iceberg record type requires a fields array.");
        }

        var result = new List<IcebergField>();
        var names = new HashSet<string>(StringComparer.Ordinal);
        foreach (var field in fields.EnumerateArray())
        {
            var id = checked((int)IcebergTable.RequiredInteger(field, "id"));
            var name = IcebergTable.RequiredText(field, "name");
            if (!names.Add(name))
            {
                throw new FormatException($"The Iceberg schema repeats the field name '{name}'.");
            }

            result.Add(ParseField(field, (id, name, ReadFlag(field, "required")), TypeProperty, ids));
        }

        return [.. result];
    }

    /// <summary>Reads one field of a record, list or map.</summary>
    /// <param name="owner">Object with the field properties.</param>
    /// <param name="identity">Field identifier, name and nullability.</param>
    /// <param name="type">Property with the type.</param>
    /// <param name="ids">Identifiers already used by the schema.</param>
    /// <returns>The field.</returns>
    /// <exception cref="FormatException">The field is malformed or its identifier repeats.</exception>
    private static IcebergField ParseField(JsonElement owner, (int Id, string Name, bool IsRequired) identity, string type, HashSet<int> ids)
    {
        var (id, name, isRequired) = identity;
        if (!ids.Add(id))
        {
            throw new FormatException("The Iceberg schema repeats a field identifier.");
        }

        if (!owner.TryGetProperty(type, out var definition))
        {
            throw new FormatException($"The Iceberg field '{name}' requires a type.");
        }

        var parsed = Parse(definition, ids);
        if (parsed.Kind == IcebergTypeKind.Unknown && isRequired)
        {
            throw new FormatException($"The Iceberg field '{name}' of type unknown must be optional.");
        }

        var value = owner.TryGetProperty(DefaultProperty, out var content) && content.ValueKind != JsonValueKind.Null ? IcebergDefault.Parse(content, name, parsed) : null;
        return new(id, name, isRequired, parsed, value);
    }

    /// <summary>Reads a required Boolean.</summary>
    /// <param name="owner">Object with the property.</param>
    /// <param name="name">Property name.</param>
    /// <returns>The value.</returns>
    /// <exception cref="FormatException">The property is absent or invalid.</exception>
    private static bool ReadFlag(JsonElement owner, string name) =>
        owner.TryGetProperty(name, out var flag) && flag.ValueKind is JsonValueKind.True or JsonValueKind.False
            ? flag.GetBoolean()
            : throw new FormatException($"The Iceberg schema requires a Boolean '{name}'.");

    /// <summary>Reads a primitive or nested type.</summary>
    /// <param name="definition">Type text or object.</param>
    /// <param name="ids">Identifiers already used by the schema.</param>
    /// <returns>The logical type.</returns>
    /// <exception cref="NotSupportedException">The type cannot be represented.</exception>
    private static IcebergType Parse(JsonElement definition, HashSet<int> ids)
    {
        if (definition.ValueKind == JsonValueKind.String)
        {
            return ParsePrimitive(definition.GetString()!);
        }

        var name = IcebergTable.RequiredText(definition, TypeProperty);
        switch (name)
        {
            case "struct":
                return new(IcebergTypeKind.Record, 0, 0, ParseFields(definition, ids));
            case "list":
                return new(IcebergTypeKind.List, 0, 0, [ParseNested(definition, "element", ReadFlag(definition, "element-required"), ids)]);
            case "map":
            {
                var key = ParseNested(definition, "key", true, ids);
                return new(IcebergTypeKind.Map, 0, 0, [key, ParseNested(definition, "value", ReadFlag(definition, "value-required"), ids)]);
            }

            default:
                throw new NotSupportedException($"The Iceberg type '{name}' is unsupported.");
        }
    }

    /// <summary>Reads the element, key or value of a container.</summary>
    /// <param name="definition">Container type.</param>
    /// <param name="name">Role of the nested field.</param>
    /// <param name="isRequired">Whether null values are forbidden.</param>
    /// <param name="ids">Identifiers already used by the schema.</param>
    /// <returns>The nested field.</returns>
    [System.Runtime.CompilerServices.MethodImpl(System.Runtime.CompilerServices.MethodImplOptions.AggressiveInlining)]
    private static IcebergField ParseNested(JsonElement definition, string name, bool isRequired, HashSet<int> ids) =>
        ParseField(definition, (checked((int)IcebergTable.RequiredInteger(definition, $"{name}-id")), name, isRequired), name, ids);

    /// <summary>Reads a primitive type name with optional parameters.</summary>
    /// <param name="text">Type text.</param>
    /// <returns>The logical type.</returns>
    /// <exception cref="NotSupportedException">The type cannot be represented.</exception>
    private static IcebergType ParsePrimitive(string text)
    {
        if (Primitives.TryGetValue(text, out var kind))
        {
            return new(kind, 0, 0, []);
        }

        return text.StartsWith("fixed[", StringComparison.Ordinal) && text[^1] == ']' && Number(text["fixed[".Length..^1]) is > 0 and var length
            ? new(IcebergTypeKind.Fixed, length, 0, [])
            : ParseDecimal(text) ?? throw new NotSupportedException($"The Iceberg type '{text}' is unsupported.");
    }

    /// <summary>Reads a decimal type with its precision and scale.</summary>
    /// <param name="text">Type text.</param>
    /// <returns>The type, or null for another type or invalid parameters.</returns>
    private static IcebergType? ParseDecimal(string text)
    {
        const string prefix = "decimal(";
        if (!text.StartsWith(prefix, StringComparison.Ordinal) || text[^1] != ')' || text[prefix.Length..^1].Split(',', StringSplitOptions.TrimEntries) is not [var precision, var digits])
        {
            return null;
        }

        var size = Number(precision);
        var scale = Number(digits);
        return size is > 0 and <= MaximumPrecision && scale >= 0 && scale <= size ? new(IcebergTypeKind.Decimal, size, scale, []) : null;
    }

    /// <summary>Reads an unsigned type parameter.</summary>
    /// <param name="text">Parameter text.</param>
    /// <returns>The number, or -1 when invalid.</returns>
    private static int Number(string text) => int.TryParse(text, NumberStyles.None, CultureInfo.InvariantCulture, out var value) ? value : -1;
}
