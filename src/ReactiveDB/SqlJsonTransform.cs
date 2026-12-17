// Copyright (c) 2019-2026 Chris Pulman and contributors. All rights reserved.
// Chris Pulman and contributors licenses this file to you under the MIT license.
// See the LICENSE file in the project root for full license information.

using System.Text.Json;

namespace ReactiveDB;

/// <summary>Converts JSON trees to SQL nested values.</summary>
internal static class SqlJsonTransform
{
    /// <summary>Recognizes transformation aliases.</summary>
    /// <param name="name">Function name.</param>
    /// <returns>Whether supported.</returns>
    internal static bool Recognizes(string name) => name is "JSON_TRANSFORM" or "FROM_JSON" or "JSON_TRANSFORM_STRICT" or "FROM_JSON_STRICT";

    /// <summary>Binds a recursive JSON conversion.</summary>
    /// <typeparam name="T">Row type.</typeparam>
    /// <param name="name">Function name.</param>
    /// <param name="args">Arguments.</param>
    /// <returns>Conversion reader.</returns>
    /// <exception cref="FormatException">Invalid arguments.</exception>
    internal static Func<T, object?> Bind<T>(string name, List<Func<T, object?>> args)
    {
        if (args.Count != 2)
        {
            throw new FormatException("JSON transformation requires two arguments.");
        }

        return row =>
        {
            var input = args[0](row);
            var schema = args[1](row);
            if (input is null || schema is null)
            {
                return null;
            }

            if (input is not string json || schema is not string structure)
            {
                throw new FormatException("JSON transformation requires JSON text.");
            }

            using var source = JsonDocument.Parse(json);
            using var target = JsonDocument.Parse(structure);
            return Compile(target.RootElement, name.EndsWith("_STRICT", StringComparison.Ordinal))(source.RootElement);
        };
    }

    /// <summary>Compiles and validates every target node.</summary>
    /// <param name="schema">Target structure.</param>
    /// <param name="strict">Whether failed conversions throw.</param>
    /// <returns>Node converter.</returns>
    /// <exception cref="FormatException">Invalid structure.</exception>
    private static Func<JsonElement, object?> Compile(JsonElement schema, bool strict)
    {
        if (schema.ValueKind == JsonValueKind.Object)
        {
            var fields = CompileFields(schema, strict);
            return value =>
            {
                if (value.ValueKind is JsonValueKind.Null or JsonValueKind.Undefined)
                {
                    return null;
                }

                if (value.ValueKind != JsonValueKind.Object)
                {
                    return Failure(strict);
                }

                var result = new Dictionary<string, object?>(StringComparer.OrdinalIgnoreCase);
                foreach (var field in fields)
                {
                    result.Add(field.Name, field.Convert(value.TryGetProperty(field.Name, out var item) ? item : default));
                }

                return new SqlStructValue(result);
            };
        }

        if (schema.ValueKind == JsonValueKind.Array && schema.GetArrayLength() == 1)
        {
            var convert = Compile(schema[0], strict);
            return value => value.ValueKind switch
            {
                JsonValueKind.Null or JsonValueKind.Undefined => null,
                JsonValueKind.Array => ConvertArray(value, convert),
                _ => Failure(strict),
            };
        }

        if (schema.ValueKind != JsonValueKind.String)
        {
            throw new FormatException("Invalid JSON transformation structure.");
        }

        var type = schema.GetString()!.ToUpperInvariant();
        var cast = Resolve(type);
        return value =>
        {
            if (value.ValueKind is JsonValueKind.Null or JsonValueKind.Undefined)
            {
                return null;
            }

            try
            {
                var scalar = value.ValueKind == JsonValueKind.String ? value.GetString()! : value.GetRawText();
                return cast(scalar) ?? Failure(strict);
            }
            catch (FormatException) when (!strict)
            {
                return null;
            }
        };
    }

    /// <summary>Validates and compiles target fields.</summary>
    /// <param name="schema">Target object.</param>
    /// <param name="strict">Strict conversion.</param>
    /// <returns>Compiled fields.</returns>
    /// <exception cref="FormatException">Duplicate or invalid target fields.</exception>
    private static List<(string Name, Func<JsonElement, object?> Convert)> CompileFields(JsonElement schema, bool strict)
    {
        var fields = new List<(string Name, Func<JsonElement, object?> Convert)>();
        var names = new HashSet<string>(StringComparer.OrdinalIgnoreCase);
        foreach (var field in schema.EnumerateObject())
        {
            if (!names.Add(field.Name))
            {
                throw new FormatException("Duplicate JSON target field.");
            }

            fields.Add((field.Name, Compile(field.Value, strict)));
        }

        return fields;
    }

    /// <summary>Resolves a target scalar conversion.</summary>
    /// <param name="type">Target type.</param>
    /// <returns>Conversion.</returns>
    /// <exception cref="FormatException">Unknown target.</exception>
    private static Func<object, object?> Resolve(string type)
    {
        try
        {
            return SqlSetType.Converter(type);
        }
        catch (KeyNotFoundException exception)
        {
            throw new FormatException("Unsupported JSON target type.", exception);
        }
    }

    /// <summary>Converts array members.</summary>
    /// <param name="value">Input array.</param>
    /// <param name="convert">Member conversion.</param>
    /// <returns>Read-only list.</returns>
    private static System.Collections.ObjectModel.ReadOnlyCollection<object?> ConvertArray(JsonElement value, Func<JsonElement, object?> convert)
    {
        var result = new List<object?>();
        foreach (var item in value.EnumerateArray())
        {
            result.Add(convert(item));
        }

        return result.AsReadOnly();
    }

    /// <summary>Handles a failed cast.</summary>
    /// <param name="strict">Whether to throw.</param>
    /// <returns>SQL null.</returns>
    /// <exception cref="FormatException">Strict conversion failure.</exception>
    private static object? Failure(bool strict) => strict ? throw new FormatException("JSON value cannot be converted to the requested type.") : null;
}
