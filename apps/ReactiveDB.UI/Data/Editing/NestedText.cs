// Copyright (c) 2019-2026 Chris Pulman and contributors. All rights reserved.
// Chris Pulman and contributors licenses this file to you under the MIT license.
// See the LICENSE file in the project root for full license information.

using System.Collections;
using System.Globalization;
using System.Text;
using System.Text.Encodings.Web;
using System.Text.Json;

namespace ReactiveDB.UI.Data.Editing;

/// <summary>Reads and writes lists, structures and maps as JSON.</summary>
internal static class NestedText
{
    /// <summary>What to type for a nested value.</summary>
    private const string Help = "Enter JSON, such as [1, 2] or {\"name\": \"value\"}.";

    /// <summary>Keeps letters of every language readable.</summary>
    private static readonly JsonWriterOptions Options = new() { Encoder = JavaScriptEncoder.UnsafeRelaxedJsonEscaping };

    /// <summary>Reads a nested value.</summary>
    /// <param name="text">JSON array or object.</param>
    /// <param name="isMap">Whether an object is a map instead of a structure.</param>
    /// <returns>An array of values, or an array of named values for an object.</returns>
    internal static ParsedValue Parse(string text, bool isMap)
    {
        try
        {
            using var document = JsonDocument.Parse(text);
            return document.RootElement.ValueKind switch
            {
                JsonValueKind.Object when isMap => ParsedValue.Accept(
                    Array.ConvertAll(ReadFields(document.RootElement), static field => new KeyValuePair<object, object?>(field.Key, field.Value))),
                JsonValueKind.Array or JsonValueKind.Object => ParsedValue.Accept(Read(document.RootElement)!),
                _ => ParsedValue.Reject(Help),
            };
        }
        catch (JsonException error)
        {
            return Invalid(error);
        }
    }

    /// <summary>Checks a JSON document.</summary>
    /// <param name="text">Typed text.</param>
    /// <returns>The unchanged text, or the position of the first mistake.</returns>
    internal static ParsedValue Check(string text)
    {
        try
        {
            using var document = JsonDocument.Parse(text);
            return ParsedValue.Accept(text);
        }
        catch (JsonException error)
        {
            return Invalid(error);
        }
    }

    /// <summary>Writes a nested value.</summary>
    /// <param name="value">List, structure or map.</param>
    /// <returns>JSON text.</returns>
    internal static string Write(object value)
    {
        using var stream = new MemoryStream();
        using (var writer = new Utf8JsonWriter(stream, Options))
        {
            Write(writer, value);
        }

        return Encoding.UTF8.GetString(stream.GetBuffer(), 0, (int)stream.Length);
    }

    /// <summary>Describes a mistake by its position.</summary>
    /// <param name="error">Failure of the JSON reader.</param>
    /// <returns>The rejection.</returns>
    [System.Runtime.CompilerServices.MethodImpl(System.Runtime.CompilerServices.MethodImplOptions.AggressiveInlining)]
    private static ParsedValue Invalid(JsonException error) => ParsedValue.Reject(
        $"This is not valid JSON. Look at line {(error.LineNumber ?? 0) + 1:N0}, position {(error.BytePositionInLine ?? 0) + 1:N0}.");

    /// <summary>Converts a JSON value.</summary>
    /// <param name="element">JSON value.</param>
    /// <returns>A scalar, an array of values or an array of named values.</returns>
    private static object? Read(JsonElement element) => element.ValueKind switch
    {
        JsonValueKind.Array => ReadList(element),
        JsonValueKind.Object => ReadFields(element),
        JsonValueKind.String => element.GetString(),
        JsonValueKind.Number => ReadNumber(element),
        JsonValueKind.True => true,
        JsonValueKind.False => false,
        _ => null,
    };

    /// <summary>Converts a JSON array.</summary>
    /// <param name="element">Array.</param>
    /// <returns>Its values.</returns>
    private static object?[] ReadList(JsonElement element)
    {
        var items = new object?[element.GetArrayLength()];
        var index = 0;
        foreach (var item in element.EnumerateArray())
        {
            items[index] = Read(item);
            index++;
        }

        return items;
    }

    /// <summary>Converts a JSON object.</summary>
    /// <param name="element">Object.</param>
    /// <returns>Its named values in order.</returns>
    private static KeyValuePair<string, object?>[] ReadFields(JsonElement element)
    {
        var fields = new List<KeyValuePair<string, object?>>();
        foreach (var property in element.EnumerateObject())
        {
            fields.Add(new(property.Name, Read(property.Value)));
        }

        return [.. fields];
    }

    /// <summary>Converts a JSON number without losing digits when possible.</summary>
    /// <param name="element">Number.</param>
    /// <returns>An integer, an exact number or a real number.</returns>
    private static object ReadNumber(JsonElement element)
    {
        if (element.TryGetInt32(out var small))
        {
            return small;
        }

        if (element.TryGetInt64(out var whole))
        {
            return whole;
        }

        return element.TryGetDecimal(out var exact) ? exact : element.GetDouble();
    }

    /// <summary>Writes one value.</summary>
    /// <param name="writer">Destination.</param>
    /// <param name="value">Scalar or nested value.</param>
    private static void Write(Utf8JsonWriter writer, object? value)
    {
        switch (value)
        {
            case null:
            {
                writer.WriteNullValue();
                break;
            }

            case bool flag:
            {
                writer.WriteBooleanValue(flag);
                break;
            }

            case IEnumerable items and not (string or byte[]):
            {
                WriteItems(writer, items);
                break;
            }

            default:
            {
                WriteScalar(writer, value);
                break;
            }
        }
    }

    /// <summary>Writes a structure or map as an object, and any other sequence as an array.</summary>
    /// <param name="writer">Destination.</param>
    /// <param name="items">Sequence.</param>
    private static void WriteItems(Utf8JsonWriter writer, IEnumerable items)
    {
        if (items is IEnumerable<KeyValuePair<string, object?>> fields)
        {
            writer.WriteStartObject();
            foreach (var (name, value) in fields)
            {
                writer.WritePropertyName(name);
                Write(writer, value);
            }

            writer.WriteEndObject();
            return;
        }

        if (items is IEnumerable<KeyValuePair<object, object?>> pairs)
        {
            writer.WriteStartObject();
            foreach (var (key, value) in pairs)
            {
                writer.WritePropertyName(CellText.Format(key));
                Write(writer, value);
            }

            writer.WriteEndObject();
            return;
        }

        writer.WriteStartArray();
        foreach (var item in items)
        {
            Write(writer, item);
        }

        writer.WriteEndArray();
    }

    /// <summary>Writes a number as a number and anything else as text.</summary>
    /// <param name="writer">Destination.</param>
    /// <param name="value">Scalar value.</param>
    private static void WriteScalar(Utf8JsonWriter writer, object value)
    {
        if (ValueComparer.TryNumber(value, out var exact))
        {
            writer.WriteNumberValue(exact);
        }
        else if (ValueComparer.TryReal(value, out var real) && double.IsFinite(real))
        {
            writer.WriteRawValue(((IFormattable)value).ToString(null, CultureInfo.InvariantCulture));
        }
        else
        {
            writer.WriteStringValue(CellText.Format(value));
        }
    }
}
