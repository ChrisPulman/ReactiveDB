// Copyright (c) 2019-2026 Chris Pulman and contributors. All rights reserved.
// Chris Pulman and contributors licenses this file to you under the MIT license.
// See the LICENSE file in the project root for full license information.

using System.Text.Json;

namespace ReactiveDB;

/// <summary>Binds JSON arrays to tuple and collection input values.</summary>
internal static class SqlCopyJsonArray
{
    /// <summary>Creates a converter for a tuple, list or fixed array declaration.</summary>
    /// <param name="type">Target SQL declaration.</param>
    /// <returns>Converter for a non-null JSON value.</returns>
    internal static Func<JsonElement, object?> Bind(string type)
    {
        type = type.Trim();
        if (type.EndsWith(']'))
        {
            var open = type.LastIndexOf('[');
            var child = SqlCopyJsonInput.Bind(type[..open].TrimEnd());
            Func<JsonElement, object?>[] itemConverter = [child];
            return value => Convert(value, itemConverter, false);
        }

        var start = type.IndexOf('(');
        var parts = SqlGrammar.Split(type[(start + 1)..^1]);
        var fields = new Func<JsonElement, object?>[parts.Length];
        for (var index = 0; index < fields.Length; index++)
        {
            fields[index] = SqlCopyJsonInput.Bind(parts[index]);
        }

        return value => Convert(value, fields, true);
    }

    /// <summary>Converts a JSON array and annotates failures by one-based position.</summary>
    /// <param name="value">Non-null JSON value.</param>
    /// <param name="fields">One list converter or the tuple field converters.</param>
    /// <param name="tuple">Whether exact tuple arity is required.</param>
    /// <returns>Raw ordered values for the standard SQL column converter.</returns>
    /// <exception cref="FormatException">The value has an invalid shape or child.</exception>
    private static object?[] Convert(JsonElement value, Func<JsonElement, object?>[] fields, bool tuple)
    {
        if (value.ValueKind != JsonValueKind.Array)
        {
            throw SqlConversionPath.Shape(tuple ? "Tuple value must be an ordered sequence." : "Expected a list or array.");
        }

        var length = value.GetArrayLength();
        if (tuple && length != fields.Length)
        {
            var index = Math.Min(length, fields.Length);
            throw SqlConversionPath.Index(index, new("Tuple has an invalid number of fields."));
        }

        var result = new object?[length];
        var position = 0;
        foreach (var item in value.EnumerateArray())
        {
            try
            {
                result[position] = fields[tuple ? position : 0](item);
            }
            catch (FormatException error)
            {
                throw SqlConversionPath.Index(position, error);
            }

            position++;
        }

        return result;
    }
}
