// Copyright (c) 2019-2026 Chris Pulman and contributors. All rights reserved.
// Chris Pulman and contributors licenses this file to you under the MIT license.
// See the LICENSE file in the project root for full license information.

using System.Buffers;
using System.Text;
using System.Text.Encodings.Web;
using System.Text.Json;

namespace ReactiveDB;

/// <summary>Recursively normalizes objects and removes null members.</summary>
internal static class SqlJsonClean
{
    /// <summary>Binds JSON cleanup functions.</summary>
    /// <typeparam name="T">Input row.</typeparam>
    /// <param name="name">Function name.</param>
    /// <param name="args">Arguments.</param>
    /// <returns>Bound function.</returns>
    /// <exception cref="FormatException">Invalid argument count.</exception>
    internal static Func<T, object?>? Bind<T>(string name, List<Func<T, object?>> args)
    {
        if (name is not ("JSON_NORMALIZE" or "JSON_STRIP_NULLS"))
        {
            return SqlTextPadding.Bind(name, args);
        }

        if (args.Count != 1)
        {
            throw new FormatException($"{name} requires one argument.");
        }

        return SqlDeclaredReader<T>.Bind(row => Clean(args[0](row), name == "JSON_NORMALIZE"), "JSON");
    }

    /// <summary>Transforms a JSON document without converting numeric tokens.</summary>
    /// <param name="source">Input document.</param>
    /// <param name="normalize">Whether to sort object keys.</param>
    /// <returns>Transformed document, or SQL null.</returns>
    /// <exception cref="FormatException">Invalid JSON.</exception>
    private static string? Clean(object? source, bool normalize)
    {
        if (source is null)
        {
            return null;
        }

        try
        {
            using var document = JsonDocument.Parse(SqlMath.Text(source)!);
            var stream = new ArrayBufferWriter<byte>();
            using (var writer = new Utf8JsonWriter(stream, new JsonWriterOptions { Encoder = JavaScriptEncoder.UnsafeRelaxedJsonEscaping }))
            {
                Write(writer, document.RootElement, normalize);
            }

            return Encoding.UTF8.GetString(stream.WrittenSpan);
        }
        catch (JsonException error)
        {
            throw new FormatException("Invalid JSON document.", error);
        }
    }

    /// <summary>Collects members with stable UTF-8 key ordering when requested.</summary>
    /// <param name="value">Object to enumerate.</param>
    /// <param name="normalize">Whether to sort keys.</param>
    /// <returns>Ordered members.</returns>
    private static IEnumerable<JsonProperty> Properties(JsonElement value, bool normalize)
    {
        if (!normalize)
        {
            return value.EnumerateObject();
        }

        var members = new List<(byte[] Key, int Ordinal, JsonProperty Property)>();
        foreach (var property in value.EnumerateObject())
        {
            members.Add((Encoding.UTF8.GetBytes(property.Name), members.Count, property));
        }

        var ordered = members.ToArray();
        Array.Sort(ordered, static (left, right) =>
        {
            var comparison = left.Key.AsSpan().SequenceCompareTo(right.Key);
            return comparison == 0 ? left.Ordinal.CompareTo(right.Ordinal) : comparison;
        });
        var properties = new JsonProperty[ordered.Length];
        for (var index = 0; index < ordered.Length; index++)
        {
            properties[index] = ordered[index].Property;
        }

        return properties;
    }

    /// <summary>Writes a recursively transformed value.</summary>
    /// <param name="writer">Output writer.</param>
    /// <param name="value">Input value.</param>
    /// <param name="normalize">Whether to sort object keys.</param>
    private static void Write(Utf8JsonWriter writer, JsonElement value, bool normalize)
    {
        switch (value.ValueKind)
        {
            case JsonValueKind.Object:
            {
                writer.WriteStartObject();
                foreach (var property in Properties(value, normalize))
                {
                    if (!normalize && property.Value.ValueKind == JsonValueKind.Null)
                    {
                        continue;
                    }

                    writer.WritePropertyName(property.Name);
                    Write(writer, property.Value, normalize);
                }

                writer.WriteEndObject();
                break;
            }

            case JsonValueKind.Array:
            {
                writer.WriteStartArray();
                foreach (var item in value.EnumerateArray())
                {
                    Write(writer, item, normalize);
                }

                writer.WriteEndArray();
                break;
            }

            default:
            {
                value.WriteTo(writer);
                break;
            }
        }
    }
}
