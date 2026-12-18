// Copyright (c) 2019-2026 Chris Pulman and contributors. All rights reserved.
// Chris Pulman and contributors licenses this file to you under the MIT license.
// See the LICENSE file in the project root for full license information.

using System.Buffers;
using System.Globalization;
using System.Text;
using System.Text.Encodings.Web;
using System.Text.Json;

namespace ReactiveDB;

/// <summary>Formats JSON documents.</summary>
internal static class SqlJsonCompact
{
    /// <summary>Number of spaces per indentation level.</summary>
    private const int Indent = 4;

    /// <summary>Floating point markers.</summary>
    private static readonly SearchValues<char> FloatCharacters = SearchValues.Create(".eE");

    /// <summary>Binds JSON formatting functions.</summary>
    /// <typeparam name="T">Input row type.</typeparam>
    /// <param name="name">Function name.</param>
    /// <param name="args">Arguments.</param>
    /// <returns>Bound function or null for another name.</returns>
    /// <exception cref="FormatException">Invalid argument count.</exception>
    internal static Func<T, object?>? Bind<T>(string name, List<Func<T, object?>> args)
    {
        if (name is not ("JSON" or "JSON_PRETTY"))
        {
            return SqlJsonClean.Bind(name, args);
        }

        if (args.Count != 1)
        {
            throw new FormatException($"{name} requires one argument.");
        }

        return SqlDeclaredReader<T>.Bind(row => Format(args[0](row), name == "JSON_PRETTY"), name == "JSON" ? name : "VARCHAR");
    }

    /// <summary>Parses and formats a JSON document.</summary>
    /// <param name="source">JSON source.</param>
    /// <param name="pretty">Whether to indent.</param>
    /// <returns>Formatted JSON, or null.</returns>
    /// <exception cref="FormatException">Invalid JSON.</exception>
    private static string? Format(object? source, bool pretty)
    {
        if (source is null)
        {
            return null;
        }

        try
        {
            using var document = JsonDocument.Parse(SqlMath.Text(source)!);
            using var stream = new MemoryStream();
            using (var writer = new Utf8JsonWriter(stream, new JsonWriterOptions { Indented = pretty, IndentSize = Indent, NewLine = "\n", Encoder = JavaScriptEncoder.UnsafeRelaxedJsonEscaping }))
            {
                WriteElement(writer, document.RootElement);
            }

            return Encoding.UTF8.GetString(stream.ToArray());
        }
        catch (JsonException error)
        {
            throw new FormatException("Invalid JSON document.", error);
        }
    }

    /// <summary>Writes a JSON value.</summary>
    /// <param name="writer">Output writer.</param>
    /// <param name="element">Value to write.</param>
    /// <param name="firstInArray">Whether this is the first array element.</param>
    /// <exception cref="FormatException">Number outside the supported range.</exception>
    private static void WriteElement(Utf8JsonWriter writer, JsonElement element, bool firstInArray = false)
    {
        switch (element.ValueKind)
        {
            case JsonValueKind.Object:
            {
                writer.WriteStartObject();
                foreach (var property in element.EnumerateObject())
                {
                    writer.WritePropertyName(property.Name);
                    WriteElement(writer, property.Value);
                }

                writer.WriteEndObject();
                break;
            }

            case JsonValueKind.Array:
            {
                writer.WriteStartArray();
                var first = true;
                foreach (var item in element.EnumerateArray())
                {
                    WriteElement(writer, item, first);
                    first = false;
                }

                writer.WriteEndArray();
                break;
            }

            case JsonValueKind.Number:
            {
                WriteNumber(writer, element, firstInArray);
                break;
            }

            default:
            {
                element.WriteTo(writer);
                break;
            }
        }
    }

    /// <summary>Writes a normalized JSON number.</summary>
    /// <param name="writer">Output writer.</param>
    /// <param name="element">Number to write.</param>
    /// <param name="firstInArray">Whether this is the first array element.</param>
    /// <exception cref="FormatException">Number outside the supported range.</exception>
    private static void WriteNumber(Utf8JsonWriter writer, JsonElement element, bool firstInArray)
    {
        var raw = element.GetRawText();
        if (raw.AsSpan().IndexOfAny(FloatCharacters) < 0 && (element.TryGetInt64(out _) || element.TryGetUInt64(out _)))
        {
            WriteRawNumber(writer, raw, firstInArray);
            return;
        }

        var number = element.GetDouble();
        if (!double.IsFinite(number))
        {
            throw new FormatException("JSON number is out of range.");
        }

        var text = number.ToString("R", CultureInfo.InvariantCulture).Replace('E', 'e');
        WriteRawNumber(writer, text.Contains('.') || text.Contains('e') ? text : $"{text}.0", firstInArray);
    }

    /// <summary>Writes a numeric token with indentation.</summary>
    /// <param name="writer">Output writer.</param>
    /// <param name="text">Numeric token.</param>
    /// <param name="firstInArray">Whether this is the first array element.</param>
    private static void WriteRawNumber(Utf8JsonWriter writer, string text, bool firstInArray)
    {
        if (firstInArray && writer.Options.Indented)
        {
            text = $"\n{new string(' ', writer.CurrentDepth * Indent)}{text}";
        }

        writer.WriteRawValue(text);
    }
}
