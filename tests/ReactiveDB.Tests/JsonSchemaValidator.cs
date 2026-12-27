// Copyright (c) 2019-2026 Chris Pulman and contributors. All rights reserved.
// Chris Pulman and contributors licenses this file to you under the MIT license.
// See the LICENSE file in the project root for full license information.

using System.Text.Json;

namespace ReactiveDB.Tests;

/// <summary>Checks JSON values against the schema keywords that the published plan schema uses.</summary>
/// <param name="schema">Complete schema document.</param>
internal sealed class JsonSchemaValidator(JsonElement schema)
{
    /// <summary>Lists every violation.</summary>
    /// <param name="value">Document to check.</param>
    /// <returns>Path and rule of each violation.</returns>
    internal List<string> Validate(JsonElement value)
    {
        var errors = new List<string>();
        Check(schema, value, "$", errors);
        return errors;
    }

    /// <summary>Tests one type name.</summary>
    /// <param name="name">Type keyword value.</param>
    /// <param name="value">Checked value.</param>
    /// <returns>Whether the value has the type.</returns>
    /// <exception cref="NotSupportedException">The schema uses an unknown type.</exception>
    private static bool HasType(string name, JsonElement value) => name switch
    {
        "object" => value.ValueKind == JsonValueKind.Object,
        "array" => value.ValueKind == JsonValueKind.Array,
        "string" => value.ValueKind == JsonValueKind.String,
        "boolean" => value.ValueKind is JsonValueKind.True or JsonValueKind.False,
        "null" => value.ValueKind == JsonValueKind.Null,
        "number" => value.ValueKind == JsonValueKind.Number,
        "integer" => value.ValueKind == JsonValueKind.Number && value.TryGetInt64(out _),
        _ => throw new NotSupportedException($"Unknown schema type '{name}'."),
    };

    /// <summary>Tests a type keyword with one name or a list of names.</summary>
    /// <param name="types">Keyword value.</param>
    /// <param name="value">Checked value.</param>
    /// <returns>Whether any type matches.</returns>
    private static bool HasAnyType(JsonElement types, JsonElement value)
    {
        if (types.ValueKind == JsonValueKind.String)
        {
            return HasType(types.GetString()!, value);
        }

        foreach (var type in types.EnumerateArray())
        {
            if (HasType(type.GetString()!, value))
            {
                return true;
            }
        }

        return false;
    }

    /// <summary>Tests membership in an enum keyword.</summary>
    /// <param name="options">Permitted values.</param>
    /// <param name="value">Checked value.</param>
    /// <returns>Whether the value is listed.</returns>
    private static bool IsListed(JsonElement options, JsonElement value)
    {
        foreach (var option in options.EnumerateArray())
        {
            if (JsonElement.DeepEquals(option, value))
            {
                return true;
            }
        }

        return false;
    }

    /// <summary>Applies a keyword that needs no other schema.</summary>
    /// <param name="keyword">Schema keyword.</param>
    /// <param name="value">Checked value.</param>
    /// <returns>Whether the value follows the rule.</returns>
    /// <exception cref="NotSupportedException">The schema uses an unsupported keyword.</exception>
    private static bool CheckValue(JsonProperty keyword, JsonElement value) => keyword.Name switch
    {
        // Annotations, and additionalProperties, which is applied together with properties.
        "$schema" or "$id" or "$defs" or "title" or "description" or "additionalProperties" => true,
        "type" => HasAnyType(keyword.Value, value),
        "const" => JsonElement.DeepEquals(keyword.Value, value),
        "enum" => IsListed(keyword.Value, value),
        "minimum" => value.ValueKind != JsonValueKind.Number || value.GetDouble() >= keyword.Value.GetDouble(),
        "minItems" => value.ValueKind != JsonValueKind.Array || value.GetArrayLength() >= keyword.Value.GetInt32(),
        _ => throw new NotSupportedException($"Unknown schema keyword '{keyword.Name}'."),
    };

    /// <summary>Checks that required members exist.</summary>
    /// <param name="names">Required names.</param>
    /// <param name="value">Checked value.</param>
    /// <param name="path">Location of the value.</param>
    /// <param name="errors">Collected violations.</param>
    /// <returns>True, because each missing member is reported separately.</returns>
    private static bool CheckRequired(JsonElement names, JsonElement value, string path, List<string> errors)
    {
        if (value.ValueKind != JsonValueKind.Object)
        {
            return true;
        }

        foreach (var name in names.EnumerateArray())
        {
            if (!value.TryGetProperty(name.GetString()!, out _))
            {
                errors.Add($"{path}.{name.GetString()}: required");
            }
        }

        return true;
    }

    /// <summary>Applies every keyword of one schema.</summary>
    /// <param name="rule">Schema object.</param>
    /// <param name="value">Checked value.</param>
    /// <param name="path">Location of the value.</param>
    /// <param name="errors">Collected violations.</param>
    private void Check(JsonElement rule, JsonElement value, string path, List<string> errors)
    {
        foreach (var keyword in rule.EnumerateObject())
        {
            var valid = keyword.Name switch
            {
                "$ref" => Follow(keyword.Value.GetString()!, value, path, errors),
                "items" => CheckItems(keyword.Value, value, path, errors),
                "required" => CheckRequired(keyword.Value, value, path, errors),
                "properties" => CheckMembers(rule, value, path, errors),
                _ => CheckValue(keyword, value),
            };
            if (!valid)
            {
                errors.Add($"{path}: {keyword.Name}");
            }
        }
    }

    /// <summary>Applies a local definition.</summary>
    /// <param name="reference">Reference text.</param>
    /// <param name="value">Checked value.</param>
    /// <param name="path">Location of the value.</param>
    /// <param name="errors">Collected violations.</param>
    /// <returns>True, because the definition reports its own violations.</returns>
    private bool Follow(string reference, JsonElement value, string path, List<string> errors)
    {
        const string prefix = "#/$defs/";
        Check(schema.GetProperty("$defs").GetProperty(reference[prefix.Length..]), value, path, errors);
        return true;
    }

    /// <summary>Checks each array item.</summary>
    /// <param name="rule">Item schema.</param>
    /// <param name="value">Checked value.</param>
    /// <param name="path">Location of the value.</param>
    /// <param name="errors">Collected violations.</param>
    /// <returns>True, because items report their own violations.</returns>
    private bool CheckItems(JsonElement rule, JsonElement value, string path, List<string> errors)
    {
        if (value.ValueKind != JsonValueKind.Array)
        {
            return true;
        }

        var index = 0;
        foreach (var item in value.EnumerateArray())
        {
            Check(rule, item, $"{path}[{index}]", errors);
            index++;
        }

        return true;
    }

    /// <summary>Checks declared, additional and repeated members.</summary>
    /// <param name="rule">Object schema.</param>
    /// <param name="value">Checked value.</param>
    /// <param name="path">Location of the value.</param>
    /// <param name="errors">Collected violations.</param>
    /// <returns>True, because members report their own violations.</returns>
    private bool CheckMembers(JsonElement rule, JsonElement value, string path, List<string> errors)
    {
        if (value.ValueKind != JsonValueKind.Object)
        {
            return true;
        }

        var seen = new HashSet<string>(StringComparer.Ordinal);
        var declared = rule.GetProperty("properties");
        var closed = rule.TryGetProperty("additionalProperties", out var additional) && additional.ValueKind == JsonValueKind.False;
        foreach (var member in value.EnumerateObject())
        {
            var location = $"{path}.{member.Name}";
            if (!seen.Add(member.Name))
            {
                errors.Add($"{location}: repeated");
            }

            if (declared.TryGetProperty(member.Name, out var known))
            {
                Check(known, member.Value, location, errors);
            }
            else if (closed)
            {
                errors.Add($"{location}: additionalProperties");
            }
            else if (additional.ValueKind == JsonValueKind.Object)
            {
                Check(additional, member.Value, location, errors);
            }
        }

        return true;
    }
}
