// Copyright (c) 2019-2026 Chris Pulman and contributors. All rights reserved.
// Chris Pulman and contributors licenses this file to you under the MIT license.
// See the LICENSE file in the project root for full license information.

using System.Text.Json;
using System.Text.Json.Nodes;

namespace ReactiveDB;

/// <summary>Infers recursive JSON schemas.</summary>
internal static class SqlJsonSchema
{
    /// <summary>Floating type.</summary>
    private const string Floating = "DOUBLE";

    /// <summary>Signed type.</summary>
    private const string Signed = "BIGINT";

    /// <summary>Infers the shape of a value.</summary>
    /// <param name="value">JSON value.</param>
    /// <returns>Schema node.</returns>
    internal static JsonNode Infer(JsonElement value)
    {
        if (value.ValueKind == JsonValueKind.Object)
        {
            var result = new JsonObject();
            foreach (var property in value.EnumerateObject())
            {
                result[property.Name] = Infer(property.Value);
            }

            return result;
        }

        if (value.ValueKind == JsonValueKind.Array)
        {
            JsonNode shape = JsonValue.Create("NULL")!;
            foreach (var item in value.EnumerateArray())
            {
                shape = Merge(shape, Infer(item));
            }

            return new JsonArray(shape);
        }

        return JsonValue.Create(ScalarType(value))!;
    }

    /// <summary>Infers a scalar type.</summary>
    /// <param name="value">Scalar value.</param>
    /// <returns>Type name.</returns>
    private static string ScalarType(JsonElement value)
    {
        if (value.ValueKind == JsonValueKind.Null)
        {
            return "NULL";
        }

        if (value.ValueKind == JsonValueKind.String)
        {
            return "VARCHAR";
        }

        return value.ValueKind is JsonValueKind.True or JsonValueKind.False ? "BOOLEAN" : Number(value);
    }

    /// <summary>Reconciles two inferred shapes.</summary>
    /// <param name="left">Accumulated shape.</param>
    /// <param name="right">New shape.</param>
    /// <returns>Merged shape.</returns>
    private static JsonNode Merge(JsonNode left, JsonNode right)
    {
        if (left.ToJsonString() == "\"NULL\"")
        {
            return right;
        }

        return right.ToJsonString() == "\"NULL\"" ? left : MergeContainers(left, right);
    }

    /// <summary>Reconciles containers.</summary>
    /// <param name="left">First shape.</param>
    /// <param name="right">Second shape.</param>
    /// <returns>Merged shape.</returns>
    private static JsonNode MergeContainers(JsonNode left, JsonNode right)
    {
        if (left is JsonObject a && right is JsonObject b)
        {
            foreach (var pair in b)
            {
                a[pair.Key] = a.TryGetPropertyValue(pair.Key, out var old) ? Merge(old!, pair.Value!).DeepClone() : pair.Value!.DeepClone();
            }

            return a;
        }

        return left is JsonArray x && right is JsonArray y ? new JsonArray(Merge(x[0]!, y[0]!).DeepClone()) : MergeScalars(left, right);
    }

    /// <summary>Reconciles scalar shapes.</summary>
    /// <param name="left">First shape.</param>
    /// <param name="right">Second shape.</param>
    /// <returns>Merged shape.</returns>
    private static JsonNode MergeScalars(JsonNode left, JsonNode right)
    {
        if (left is JsonValue l && right is JsonValue r)
        {
            var first = l.GetValue<string>();
            var second = r.GetValue<string>();
            if (first == second)
            {
                return left;
            }

            if (IsNumber(first) && IsNumber(second))
            {
                return JsonValue.Create(first == Floating || second == Floating ? Floating : Signed)!;
            }
        }

        return JsonValue.Create("JSON")!;
    }

    /// <summary>Checks numeric schema names.</summary>
    /// <param name="name">Type name.</param>
    /// <returns>Whether numeric.</returns>
    private static bool IsNumber(string name) => name is Signed or "UBIGINT" or Floating;

    /// <summary>Infers numeric types.</summary>
    /// <param name="value">Number.</param>
    /// <returns>Type name.</returns>
    private static string Number(JsonElement value)
    {
        if (value.TryGetUInt64(out _))
        {
            return "UBIGINT";
        }

        return value.TryGetInt64(out _) ? Signed : Floating;
    }
}
