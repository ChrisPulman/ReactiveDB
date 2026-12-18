// Copyright (c) 2019-2026 Chris Pulman and contributors. All rights reserved.
// Chris Pulman and contributors licenses this file to you under the MIT license.
// See the LICENSE file in the project root for full license information.

using System.Text.Json;
using System.Text.Json.Nodes;

namespace ReactiveDB;

/// <summary>Applies JSON merge patches.</summary>
internal static class SqlJsonMergePatch
{
    /// <summary>Binds sequential merge patches.</summary>
    /// <typeparam name="T">Row type.</typeparam>
    /// <param name="args">Argument readers.</param>
    /// <returns>Result reader.</returns>
    /// <exception cref="FormatException">Invalid arguments.</exception>
    internal static Func<T, object?> Bind<T>(List<Func<T, object?>> args)
    {
        if (args.Count < 2)
        {
            throw new FormatException("JSON_MERGE_PATCH requires at least two arguments.");
        }

        return SqlDeclaredReader<T>.Bind(
            row =>
            {
                JsonNode? result = null;
                var isSqlNull = true;
                for (var i = 0; i < args.Count; i++)
                {
                    var value = args[i](row);
                    if (value is null)
                    {
                        result = null;
                        isSqlNull = true;
                        continue;
                    }

                    if (value is not string json)
                    {
                        throw new FormatException("JSON_MERGE_PATCH requires JSON strings.");
                    }

                    JsonNode? patch;
                    try
                    {
                        patch = JsonNode.Parse(json);
                    }
                    catch (JsonException exception)
                    {
                        throw new FormatException("Invalid JSON document.", exception);
                    }

                    result = isSqlNull || result is not JsonObject ? patch : Merge(result, patch);
                    isSqlNull = false;
                }

                return isSqlNull ? null : result?.ToJsonString() ?? "null";
            },
            "JSON");
    }

    /// <summary>Applies a single patch.</summary>
    /// <param name="target">Target value.</param>
    /// <param name="patch">Patch value.</param>
    /// <returns>Merged value.</returns>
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
                _ = result.Remove(member.Key);
            }
            else
            {
                _ = result.TryGetPropertyValue(member.Key, out var previous);
                result[member.Key] = Merge(previous, member.Value);
            }
        }

        return result;
    }
}
