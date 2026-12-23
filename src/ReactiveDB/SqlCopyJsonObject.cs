// Copyright (c) 2019-2026 Chris Pulman and contributors. All rights reserved.
// Chris Pulman and contributors licenses this file to you under the MIT license.
// See the LICENSE file in the project root for full license information.

using System.Text.Json;

namespace ReactiveDB;

/// <summary>Binds declared STRUCT and UNION fields to typed JSON object inputs.</summary>
internal static class SqlCopyJsonObject
{
    /// <summary>Prebinds recursive JSON readers for a validated named composite declaration.</summary>
    /// <param name="type">Known non-list STRUCT or UNION declaration.</param>
    /// <returns>A reader producing case-insensitive fields for standard SQL conversion.</returns>
    internal static Func<JsonElement, object?> Bind(string type)
    {
        var fields = new Dictionary<string, (string Name, Func<JsonElement, object?> Read)>(StringComparer.OrdinalIgnoreCase);
        foreach (var field in SqlGrammar.Split(type[(type.IndexOf('(') + 1)..^1]))
        {
            var separator = field.AsSpan().IndexOfAny(" \t\r\n");
            var name = field[..separator];
            fields.Add(name, (name, SqlCopyJsonInput.Bind(field[(separator + 1)..].TrimStart())));
        }

        return value => Read(value, fields);
    }

    /// <summary>Decodes only declared fields while rejecting duplicate names and incompatible JSON shapes.</summary>
    /// <param name="value">Non-null JSON input.</param>
    /// <param name="fields">Case-insensitive canonical field bindings.</param>
    /// <returns>Owned dictionary of typed fields.</returns>
    /// <exception cref="FormatException">The shape, field name or a field value is invalid.</exception>
    private static Dictionary<string, object?> Read(JsonElement value, Dictionary<string, (string Name, Func<JsonElement, object?> Read)> fields)
    {
        if (value.ValueKind != JsonValueKind.Object)
        {
            throw SqlConversionPath.Shape("Expected a JSON object.");
        }

        var result = new Dictionary<string, object?>(value.GetPropertyCount(), StringComparer.OrdinalIgnoreCase);
        foreach (var property in value.EnumerateObject())
        {
            if (!fields.TryGetValue(property.Name, out var field))
            {
                throw SqlConversionPath.Shape("Unexpected JSON object field.");
            }

            if (result.ContainsKey(field.Name))
            {
                throw SqlConversionPath.Field(field.Name, SqlConversionPath.Shape("Duplicate JSON object field."));
            }

            try
            {
                result.Add(field.Name, field.Read(property.Value));
            }
            catch (FormatException error)
            {
                throw SqlConversionPath.Field(field.Name, error);
            }
        }

        return result;
    }
}
