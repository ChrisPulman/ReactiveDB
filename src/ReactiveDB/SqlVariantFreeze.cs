// Copyright (c) 2019-2026 Chris Pulman and contributors. All rights reserved.
// Chris Pulman and contributors licenses this file to you under the MIT license.
// See the LICENSE file in the project root for full license information.

using System.Collections;
using System.Collections.ObjectModel;

namespace ReactiveDB;

/// <summary>Copies variant payloads into detached, read-only containers.</summary>
internal static class SqlVariantFreeze
{
    /// <summary>Maximum supported nesting depth.</summary>
    private const int MaximumDepth = 32;

    /// <summary>Copies a payload and validates its scalar leaves.</summary>
    /// <param name="value">Payload to detach.</param>
    /// <param name="depth">Current nesting depth, starting at zero.</param>
    /// <returns>The frozen payload.</returns>
    /// <exception cref="FormatException">The payload has unsupported values or excessive nesting.</exception>
    internal static object? Copy(object? value, int depth)
    {
        if (depth > MaximumDepth)
        {
            throw new FormatException("Variant nesting exceeds the supported depth.");
        }

        if (value is Variant variant)
        {
            return Copy(variant.Value, depth);
        }

        if (value is byte[] bytes)
        {
            return new Blob((byte[])bytes.Clone());
        }

        if (value is IReadOnlyDictionary<string, object?> or IDictionary)
        {
            return CopyObject(value, depth);
        }

        if (value is IList list)
        {
            var copied = new object?[list.Count];
            for (var index = 0; index < copied.Length; index++)
            {
                copied[index] = Copy(list[index], depth + 1);
            }

            return Array.AsReadOnly(copied);
        }

        if (value is IReadOnlyList<object?> items)
        {
            var copied = new object?[items.Count];
            for (var index = 0; index < copied.Length; index++)
            {
                copied[index] = Copy(items[index], depth + 1);
            }

            return Array.AsReadOnly(copied);
        }

        return ValidateLeaf(value);
    }

    /// <summary>Ensures that a scalar can be recovered without exceeding the type limits.</summary>
    /// <param name="value">Candidate scalar.</param>
    /// <returns>The validated payload.</returns>
    private static object? ValidateLeaf(object? value)
    {
        if (value is System.Numerics.BigInteger integer)
        {
            _ = SqlBigNumber.Checked(integer);
        }

        _ = SqlVariantTypes.Category(value);
        return value;
    }

    /// <summary>Copies a dictionary using ordinal field ordering.</summary>
    /// <param name="value">Dictionary payload.</param>
    /// <param name="depth">Current nesting depth.</param>
    /// <returns>A detached object.</returns>
    /// <exception cref="FormatException">A key is not a string or a child is invalid.</exception>
    private static ReadOnlyDictionary<string, object?> CopyObject(object value, int depth)
    {
        if (value is IReadOnlyDictionary<string, object?> fields)
        {
            var copied = new SortedDictionary<string, object?>(StringComparer.Ordinal);
            foreach (var field in fields)
            {
                copied.Add(field.Key, Copy(field.Value, depth + 1));
            }

            return new(copied);
        }

        var dictionary = (IDictionary)value;
        var result = new SortedDictionary<string, object?>(StringComparer.Ordinal);
        foreach (DictionaryEntry field in dictionary)
        {
            if (field.Key is not string key)
            {
                throw new FormatException("Variant object keys must be strings.");
            }

            result.Add(key, Copy(field.Value, depth + 1));
        }

        return new(result);
    }
}
