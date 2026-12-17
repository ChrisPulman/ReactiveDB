// Copyright (c) 2019-2026 Chris Pulman and contributors. All rights reserved.
// Chris Pulman and contributors licenses this file to you under the MIT license.
// See the LICENSE file in the project root for full license information.

using System.Text.Json;
using System.Text.Json.Nodes;

namespace ReactiveDB;

/// <summary>Computes JSON deltas and preserving merges.</summary>
internal static class SqlJsonDelta
{
    /// <summary>Binds a JSON delta operation.</summary>
    /// <typeparam name="T">Row type.</typeparam>
    /// <param name="args">Argument readers.</param>
    /// <param name="diff">Whether to compute a difference.</param>
    /// <returns>The result reader.</returns>
    /// <exception cref="FormatException">Invalid argument count.</exception>
    internal static Func<T, object?> Bind<T>(List<Func<T, object?>> args, bool diff)
    {
        if (args.Count < 2 || (diff && args.Count != 2))
        {
            throw new FormatException("Invalid JSON delta argument count.");
        }

        return row =>
        {
            var values = new object?[args.Count];
            for (var index = 0; index < args.Count; index++)
            {
                values[index] = args[index](row);
                if (values[index] is null && (diff || index > 0))
                {
                    return null;
                }
            }

            var result = Parse(values[0]);
            for (var index = 1; index < values.Length; index++)
            {
                var patch = Parse(values[index]);
                result = diff ? Difference(result, patch) : Merge(result, patch);
            }

            return result?.ToJsonString() ?? "null";
        };
    }

    /// <summary>Parses a bounded JSON document.</summary>
    /// <param name="value">SQL value.</param>
    /// <returns>The parsed value.</returns>
    /// <exception cref="FormatException">Invalid JSON argument.</exception>
    private static JsonNode? Parse(object? value)
    {
        if (value is null)
        {
            return null;
        }

        if (value is not string json)
        {
            throw new FormatException("JSON delta arguments must be JSON strings.");
        }

        try
        {
            return JsonNode.Parse(json);
        }
        catch (JsonException exception)
        {
            throw new FormatException("Invalid JSON document.", exception);
        }
    }

    /// <summary>Merges objects while retaining null-patched members.</summary>
    /// <param name="target">Original value.</param>
    /// <param name="patch">Patch value.</param>
    /// <returns>The merged value.</returns>
    private static JsonNode? Merge(JsonNode? target, JsonNode? patch)
    {
        if (patch is not JsonObject members)
        {
            return patch?.DeepClone();
        }

        var result = target as JsonObject ?? new JsonObject();
        foreach (var member in members)
        {
            if (member.Value is null)
            {
                continue;
            }

            _ = result.TryGetPropertyValue(member.Key, out var previous);
            result[member.Key] = Merge(previous, member.Value);
        }

        return result;
    }

    /// <summary>Builds a recursive merge patch.</summary>
    /// <param name="before">Original value.</param>
    /// <param name="after">Desired value.</param>
    /// <returns>The patch value.</returns>
    private static JsonNode? Difference(JsonNode? before, JsonNode? after)
    {
        if (after is not JsonObject desired)
        {
            return after?.DeepClone();
        }

        var original = before as JsonObject ?? new JsonObject();
        var result = new JsonObject();
        foreach (var member in original)
        {
            if (!desired.ContainsKey(member.Key))
            {
                result[member.Key] = null;
            }
        }

        foreach (var member in desired)
        {
            if (!original.TryGetPropertyValue(member.Key, out var previous) || !JsonNode.DeepEquals(previous, member.Value))
            {
                result[member.Key] = Difference(previous, member.Value);
            }
        }

        return result;
    }
}
