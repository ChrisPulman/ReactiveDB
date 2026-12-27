// Copyright (c) 2019-2026 Chris Pulman and contributors. All rights reserved.
// Chris Pulman and contributors licenses this file to you under the MIT license.
// See the LICENSE file in the project root for full license information.

using System.Text.Json;

namespace ReactiveDB;

/// <summary>Reads the primitive types of Delta partition columns.</summary>
internal static class DeltaPartitionSchema
{
    /// <summary>Parses the partition columns and their exact schema field types.</summary>
    /// <param name="metadata">The Delta metadata action.</param>
    /// <returns>Partition names and supported primitive types, using ordinal name comparison.</returns>
    /// <exception cref="FormatException">The metadata or schema is malformed or ambiguous.</exception>
    /// <exception cref="NotSupportedException">A partition schema is absent or a partition type is unsupported.</exception>
    internal static Dictionary<string, string> Parse(JsonElement metadata)
    {
        var result = ReadColumns(metadata);
        if (result.Count == 0)
        {
            return result;
        }

        using var document = ReadSchema(metadata);
        ReadFields(GetFields(document.RootElement), result);
        return result;
    }

    /// <summary>Parses the serialized schema document.</summary>
    /// <param name="metadata">The metadata object.</param>
    /// <returns>The owned schema document.</returns>
    /// <exception cref="FormatException">The metadata or schema value is malformed.</exception>
    /// <exception cref="NotSupportedException">The partition schema or type is unsupported.</exception>
    internal static JsonDocument ReadSchema(JsonElement metadata)
    {
        if (!metadata.TryGetProperty("schemaString", out var schema))
        {
            throw new NotSupportedException("Partitioned or mapped Delta metadata requires schemaString.");
        }

        var text = ReadString(schema);
        try
        {
            return JsonDocument.Parse(text);
        }
        catch (JsonException exception)
        {
            throw new FormatException("schemaString must contain valid JSON.", exception);
        }
    }

    /// <summary>Reads the fields array of a struct schema.</summary>
    /// <param name="root">The schema root.</param>
    /// <returns>The fields array.</returns>
    /// <exception cref="FormatException">The metadata or schema value is malformed.</exception>
    internal static JsonElement GetFields(JsonElement root)
    {
        if (root.ValueKind != JsonValueKind.Object
            || !root.TryGetProperty("type", out var type) || ReadString(type) != "struct"
            || !root.TryGetProperty("fields", out var fields) || fields.ValueKind != JsonValueKind.Array)
        {
            throw new FormatException("The Delta schema must be a struct with a fields array.");
        }

        return fields;
    }

    /// <summary>Reads a required nonempty string.</summary>
    /// <param name="element">The string element.</param>
    /// <returns>The nonempty string.</returns>
    /// <exception cref="FormatException">The metadata or schema value is malformed.</exception>
    internal static string ReadString(JsonElement element)
    {
        if (element.ValueKind != JsonValueKind.String)
        {
            throw new FormatException("A nonempty JSON string is required.");
        }

        var value = element.GetString();
        return string.IsNullOrEmpty(value) ? throw new FormatException("A nonempty JSON string is required.") : value;
    }

    /// <summary>Rejects duplicate names regardless of case.</summary>
    /// <param name="names">The names already encountered.</param>
    /// <param name="name">The next name.</param>
    /// <exception cref="FormatException">The metadata or schema value is malformed.</exception>
    internal static void AddUnique(HashSet<string> names, string name)
    {
        if (!names.Add(name))
        {
            throw new FormatException("Column names must be unique regardless of case.");
        }
    }

    /// <summary>Reads a required object property.</summary>
    /// <param name="element">The object element.</param>
    /// <param name="name">The property name.</param>
    /// <returns>The property value.</returns>
    /// <exception cref="FormatException">The value is not an object or the property is absent.</exception>
    internal static JsonElement ReadProperty(JsonElement element, string name) =>
        element.ValueKind == JsonValueKind.Object && element.TryGetProperty(name, out var value)
            ? value
            : throw new FormatException($"The Delta metadata requires the property '{name}'.");

    /// <summary>Reads unique partition column names.</summary>
    /// <param name="metadata">The metadata object.</param>
    /// <returns>The partition map with empty type placeholders.</returns>
    /// <exception cref="FormatException">The metadata or schema value is malformed.</exception>
    private static Dictionary<string, string> ReadColumns(JsonElement metadata)
    {
        if (!metadata.TryGetProperty("partitionColumns", out var columns) || columns.ValueKind != JsonValueKind.Array)
        {
            throw new FormatException("Delta metadata must contain a partitionColumns array.");
        }

        var names = new HashSet<string>(StringComparer.OrdinalIgnoreCase);
        var result = new Dictionary<string, string>(StringComparer.Ordinal);
        foreach (var column in columns.EnumerateArray())
        {
            var name = ReadString(column);
            AddUnique(names, name);
            result.Add(name, string.Empty);
        }

        return result;
    }

    /// <summary>Matches schema fields to partition names.</summary>
    /// <param name="fields">The schema fields.</param>
    /// <param name="result">The partition map to populate.</param>
    /// <exception cref="FormatException">The metadata or schema value is malformed.</exception>
    private static void ReadFields(JsonElement fields, Dictionary<string, string> result)
    {
        var names = new HashSet<string>(StringComparer.OrdinalIgnoreCase);
        var matched = 0;
        foreach (var field in fields.EnumerateArray())
        {
            if (field.ValueKind != JsonValueKind.Object
                || !field.TryGetProperty("name", out var fieldName)
                || !field.TryGetProperty("type", out var fieldType))
            {
                throw new FormatException("Schema fields require a nonempty name and a type.");
            }

            var name = ReadString(fieldName);
            AddUnique(names, name);
            if (!result.ContainsKey(name))
            {
                continue;
            }

            result[name] = ReadPartitionType(fieldType);
            matched++;
        }

        if (matched != result.Count)
        {
            throw new FormatException("Every partition column must match an exact schema field name.");
        }
    }

    /// <summary>Validates and reads a supported partition type.</summary>
    /// <param name="element">The type element.</param>
    /// <returns>The primitive type name.</returns>
    /// <exception cref="FormatException">The metadata or schema value is malformed.</exception>
    /// <exception cref="NotSupportedException">The partition schema or type is unsupported.</exception>
    private static string ReadPartitionType(JsonElement element)
    {
        if (element.ValueKind == JsonValueKind.Object)
        {
            throw new NotSupportedException("Complex partition types are unsupported.");
        }

        var type = ReadString(element);
        DeltaPartitionValue.ValidateType(type);
        return type;
    }
}
