// Copyright (c) 2019-2026 Chris Pulman and contributors. All rights reserved.
// Chris Pulman and contributors licenses this file to you under the MIT license.
// See the LICENSE file in the project root for full license information.

namespace ReactiveDB;

/// <summary>Converts lookup keys to the key type of a map.</summary>
internal static class SqlMapKey
{
    /// <summary>Converts a key that was not found as it is.</summary>
    /// <param name="stored">A key of the map.</param>
    /// <param name="key">Lookup key.</param>
    /// <returns>Converted key, or null when equality already gave the final answer.</returns>
    /// <exception cref="FormatException">The key has no value of the key type.</exception>
    /// <remarks>Numbers compare by value, so a number that the key type cannot hold is absent rather than rounded to another key.</remarks>
    internal static object? Convert(object stored, object key)
    {
        if (stored.GetType() == key.GetType() || !SqlInferredType.IsScalar(stored))
        {
            return null;
        }

        if (stored is not float && SqlComparison.IsNumber(stored) && SqlComparison.IsNumber(key))
        {
            return null;
        }

        var type = SqlTypeInspection.Infer(stored);
        try
        {
            return new SqlColumn($"key {type}", [], []).ConvertValue(key);
        }
        catch (FormatException error)
        {
            throw new FormatException($"A map lookup key cannot be converted to the key type {type}.", error);
        }
    }
}
