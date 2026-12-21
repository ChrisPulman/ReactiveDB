// Copyright (c) 2019-2026 Chris Pulman and contributors. All rights reserved.
// Chris Pulman and contributors licenses this file to you under the MIT license.
// See the LICENSE file in the project root for full license information.

namespace ReactiveDB;

/// <summary>Structural containment for frozen variant values.</summary>
internal static class SqlVariantContains
{
    /// <summary>Searches a variant value and its descendants for a structural subset.</summary>
    /// <param name="haystack">Frozen source value.</param>
    /// <param name="needle">Frozen value to find.</param>
    /// <returns>Whether a matching value occurs in the source.</returns>
    /// <exception cref="FormatException">A value has an unsupported variant type.</exception>
    internal static bool Test(object? haystack, object? needle)
    {
        if (Matches(haystack, needle))
        {
            return true;
        }

        if (haystack is IReadOnlyDictionary<string, object?> properties)
        {
            foreach (var property in properties)
            {
                if (Test(property.Value, needle))
                {
                    return true;
                }
            }
        }
        else if (haystack is IReadOnlyList<object?> items)
        {
            foreach (var item in items)
            {
                if (Test(item, needle))
                {
                    return true;
                }
            }
        }

        return false;
    }

    /// <summary>Matches objects and arrays as subsets and scalar values by variant ordering.</summary>
    /// <param name="source">Frozen source value.</param>
    /// <param name="target">Frozen subset to match.</param>
    /// <returns>Whether the subset matches at this position.</returns>
    /// <exception cref="FormatException">A value has an unsupported variant type.</exception>
    private static bool Matches(object? source, object? target)
    {
        if (target is IReadOnlyDictionary<string, object?> targetProperties)
        {
            return source is IReadOnlyDictionary<string, object?> sourceProperties
                && ObjectMatches(sourceProperties, targetProperties);
        }

        return target is IReadOnlyList<object?> targetItems
            ? source is IReadOnlyList<object?> sourceItems && ArraySubsetMatches(sourceItems, targetItems)
            : source is not IReadOnlyDictionary<string, object?>
            && source is not IReadOnlyList<object?>
            && SqlVariantOrder.Compare(source, target) == 0;
    }

    /// <summary>Matches each target property against the source object.</summary>
    /// <param name="source">Frozen source object.</param>
    /// <param name="target">Frozen target object.</param>
    /// <returns>Whether every target property matches.</returns>
    /// <exception cref="FormatException">A value has an unsupported variant type.</exception>
    private static bool ObjectMatches(IReadOnlyDictionary<string, object?> source, IReadOnlyDictionary<string, object?> target)
    {
        foreach (var property in target)
        {
            if (!source.TryGetValue(property.Key, out var value) || !Matches(value, property.Value))
            {
                return false;
            }
        }

        return true;
    }

    /// <summary>Matches each target member against the source array.</summary>
    /// <param name="source">Frozen source array.</param>
    /// <param name="target">Frozen target array.</param>
    /// <returns>Whether every target member matches.</returns>
    /// <exception cref="FormatException">A value has an unsupported variant type.</exception>
    private static bool ArraySubsetMatches(IReadOnlyList<object?> source, IReadOnlyList<object?> target)
    {
        foreach (var item in target)
        {
            if (!ArrayMatches(source, item))
            {
                return false;
            }
        }

        return true;
    }

    /// <summary>Finds a structural match among the members of an array.</summary>
    /// <param name="source">Frozen source array.</param>
    /// <param name="target">Frozen value to match.</param>
    /// <returns>Whether an array member matches.</returns>
    /// <exception cref="FormatException">A value has an unsupported variant type.</exception>
    private static bool ArrayMatches(IReadOnlyList<object?> source, object? target)
    {
        foreach (var value in source)
        {
            if (Matches(value, target))
            {
                return true;
            }
        }

        return false;
    }
}
