// Copyright (c) 2019-2026 Chris Pulman and contributors. All rights reserved.
// Chris Pulman and contributors licenses this file to you under the MIT license.
// See the LICENSE file in the project root for full license information.

using System.Collections.Immutable;

namespace ReactiveDB;

/// <summary>Checks materialized finite vector values without numeric conversions.</summary>
internal static class ParquetFiniteVectorRows
{
    /// <summary>Validates a present vector, leaving ordinary lists unchanged.</summary>
    /// <param name="row">The collection schema.</param>
    /// <param name="values">The materialized elements.</param>
    /// <exception cref="FormatException">The vector length or an element is invalid.</exception>
    internal static void Validate(ParquetSchemaRow row, ImmutableArray<object?> values)
    {
        const int vectorType = 20;
        if (row.LogicalType != vectorType)
        {
            return;
        }

        if (row.VectorLength is not > 0 || values.Length != row.VectorLength)
        {
            throw new FormatException("A finite vector must have its declared positive length.");
        }

        foreach (var value in values)
        {
            if (!Finite(value))
            {
                throw new FormatException("A finite vector requires finite non-null elements.");
            }
        }
    }

    /// <summary>Checks floating point finiteness while preserving all values.</summary>
    /// <param name="value">An element.</param>
    /// <returns>Whether the element is present and finite.</returns>
    private static bool Finite(object? value) => value switch
    {
        null => false,
        float number => float.IsFinite(number),
        double number => double.IsFinite(number),
        Half number => Half.IsFinite(number),
        _ => true,
    };
}
