// Copyright (c) 2019-2026 Chris Pulman and contributors. All rights reserved.
// Chris Pulman and contributors licenses this file to you under the MIT license.
// See the LICENSE file in the project root for full license information.

using System.Text.Json;

namespace ReactiveDB;

/// <summary>Versioned, explicitly tagged immutable variant storage.</summary>
internal static class SqlVariantStorage
{
    /// <summary>Envelope marker.</summary>
    internal const string Tag = "\u0000variant";

    /// <summary>Supported format version.</summary>
    private const int Version = 1;

    /// <summary>Number of fields in an envelope or node.</summary>
    private const int FieldCount = 2;

    /// <summary>Maximum nesting depth.</summary>
    private const int MaximumDepth = 32;

    /// <summary>Writes a variant envelope.</summary>
    /// <param name="writer">Destination.</param>
    /// <param name="value">Frozen variant.</param>
    internal static void Write(Utf8JsonWriter writer, Variant value)
    {
        writer.WriteStartObject();
        writer.WriteNumber(Tag, Version);
        writer.WritePropertyName("value");
        WriteNode(writer, value.Value);
        writer.WriteEndObject();
    }

    /// <summary>Reads a validated variant envelope.</summary>
    /// <param name="element">Stored envelope.</param>
    /// <returns>Immutable variant.</returns>
    /// <exception cref="InvalidDataException">The payload is malformed or unsupported.</exception>
    internal static Variant Read(JsonElement element)
    {
        try
        {
            if (element.ValueKind != JsonValueKind.Object || CountFields(element) != FieldCount
                || !element.TryGetProperty(Tag, out var tag) || tag.ValueKind != JsonValueKind.Number
                || !IsVersion(tag)
                || !element.TryGetProperty("value", out var value))
            {
                throw new InvalidDataException("Invalid variant envelope.");
            }

            return ReadRoot(value);
        }
        catch (Exception exception) when (exception is FormatException or ArgumentException or OverflowException or InvalidOperationException)
        {
            throw new InvalidDataException("Invalid variant payload.", exception);
        }
    }

    /// <summary>Reads the outermost node.</summary>
    /// <param name="node">Tagged node.</param>
    /// <returns>A variant that records whether a nested value cannot be read.</returns>
    private static Variant ReadRoot(JsonElement node)
    {
        SqlUnavailableValue? missing = null;
        var value = ReadNode(node, 0, ref missing);
        return missing is null ? Variant.FromFrozen(value) : Variant.FromUnavailable(value, missing);
    }

    /// <summary>Writes one explicitly tagged node.</summary>
    /// <param name="writer">Destination.</param>
    /// <param name="value">Frozen value.</param>
    private static void WriteNode(Utf8JsonWriter writer, object? value)
    {
        writer.WriteStartArray();
        writer.WriteStringValue(SqlVariantTypes.Category(value));
        if (value is IReadOnlyDictionary<string, object?> fields)
        {
            foreach (var field in fields)
            {
                writer.WriteStringValue(field.Key);
                WriteNode(writer, field.Value);
            }
        }
        else if (value is IReadOnlyList<object?> items)
        {
            foreach (var item in items)
            {
                WriteNode(writer, item);
            }
        }
        else if (value is ManagedGeometry geometry)
        {
            SqlExtensionStorage.Write(writer, SqlExtensionStorage.Geometry, geometry);
        }
        else if (value is null)
        {
            writer.WriteNullValue();
        }
        else if (!SqlExtensionStorage.TryWrite(writer, value))
        {
            writer.WriteStringValue(SqlVariantLeaf.Encode(value));
        }

        writer.WriteEndArray();
    }

    /// <summary>Validates and reads one tagged node without runtime type resolution.</summary>
    /// <param name="node">Tagged node.</param>
    /// <param name="depth">Current nesting.</param>
    /// <param name="missing">Receives a value whose codec is unavailable.</param>
    /// <returns>Decoded value.</returns>
    /// <exception cref="InvalidDataException">The node is malformed.</exception>
    private static object? ReadNode(JsonElement node, int depth, ref SqlUnavailableValue? missing)
    {
        if (depth > MaximumDepth || node.ValueKind != JsonValueKind.Array || node.GetArrayLength() == 0
            || node[0].ValueKind != JsonValueKind.String)
        {
            throw new InvalidDataException("Invalid variant node.");
        }

        var category = node[0].GetString()!;
        return category switch
        {
            "OBJECT" => ReadObject(node, depth, ref missing),
            "ARRAY" => ReadArray(node, depth, ref missing),
            _ when node.GetArrayLength() != FieldCount => throw new InvalidDataException("Invalid scalar node."),
            "VARIANT_NULL" => node[1].ValueKind == JsonValueKind.Null ? null : throw new InvalidDataException("Invalid null payload."),
            "GEOMETRY" => ReadGeometry(node[1], ref missing),
            _ => ReadLeaf(category, node[1]),
        };
    }

    /// <summary>Reads a geometry node and reports a newer or unknown encoding.</summary>
    /// <param name="payload">Extension envelope.</param>
    /// <param name="missing">Receives a value whose codec is unavailable.</param>
    /// <returns>Geometry or unavailable value.</returns>
    /// <exception cref="InvalidDataException">The envelope holds another type.</exception>
    private static object ReadGeometry(JsonElement payload, ref SqlUnavailableValue? missing)
    {
        var value = SqlExtensionStorage.Geometry.Convert(SqlExtensionStorage.Read(payload)) ?? throw new InvalidDataException("Invalid geometry node.");
        missing = value as SqlUnavailableValue ?? missing;
        return value;
    }

    /// <summary>Checks the supported version.</summary>
    /// <param name="tag">Version tag.</param>
    /// <returns>Whether supported.</returns>
    private static bool IsVersion(JsonElement tag) => tag.TryGetInt32(out var version) && version == Version;

    /// <summary>Counts envelope fields.</summary>
    /// <param name="element">Envelope.</param>
    /// <returns>Field count.</returns>
    private static int CountFields(JsonElement element)
    {
        var count = 0;
        foreach (var property in element.EnumerateObject())
        {
            count++;
        }

        return count;
    }

    /// <summary>Reads object fields.</summary>
    /// <param name="payload">Object payload.</param>
    /// <param name="depth">Current depth.</param>
    /// <param name="missing">Receives a value whose codec is unavailable.</param>
    /// <returns>Decoded fields.</returns>
    /// <exception cref="InvalidDataException">Invalid object payload.</exception>
    private static System.Collections.ObjectModel.ReadOnlyDictionary<string, object?> ReadObject(JsonElement payload, int depth, ref SqlUnavailableValue? missing)
    {
        var fields = new SortedDictionary<string, object?>(StringComparer.Ordinal);
        using var parts = payload.EnumerateArray();
        _ = parts.MoveNext();
        while (parts.MoveNext())
        {
            var key = parts.Current;
            if (key.ValueKind != JsonValueKind.String || !parts.MoveNext())
            {
                throw new InvalidDataException("Invalid variant field.");
            }

            if (!fields.TryAdd(key.GetString()!, ReadNode(parts.Current, depth + 1, ref missing)))
            {
                throw new InvalidDataException("Duplicate variant field.");
            }
        }

        return new(fields);
    }

    /// <summary>Reads array items.</summary>
    /// <param name="payload">Array payload.</param>
    /// <param name="depth">Current depth.</param>
    /// <param name="missing">Receives a value whose codec is unavailable.</param>
    /// <returns>Decoded items.</returns>
    /// <exception cref="InvalidDataException">Invalid array payload.</exception>
    private static System.Collections.ObjectModel.ReadOnlyCollection<object?> ReadArray(JsonElement payload, int depth, ref SqlUnavailableValue? missing)
    {
        var items = new object?[payload.GetArrayLength() - 1];
        using var parts = payload.EnumerateArray();
        _ = parts.MoveNext();
        var index = 0;
        while (parts.MoveNext())
        {
            items[index] = ReadNode(parts.Current, depth + 1, ref missing);
            index++;
        }

        return Array.AsReadOnly(items);
    }

    /// <summary>Reads a scalar leaf.</summary>
    /// <param name="category">Explicit category.</param>
    /// <param name="payload">Encoded scalar.</param>
    /// <returns>Decoded scalar.</returns>
    /// <exception cref="InvalidDataException">Invalid leaf payload.</exception>
    private static object ReadLeaf(string category, JsonElement payload)
    {
        if (payload.ValueKind != JsonValueKind.String)
        {
            throw new InvalidDataException("Invalid variant node payload.");
        }

        return SqlVariantLeaf.Decode(category, payload.GetString()!);
    }
}
