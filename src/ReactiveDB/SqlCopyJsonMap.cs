// Copyright (c) 2019-2026 Chris Pulman and contributors. All rights reserved.
// Chris Pulman and contributors licenses this file to you under the MIT license.
// See the LICENSE file in the project root for full license information.

using System.Text.Json;

namespace ReactiveDB;

/// <summary>Binds JSON object input to raw map keys and typed child values.</summary>
internal static class SqlCopyJsonMap
{
    /// <summary>Binds a JSON object reader for a scalar map declaration.</summary>
    /// <param name="type">Validated map declaration.</param>
    /// <returns>Reader for non-null JSON values.</returns>
    internal static Func<JsonElement, object?> Bind(string type)
    {
        var open = type.IndexOf('(');
        var children = SqlGrammar.Split(type[(open + 1)..^1]);
        var value = SqlCopyJsonInput.Bind(children[1]);
        return element => Read(element, value);
    }

    /// <summary>Reads an object in source order while preserving its property spelling.</summary>
    /// <param name="element">Non-null JSON input.</param>
    /// <param name="value">Bound value converter.</param>
    /// <returns>Map containing raw string keys and converted values.</returns>
    /// <exception cref="FormatException">The value is not an object or repeats a property name.</exception>
    private static SqlMap Read(JsonElement element, Func<JsonElement, object?> value)
    {
        if (element.ValueKind != JsonValueKind.Object)
        {
            throw new FormatException("Expected a JSON object for a map.");
        }

        var count = element.GetPropertyCount();
        var keys = new object?[count];
        var values = new object?[count];
        var index = 0;
        foreach (var property in element.EnumerateObject())
        {
            keys[index] = property.Name;
            values[index] = value(property.Value);
            index++;
        }

        return SqlMap.FromConverted(keys, values);
    }
}
