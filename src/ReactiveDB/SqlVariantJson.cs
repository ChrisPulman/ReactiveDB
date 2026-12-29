// Copyright (c) 2019-2026 Chris Pulman and contributors. All rights reserved.
// Chris Pulman and contributors licenses this file to you under the MIT license.
// See the LICENSE file in the project root for full license information.

using System.Collections.ObjectModel;
using System.Globalization;
using System.Text.Json;

namespace ReactiveDB;

/// <summary>Converts JSON text into a detached, typed variant tree.</summary>
internal static class SqlVariantJson
{
    /// <summary>Maximum node depth.</summary>
    private const int MaximumDepth = 32;

    /// <summary>Parses one JSON value without retaining document storage.</summary>
    /// <param name="text">JSON input text.</param>
    /// <returns>The immutable variant tree.</returns>
    /// <exception cref="FormatException">The JSON is invalid, has duplicate fields, or exceeds the supported depth.</exception>
    internal static Variant Parse(string text)
    {
        try
        {
            using var document = SqlJsonText.Parse(text, new JsonDocumentOptions { MaxDepth = MaximumDepth + 1 });
            return Variant.FromFrozen(Convert(document.RootElement, 0));
        }
        catch (FormatException exception) when (exception.InnerException is not null)
        {
            throw new FormatException("Invalid JSON variant value.", exception);
        }
    }

    /// <summary>Copies a JSON node into an immutable payload.</summary>
    /// <param name="element">Source node.</param>
    /// <param name="depth">Depth from the root.</param>
    /// <returns>The detached payload.</returns>
    /// <exception cref="FormatException">Excessive nesting or duplicate key.</exception>
    private static object? Convert(JsonElement element, int depth)
    {
        if (depth > MaximumDepth)
        {
            throw new FormatException("Variant nesting exceeds the supported depth.");
        }

        switch (element.ValueKind)
        {
            case JsonValueKind.Null:
                return null;
            case JsonValueKind.True:
                return true;
            case JsonValueKind.False:
                return false;
            case JsonValueKind.String:
                return element.GetString();
            case JsonValueKind.Number:
                return Number(element.GetRawText());
            case JsonValueKind.Array:
            {
                var items = new object?[element.GetArrayLength()];
                var index = 0;
                foreach (var child in element.EnumerateArray())
                {
                    items[index] = Convert(child, depth + 1);
                    index++;
                }

                return Array.AsReadOnly(items);
            }

            default:
            {
                var fields = new SortedDictionary<string, object?>(StringComparer.Ordinal);
                foreach (var field in element.EnumerateObject())
                {
                    if (!fields.TryAdd(field.Name, Convert(field.Value, depth + 1)))
                    {
                        throw new FormatException("JSON variant objects cannot contain duplicate keys.");
                    }
                }

                return new ReadOnlyDictionary<string, object?>(fields);
            }
        }
    }

    /// <summary>Preserves integer and fixed-point precision before considering floating point.</summary>
    /// <param name="text">Validated JSON number token.</param>
    /// <returns>The typed numeric payload.</returns>
    /// <exception cref="FormatException">Unsupported numeric range.</exception>
    private static object Number(string text)
    {
        if (text.AsSpan().IndexOfAny('.', 'e', 'E') < 0)
        {
            if (int.TryParse(text, NumberStyles.AllowLeadingSign, CultureInfo.InvariantCulture, out var small))
            {
                return small;
            }

            return long.TryParse(text, NumberStyles.AllowLeadingSign, CultureInfo.InvariantCulture, out var large)
                ? (object)large
                : SqlBigNumber.Cast(text) ?? throw new FormatException("Integer exceeds the supported precision.");
        }

        if (SqlExactDecimal.TryCreate(text, out var exact))
        {
            var parts = SqlExactDecimal.Parts(exact);
            return SqlExactDecimal.Box(parts.Coefficient, parts.Scale)!;
        }

        var floating = double.Parse(text, CultureInfo.InvariantCulture);
        if (double.IsFinite(floating))
        {
            return floating;
        }

        throw new FormatException("JSON number exceeds supported numeric limits.");
    }
}
