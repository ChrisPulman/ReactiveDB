// Copyright (c) 2019-2026 Chris Pulman and contributors. All rights reserved.
// Chris Pulman and contributors licenses this file to you under the MIT license.
// See the LICENSE file in the project root for full license information.

namespace ReactiveDB;

/// <summary>Formats nested values with ordered SQL delimiters and escaped text.</summary>
internal static class SqlNestedText
{
    /// <summary>Formats a collection without exposing its runtime representation.</summary>
    /// <param name="value">Nested SQL value.</param>
    /// <returns>Canonical nested text.</returns>
    internal static string Format(object value)
    {
        var items = new List<string?>();
        if (value is SqlMap map)
        {
            foreach (var pair in map)
            {
                items.Add($"{Item(pair.Key)}: {Item(pair.Value)}");
            }
        }
        else if (value is IReadOnlyDictionary<string, object?> fields)
        {
            foreach (var pair in fields)
            {
                items.Add($"{Quote(pair.Key)}: {Item(pair.Value)}");
            }
        }
        else
        {
            foreach (var item in (IReadOnlyList<object?>)value)
            {
                items.Add(Item(item));
            }

            return $"[{string.Join(", ", items)}]";
        }

        return $"{{{string.Join(", ", items)}}}";
    }

    /// <summary>Preserves nested nulls and distinguishes text from scalar values.</summary>
    /// <param name="value">Child value.</param>
    /// <returns>Child text.</returns>
    private static string? Item(object? value) => value switch
    {
        null => "NULL",
        string text => Quote(text),
        true => "true",
        false => "false",
        _ => SqlTemporal.Format(value),
    };

    /// <summary>Escapes SQL text and field names.</summary>
    /// <param name="text">Text content.</param>
    /// <returns>Quoted text.</returns>
    private static string Quote(string text) => $"'{text.Replace("'", "''", StringComparison.Ordinal)}'";
}
