// Copyright (c) 2019-2026 Chris Pulman and contributors. All rights reserved.
// Chris Pulman and contributors licenses this file to you under the MIT license.
// See the LICENSE file in the project root for full license information.

using System.Collections;
using System.Globalization;
using System.Text;

namespace ReactiveDB.Tests;

/// <summary>Renders nested reader values as canonical text for comparison.</summary>
internal static class ParquetValueText
{
    /// <summary>Renders a value, struct, map or list recursively.</summary>
    /// <param name="value">Value to render.</param>
    /// <returns>Canonical text.</returns>
    internal static string Render(object? value)
    {
        var text = new StringBuilder();
        switch (value)
        {
            case null:
                return "null";
            case string plain:
                return plain;
            case IReadOnlyDictionary<string, object?> fields:
            {
                _ = text.Append('{');
                foreach (var field in fields)
                {
                    _ = text.Append(field.Key).Append(':').Append(Render(field.Value)).Append(',');
                }

                return Close(text, '}');
            }

            case IEnumerable<KeyValuePair<object, object?>> map:
            {
                _ = text.Append("map[");
                foreach (var pair in map)
                {
                    _ = text.Append(Render(pair.Key)).Append(':').Append(Render(pair.Value)).Append(',');
                }

                return Close(text, ']');
            }

            case IEnumerable items:
            {
                _ = text.Append('[');
                foreach (var item in items)
                {
                    _ = text.Append(Render(item)).Append(',');
                }

                return Close(text, ']');
            }

            case IFormattable formattable:
                return formattable.ToString(null, CultureInfo.InvariantCulture);
            default:
                return value.ToString()!;
        }
    }

    /// <summary>Renders every row.</summary>
    /// <param name="rows">Rows to render.</param>
    /// <returns>Rendered rows.</returns>
    internal static string[] RenderAll(IReadOnlyList<IReadOnlyDictionary<string, object?>> rows)
    {
        var result = new string[rows.Count];
        for (var index = 0; index < result.Length; index++)
        {
            result[index] = Render(rows[index]);
        }

        return result;
    }

    /// <summary>Replaces a trailing separator with the closing bracket.</summary>
    /// <param name="text">Open collection text.</param>
    /// <param name="end">Closing bracket.</param>
    /// <returns>Closed text.</returns>
    private static string Close(StringBuilder text, char end)
    {
        if (text[^1] == ',')
        {
            text.Length--;
        }

        return text.Append(end).ToString();
    }
}
