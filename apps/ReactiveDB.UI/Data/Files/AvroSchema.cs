// Copyright (c) 2019-2026 Chris Pulman and contributors. All rights reserved.
// Chris Pulman and contributors licenses this file to you under the MIT license.
// See the LICENSE file in the project root for full license information.

using System.Buffers;
using System.Text;
using System.Text.Json;
using ReactiveDB.UI.State;

namespace ReactiveDB.UI.Data.Files;

/// <summary>Reads and changes Avro schemas, which are written as JSON.</summary>
internal static class AvroSchema
{
    /// <summary>Member that lists the fields of a record.</summary>
    private const string FieldList = "fields";

    /// <summary>Member that names a field.</summary>
    private const string FieldName = "name";

    /// <summary>Member that lists the older names of a field.</summary>
    private const string OldNames = "aliases";

    /// <summary>Indented output.</summary>
    private static readonly JsonWriterOptions Indented = new() { Indented = true, Encoder = System.Text.Encodings.Web.JavaScriptEncoder.UnsafeRelaxedJsonEscaping };

    /// <summary>Lists the fields of a schema.</summary>
    /// <param name="schema">Schema as JSON.</param>
    /// <returns>Fields, each one before the fields inside it.</returns>
    /// <exception cref="InvalidDataException">The schema is not JSON.</exception>
    internal static IReadOnlyList<SchemaField> Fields(string schema)
    {
        var fields = new List<SchemaField>();
        try
        {
            using var document = JsonDocument.Parse(schema);
            Add(document.RootElement, [], fields);
        }
        catch (JsonException error)
        {
            throw new InvalidDataException("The schema in the file is damaged.", error);
        }

        return fields;
    }

    /// <summary>Writes a schema with line breaks.</summary>
    /// <param name="schema">Schema as JSON.</param>
    /// <returns>The same schema, or the text itself when it is not JSON.</returns>
    internal static string Format(string schema)
    {
        try
        {
            using var document = JsonDocument.Parse(schema);
            var output = new ArrayBufferWriter<byte>();
            using (var writer = new Utf8JsonWriter(output, Indented))
            {
                document.RootElement.WriteTo(writer);
            }

            return Encoding.UTF8.GetString(output.WrittenSpan);
        }
        catch (JsonException)
        {
            // A damaged schema is shown the way it is.
            return schema;
        }
    }

    /// <summary>Creates a schema that keeps chosen fields and gives them new names.</summary>
    /// <param name="schema">Schema in the file.</param>
    /// <param name="fields">Names in the file with the names in the result, in the order of the result.</param>
    /// <returns>The schema for the reader.</returns>
    /// <exception cref="InputException">The schema is not a record, or has no such field.</exception>
    internal static string Select(string schema, IReadOnlyList<(string Old, string New)> fields)
    {
        using var document = JsonDocument.Parse(schema);
        var root = document.RootElement;
        var known = new Dictionary<string, JsonElement>(StringComparer.Ordinal);
        foreach (var field in JsonRead.Items(root, FieldList))
        {
            known[JsonRead.Text(field, FieldName)] = field;
        }

        if (known.Count == 0)
        {
            throw new InputException("The file does not hold records with fields, so there is nothing to choose.");
        }

        var output = new ArrayBufferWriter<byte>();
        using (var writer = new Utf8JsonWriter(output, Indented))
        {
            writer.WriteStartObject();
            foreach (var member in root.EnumerateObject())
            {
                if (member.Name != FieldList)
                {
                    member.WriteTo(writer);
                }
            }

            writer.WriteStartArray(FieldList);
            foreach (var (old, name) in fields)
            {
                var field = known.TryGetValue(old, out var found) ? found : throw new InputException($"The file has no field with the name '{old}'.");
                Write(writer, field, old, name);
            }

            writer.WriteEndArray();
            writer.WriteEndObject();
        }

        return Encoding.UTF8.GetString(output.WrittenSpan);
    }

    /// <summary>Writes a field under another name.</summary>
    /// <param name="writer">Output.</param>
    /// <param name="field">Field in the file.</param>
    /// <param name="old">Its name.</param>
    /// <param name="name">New name.</param>
    private static void Write(Utf8JsonWriter writer, JsonElement field, string old, string name)
    {
        writer.WriteStartObject();
        writer.WriteString(FieldName, name);
        if (old != name)
        {
            writer.WriteStartArray(OldNames);
            writer.WriteStringValue(old);
            writer.WriteEndArray();
        }

        foreach (var member in field.EnumerateObject())
        {
            if (member.Name is not (FieldName or OldNames))
            {
                member.WriteTo(writer);
            }
        }

        writer.WriteEndObject();
    }

    /// <summary>Adds the fields of a type and the fields inside them.</summary>
    /// <param name="value">Type of a value.</param>
    /// <param name="path">Names above it.</param>
    /// <param name="fields">Receives the fields.</param>
    private static void Add(JsonElement value, IReadOnlyList<string> path, List<SchemaField> fields)
    {
        switch (value.ValueKind)
        {
            case JsonValueKind.Array:
            {
                foreach (var option in value.EnumerateArray())
                {
                    Add(option, path, fields);
                }

                return;
            }

            case JsonValueKind.Object:
                break;
            default:
                return;
        }

        foreach (var field in JsonRead.Items(value, FieldList))
        {
            var kind = JsonRead.Member(field, "type") ?? default;
            IReadOnlyList<string> own = [.. path, JsonRead.Text(field, FieldName)];
            var note = JsonRead.Member(field, "default") is { } initial ? $"default {initial.GetRawText()}" : string.Empty;
            fields.Add(new(own, TypeName(kind), !IsOptional(kind), (int?)JsonRead.Number(field, "field-id")) { Note = note });
            Add(kind, own, fields);
        }

        if (JsonRead.Member(value, "items") is { } items)
        {
            Add(items, path, fields);
        }

        if (JsonRead.Member(value, "values") is { } values)
        {
            Add(values, path, fields);
        }

        // A type can be wrapped in another object.
        if (JsonRead.Member(value, "type") is { ValueKind: JsonValueKind.Object or JsonValueKind.Array } inner)
        {
            Add(inner, path, fields);
        }
    }

    /// <summary>Reports whether a value can be missing.</summary>
    /// <param name="type">Type of a value.</param>
    /// <returns>Whether one of its options is null.</returns>
    private static bool IsOptional(JsonElement type) => type.ValueKind is JsonValueKind.Array && Options(type).Count != type.GetArrayLength();

    /// <summary>Names the options of a union.</summary>
    /// <param name="union">Array of types.</param>
    /// <returns>Type names without null.</returns>
    private static List<string> Options(JsonElement union)
    {
        var names = new List<string>();
        foreach (var option in union.EnumerateArray())
        {
            if (TypeName(option) is var name and not "null")
            {
                names.Add(name);
            }
        }

        return names;
    }

    /// <summary>Names a type.</summary>
    /// <param name="value">Type of a value.</param>
    /// <returns>Text such as <c>long (timestamp-micros)</c>.</returns>
    private static string TypeName(JsonElement value)
    {
        switch (value.ValueKind)
        {
            case JsonValueKind.String:
                return value.GetString()!;
            case JsonValueKind.Array:
                return string.Join(" or ", Options(value));
            case JsonValueKind.Object:
                break;
            default:
                return string.Empty;
        }

        var name = TypeName(JsonRead.Member(value, "type") ?? default);
        var logical = JsonRead.Text(value, "logicalType");
        if (logical == "decimal")
        {
            logical = $"decimal({JsonRead.Text(value, "precision")},{(JsonRead.Text(value, "scale") is { Length: > 0 } scale ? scale : "0")})";
        }

        return logical.Length == 0 ? name : $"{name} ({logical})";
    }
}
