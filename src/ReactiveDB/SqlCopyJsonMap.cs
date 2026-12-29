// Copyright (c) 2019-2026 Chris Pulman and contributors. All rights reserved.
// Chris Pulman and contributors licenses this file to you under the MIT license.
// See the LICENSE file in the project root for full license information.

using System.Runtime.CompilerServices;
using System.Text.Json;
using System.Text.RegularExpressions;

namespace ReactiveDB;

/// <summary>Binds JSON map input to raw map keys and typed child values. Maps with composite keys are arrays of entries.</summary>
internal static class SqlCopyJsonMap
{
    /// <summary>Entry property with a composite key.</summary>
    internal const string KeyProperty = "key";

    /// <summary>Entry property with the value of a composite key.</summary>
    internal const string ValueProperty = "value";

    /// <summary>Number of properties in an entry.</summary>
    private const int EntryProperties = 2;

    /// <summary>Map declarations whose key is a list, record, tuple, union or map.</summary>
    private static readonly Regex CompositeKey = new(
        @"\bMAP\s*\(\s*(?:(?:STRUCT|ROW|TUPLE|UNION|MAP)\s*\(|[\w ]+(?:\([^()]*\))?[\w ]*\[)",
        RegexOptions.IgnoreCase | RegexOptions.CultureInvariant | RegexOptions.NonBacktracking);

    /// <summary>Checks a declaration, including its nested types, for maps that JSON writes as entries.</summary>
    /// <param name="type">SQL declaration.</param>
    /// <returns>Whether a map can have composite keys.</returns>
    [MethodImpl(MethodImplOptions.AggressiveInlining)]
    internal static bool HasCompositeKeys(string type) => CompositeKey.IsMatch(SqlNamedType.Expand(type));

    /// <summary>Checks whether a map key has no property name.</summary>
    /// <param name="key">Map key.</param>
    /// <returns>Whether the map must be written as entries.</returns>
    internal static bool IsComposite(object key) => key is SqlUnion.Value or (System.Collections.IEnumerable and not string);

    /// <summary>Binds a JSON reader for a map declaration.</summary>
    /// <param name="type">Validated map declaration.</param>
    /// <returns>Reader for non-null JSON values.</returns>
    internal static Func<JsonElement, object?> Bind(string type)
    {
        var open = type.IndexOf('(');
        var children = SqlGrammar.Split(type[(open + 1)..^1]);
        var value = SqlCopyJsonInput.Bind(children[1]);
        if (!HasCompositeKeys(type))
        {
            return element => Read(element, value);
        }

        var key = SqlCopyJsonInput.Bind(children[0]);
        return element => element.ValueKind == JsonValueKind.Array ? ReadEntries(element, key, value) : Read(element, value);
    }

    /// <summary>Reads entries in source order.</summary>
    /// <param name="element">JSON array.</param>
    /// <param name="key">Bound key converter.</param>
    /// <param name="value">Bound value converter.</param>
    /// <returns>Map containing converted keys and values.</returns>
    /// <exception cref="FormatException">An entry is not an object with exactly a key and a value.</exception>
    private static SqlMap ReadEntries(JsonElement element, Func<JsonElement, object?> key, Func<JsonElement, object?> value)
    {
        var count = element.GetArrayLength();
        var keys = new object?[count];
        var values = new object?[count];
        var index = 0;
        foreach (var entry in element.EnumerateArray())
        {
            if (entry.ValueKind != JsonValueKind.Object
                || entry.GetPropertyCount() != EntryProperties
                || !entry.TryGetProperty(KeyProperty, out var name)
                || !entry.TryGetProperty(ValueProperty, out var item))
            {
                throw new FormatException("Expected a map entry with a key and a value.");
            }

            keys[index] = key(name);
            values[index] = value(item);
            index++;
        }

        return SqlMap.FromConverted(keys, values);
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
