// Copyright (c) 2019-2026 Chris Pulman and contributors. All rights reserved.
// Chris Pulman and contributors licenses this file to you under the MIT license.
// See the LICENSE file in the project root for full license information.

using System.Text.Json;

namespace ReactiveDB;

/// <summary>Encodes the full-text definition as a tagged index declaration.</summary>
internal static class SqlFtsStorage
{
    /// <summary>Tag identifying the definition format.</summary>
    private const string Tag = "$fts";

    /// <summary>Stored key property.</summary>
    private const string KeyProperty = "key";

    /// <summary>Stored fields property.</summary>
    private const string FieldsProperty = "fields";

    /// <summary>Stored tokenizer version property.</summary>
    private const string VersionProperty = "version";

    /// <summary>Stored lowercase option.</summary>
    private const string LowerProperty = "lower";

    /// <summary>Stored diacritic option.</summary>
    private const string StripProperty = "strip";

    /// <summary>Supported definition format version.</summary>
    private const int FormatVersion = 1;

    /// <summary>Number of properties in a complete definition.</summary>
    private const int PropertyCount = 6;

    /// <summary>Writes a complete definition.</summary>
    /// <param name="writer">Destination index array.</param>
    /// <param name="definition">Definition to persist.</param>
    internal static void Write(Utf8JsonWriter writer, SqlFtsDefinition definition)
    {
        writer.WriteStartObject();
        writer.WriteNumber(Tag, FormatVersion);
        writer.WriteString(KeyProperty, definition.Key);
        writer.WriteStartArray(FieldsProperty);
        foreach (var field in definition.Fields)
        {
            writer.WriteStringValue(field);
        }

        writer.WriteEndArray();
        writer.WriteNumber(VersionProperty, definition.Version);
        writer.WriteBoolean(LowerProperty, definition.Lower);
        writer.WriteBoolean(StripProperty, definition.Strip);
        writer.WriteEndObject();
    }

    /// <summary>Reads a strictly validated definition against the table declaration.</summary>
    /// <param name="item">Tagged definition.</param>
    /// <param name="layout">Table declaration.</param>
    /// <returns>Recovered definition.</returns>
    /// <exception cref="InvalidDataException">The definition is malformed or unsupported.</exception>
    internal static SqlFtsDefinition Read(JsonElement item, SqlLayout layout)
    {
        ValidateProperties(item);
        ValidateOptions(item);
        var columns = new HashSet<string>(StringComparer.OrdinalIgnoreCase);
        foreach (var column in layout.Columns)
        {
            _ = columns.Add(column.Name);
        }

        var key = ReadKey(item, columns);
        _ = columns.Add("*");
        var fields = ReadFields(item, columns);
        return new(key, fields, FullTextTokenizer.CurrentVersion, item.GetProperty(LowerProperty).GetBoolean(), item.GetProperty(StripProperty).GetBoolean());
    }

    /// <summary>Checks the exact set of stored properties.</summary>
    /// <param name="item">Tagged definition.</param>
    /// <exception cref="InvalidDataException">Properties are missing, repeated or unknown.</exception>
    private static void ValidateProperties(JsonElement item)
    {
        var properties = new HashSet<string>(StringComparer.Ordinal);
        foreach (var property in item.EnumerateObject())
        {
            if (property.Name is not (Tag or KeyProperty or FieldsProperty or VersionProperty or LowerProperty or StripProperty) || !properties.Add(property.Name))
            {
                throw Invalid();
            }
        }

        if (properties.Count != PropertyCount)
        {
            throw Invalid();
        }
    }

    /// <summary>Checks stored versions and option kinds.</summary>
    /// <param name="item">Tagged definition.</param>
    /// <exception cref="InvalidDataException">A version or option is invalid.</exception>
    private static void ValidateOptions(JsonElement item)
    {
        if (!NumberEquals(item.GetProperty(Tag), FormatVersion)
            || !NumberEquals(item.GetProperty(VersionProperty), FullTextTokenizer.CurrentVersion)
            || item.GetProperty(LowerProperty).ValueKind is not (JsonValueKind.True or JsonValueKind.False)
            || item.GetProperty(StripProperty).ValueKind is not (JsonValueKind.True or JsonValueKind.False))
        {
            throw Invalid();
        }
    }

    /// <summary>Reads a key that names a declared column.</summary>
    /// <param name="item">Tagged definition.</param>
    /// <param name="columns">Declared column names.</param>
    /// <returns>Validated key name.</returns>
    /// <exception cref="InvalidDataException">The key is invalid.</exception>
    private static string ReadKey(JsonElement item, HashSet<string> columns)
    {
        var value = item.GetProperty(KeyProperty);
        var key = value.ValueKind == JsonValueKind.String ? value.GetString() : null;
        if (string.IsNullOrWhiteSpace(key) || !columns.Contains(key))
        {
            throw Invalid();
        }

        return key;
    }

    /// <summary>Reads a nonempty set of distinct declared fields.</summary>
    /// <param name="item">Tagged definition.</param>
    /// <param name="columns">Declared column names.</param>
    /// <returns>Validated field names.</returns>
    /// <exception cref="InvalidDataException">The fields are invalid.</exception>
    private static string[] ReadFields(JsonElement item, HashSet<string> columns)
    {
        var storedFields = item.GetProperty(FieldsProperty);
        if (storedFields.ValueKind != JsonValueKind.Array)
        {
            throw Invalid();
        }

        var fields = new List<string>();
        var seen = new HashSet<string>(StringComparer.OrdinalIgnoreCase);
        foreach (var value in storedFields.EnumerateArray())
        {
            var field = value.ValueKind == JsonValueKind.String ? value.GetString() : null;
            if (string.IsNullOrWhiteSpace(field) || !columns.Contains(field) || !seen.Add(field))
            {
                throw Invalid();
            }

            fields.Add(field);
        }

        if (fields.Count == 0)
        {
            throw Invalid();
        }

        return fields.ToArray();
    }

    /// <summary>Tests a JSON integer against its supported version.</summary>
    /// <param name="value">Encoded number.</param>
    /// <param name="expected">Supported version.</param>
    /// <returns>Whether the number matches.</returns>
    private static bool NumberEquals(JsonElement value, int expected) => value.ValueKind == JsonValueKind.Number && value.TryGetInt32(out var number) && number == expected;

    /// <summary>Creates the stored definition error.</summary>
    /// <returns>The validation error.</returns>
    private static InvalidDataException Invalid() => new("Invalid stored full-text definition.");
}
