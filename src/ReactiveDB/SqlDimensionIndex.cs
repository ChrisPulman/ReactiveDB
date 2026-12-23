// Copyright (c) 2019-2026 Chris Pulman and contributors. All rights reserved.
// Chris Pulman and contributors licenses this file to you under the MIT license.
// See the LICENSE file in the project root for full license information.

namespace ReactiveDB;

/// <summary>Validates exact one-based collection dimension operands.</summary>
internal static class SqlDimensionIndex
{
    /// <summary>Maximum supported dimension index.</summary>
    private const int MaximumDimension = 256;

    /// <summary>Reads an exact numeric integer within the supported dimension range.</summary>
    /// <param name="value">SQL dimension operand.</param>
    /// <returns>A one-based dimension index.</returns>
    /// <exception cref="FormatException">The operand is null, nonnumeric, fractional, nonfinite, or out of range.</exception>
    internal static int Parse(object? value)
    {
        if (value is null)
        {
            throw new FormatException("Expected a dimension index from 1 through 256.");
        }

        var integer = SqlBigNumber.RequireInteger(value);
        return integer >= 1 && integer <= MaximumDimension
            ? (int)integer
            : throw new FormatException("Expected a dimension index from 1 through 256.");
    }
}
