// Copyright (c) 2019-2026 Chris Pulman and contributors. All rights reserved.
// Chris Pulman and contributors licenses this file to you under the MIT license.
// See the LICENSE file in the project root for full license information.

using System.Globalization;
using System.Text.Json;

namespace ReactiveDB;

/// <summary>Structural JSON containment.</summary>
internal static class SqlJsonContains
{
    /// <summary>Binds the two JSON operands.</summary>
    /// <typeparam name="T">Row type.</typeparam>
    /// <param name="args">Argument readers.</param>
    /// <returns>Containment reader.</returns>
    /// <exception cref="FormatException">Invalid argument count.</exception>
    internal static Func<T, object?> Bind<T>(List<Func<T, object?>> args)
    {
        if (args.Count != 2)
        {
            throw new FormatException("JSON_CONTAINS requires two arguments.");
        }

        return SqlDeclaredReader<T>.Bind(row => args[0](row) is { } haystack && args[1](row) is { } needle ? Evaluate(haystack, needle) : null, "BOOLEAN");
    }

    /// <summary>Parses both JSON documents.</summary>
    /// <param name="haystack">Source JSON.</param>
    /// <param name="needle">Target JSON.</param>
    /// <returns>Whether contained.</returns>
    private static bool Evaluate(object haystack, object needle)
    {
        using var source = SqlJsonText.Parse(Convert.ToString(haystack, CultureInfo.InvariantCulture)!);
        using var target = SqlJsonText.Parse(Convert.ToString(needle, CultureInfo.InvariantCulture)!);
        return Contains(source.RootElement, target.RootElement);
    }

    /// <summary>Searches a JSON tree.</summary>
    /// <param name="source">Source.</param>
    /// <param name="target">Target.</param>
    /// <returns>Whether contained.</returns>
    private static bool Contains(JsonElement source, JsonElement target)
    {
        if (Matches(source, target))
        {
            return true;
        }

        if (source.ValueKind == JsonValueKind.Object)
        {
            foreach (var property in source.EnumerateObject())
            {
                if (Contains(property.Value, target))
                {
                    return true;
                }
            }
        }
        else if (source.ValueKind == JsonValueKind.Array)
        {
            foreach (var value in source.EnumerateArray())
            {
                if (Contains(value, target))
                {
                    return true;
                }
            }
        }

        return false;
    }

    /// <summary>Matches structural subsets.</summary>
    /// <param name="source">Source.</param>
    /// <param name="target">Target.</param>
    /// <returns>Whether matching.</returns>
    private static bool Matches(JsonElement source, JsonElement target)
    {
        if (source.ValueKind != target.ValueKind)
        {
            return false;
        }

        if (target.ValueKind == JsonValueKind.Object)
        {
            foreach (var property in target.EnumerateObject())
            {
                if (!source.TryGetProperty(property.Name, out var value) || !Matches(value, property.Value))
                {
                    return false;
                }
            }

            return true;
        }

        if (target.ValueKind == JsonValueKind.Array)
        {
            foreach (var value in target.EnumerateArray())
            {
                if (!ArrayMatches(source, value))
                {
                    return false;
                }
            }

            return true;
        }

        return JsonElement.DeepEquals(source, target);
    }

    /// <summary>Finds an array member.</summary>
    /// <param name="source">Array.</param>
    /// <param name="target">Target.</param>
    /// <returns>Whether matching.</returns>
    private static bool ArrayMatches(JsonElement source, JsonElement target)
    {
        foreach (var value in source.EnumerateArray())
        {
            if (Matches(value, target))
            {
                return true;
            }
        }

        return false;
    }
}
