// Copyright (c) 2019-2026 Chris Pulman and contributors. All rights reserved.
// Chris Pulman and contributors licenses this file to you under the MIT license.
// See the LICENSE file in the project root for full license information.

using System.Text.Json;

namespace ReactiveDB;

/// <summary>Decodes one JSON object record into typed fields.</summary>
internal static class JsonRecord
{
    /// <summary>Projects object properties with last-key-wins semantics.</summary>
    /// <param name="text">JSON record.</param>
    /// <returns>Typed fields.</returns>
    /// <exception cref="JsonException">A record is not an object.</exception>
    [System.Runtime.CompilerServices.MethodImpl(System.Runtime.CompilerServices.MethodImplOptions.AggressiveInlining)]
    internal static Dictionary<string, object?> Parse(string text) => ParseBounded(text, JsonReadLimits.DefaultDepth);

    /// <summary>Projects a record within an explicit parser depth bound.</summary>
    /// <param name="text">JSON record.</param>
    /// <param name="maximumDepth">Parser nesting bound.</param>
    /// <returns>Typed fields.</returns>
    /// <exception cref="JsonException">A record is invalid or not an object.</exception>
    internal static Dictionary<string, object?> ParseBounded(string text, int maximumDepth)
    {
        using var document = JsonDocument.Parse(text, new JsonDocumentOptions { MaxDepth = maximumDepth });
        if (document.RootElement.ValueKind != JsonValueKind.Object)
        {
            throw new JsonException("Expected object at input:$.");
        }

        var row = new Dictionary<string, object?>(StringComparer.OrdinalIgnoreCase);
        foreach (var property in document.RootElement.EnumerateObject())
        {
            row[property.Name] = Convert(property.Value);
        }

        return row;
    }

    /// <summary>Preserves primitive types and represents nested values as independent JSON elements.</summary>
    /// <param name="value">JSON value.</param>
    /// <returns>Independent CLR value.</returns>
    private static object? Convert(JsonElement value) => value.ValueKind switch
    {
        JsonValueKind.Null => null,
        JsonValueKind.True => true,
        JsonValueKind.False => false,
        JsonValueKind.String => value.GetString(),
        JsonValueKind.Number when value.TryGetInt64(out var integer) => integer,
        JsonValueKind.Number when value.TryGetDecimal(out var number) && number.ToString(System.Globalization.CultureInfo.InvariantCulture) == value.GetRawText() => number,
        JsonValueKind.Number => value.Clone(),
        _ => value.Clone()
    };
}
